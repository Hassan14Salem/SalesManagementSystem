using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Security;
using SalesSystem.Domain.Entities.Security;

namespace SalesSystem.Application.Modules.Security;

public interface IUserService
{
    Task<Result<PagedResult<UserDto>>> GetPagedAsync(UserFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<UserDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<UserDto>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default);
    Task<Result<UserDto>> UpdateAsync(int id, UpdateUserRequest request, CancellationToken cancellationToken = default);
    Task<Result> ResetPasswordAsync(int id, ResetUserPasswordRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed class UserService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IPasswordHasher passwordHasher,
    IAuditLogger auditLogger,
    IDateTimeProvider dateTime,
    IValidator<UserFilterRequest> filterValidator,
    IValidator<CreateUserRequest> createValidator,
    IValidator<UpdateUserRequest> updateValidator,
    IValidator<ResetUserPasswordRequest> resetPasswordValidator) : IUserService
{
    public Task<Result<PagedResult<UserDto>>> GetPagedAsync(UserFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<UserDto>>(Permissions.Security.UsersView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.Users.AsNoTracking();

            if (request.RoleId.HasValue)
                query = query.Where(u => u.RoleId == request.RoleId.Value);

            if (request.IsActive.HasValue)
                query = query.Where(u => u.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(u =>
                    u.Username.Contains(term) ||
                    u.FullNameAr.Contains(term) ||
                    u.FullNameEn.Contains(term));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("username", false) => query.OrderBy(u => u.Username).ThenBy(u => u.Id),
                ("username", true) => query.OrderByDescending(u => u.Username).ThenByDescending(u => u.Id),
                ("fullnamear", false) => query.OrderBy(u => u.FullNameAr).ThenBy(u => u.Id),
                ("fullnamear", true) => query.OrderByDescending(u => u.FullNameAr).ThenByDescending(u => u.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(u => u.FullNameEn).ThenByDescending(u => u.Id)
                    : query.OrderBy(u => u.FullNameEn).ThenBy(u => u.Id)
            };

            var paged = await query
                .Select(u => new UserDto(
                    u.Id,
                    u.Username,
                    u.FullNameAr,
                    u.FullNameEn,
                    u.RoleId,
                    u.Role.NameAr,
                    u.Role.NameEn,
                    u.IsActive,
                    u.SalesRepresentative != null ? u.SalesRepresentative.Id : null,
                    u.SalesRepresentative != null ? u.SalesRepresentative.NameAr : null,
                    u.SalesRepresentative != null ? u.SalesRepresentative.NameEn : null,
                    u.WarehouseAccesses.Select(w => w.WarehouseId).ToList(),
                    u.CreatedAtUtc,
                    u.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<UserDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<UserDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<UserDto>(Permissions.Security.UsersView) is { } authError)
            return authError;

        var dto = await db.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new UserDto(
                u.Id,
                u.Username,
                u.FullNameAr,
                u.FullNameEn,
                u.RoleId,
                u.Role.NameAr,
                u.Role.NameEn,
                u.IsActive,
                u.SalesRepresentative != null ? u.SalesRepresentative.Id : null,
                u.SalesRepresentative != null ? u.SalesRepresentative.NameAr : null,
                u.SalesRepresentative != null ? u.SalesRepresentative.NameEn : null,
                u.WarehouseAccesses.Select(w => w.WarehouseId).ToList(),
                u.CreatedAtUtc,
                u.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<UserDto>.Failure("User.NotFound", "User not found.", ErrorType.NotFound)
            : Result<UserDto>.Success(dto);
    }

    public Task<Result<UserDto>> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<UserDto>(Permissions.Security.UsersCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var username = request.Username.Trim();
            if (await db.Users.AnyAsync(u => u.Username == username, cancellationToken))
                return Result<UserDto>.Failure("User.DuplicateUsername", $"Username '{username}' already exists.", ErrorType.Conflict);

            var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.RoleId, cancellationToken);
            if (role is null || !role.IsActive)
                return Result<UserDto>.Failure("Role.Invalid", "Selected role does not exist or is inactive.", ErrorType.BusinessRule);

            var warehouseIds = request.AssignedWarehouseIds.Distinct().ToList();
            if (warehouseIds.Count > 0)
            {
                var foundCount = await db.Warehouses.CountAsync(w => warehouseIds.Contains(w.Id), cancellationToken);
                if (foundCount != warehouseIds.Count)
                    return Result<UserDto>.Failure("Warehouse.NotFound", "One or more assigned warehouses do not exist.", ErrorType.NotFound);
            }

            if (request.SalesRepresentativeId.HasValue)
            {
                var rep = await db.SalesRepresentatives.FirstOrDefaultAsync(r => r.Id == request.SalesRepresentativeId.Value, cancellationToken);
                if (rep is null)
                    return Result<UserDto>.Failure("SalesRep.NotFound", "Selected sales representative does not exist.", ErrorType.NotFound);
                if (rep.UserId.HasValue)
                    return Result<UserDto>.Failure("SalesRep.AlreadyLinked", "Selected sales representative is already linked to another user.", ErrorType.Conflict);
            }

            var entity = new AppUser
            {
                Username = username,
                FullNameAr = request.FullNameAr.Trim(),
                FullNameEn = request.FullNameEn.Trim(),
                PasswordHash = passwordHasher.HashPassword(request.Password),
                RoleId = request.RoleId,
                IsActive = request.IsActive,
                WarehouseAccesses = warehouseIds.Select(wid => new UserWarehouseAccess { WarehouseId = wid }).ToList()
            };

            await db.ExecuteInTransactionAsync(async ct =>
            {
                db.Users.Add(entity);
                await db.SaveChangesAsync(ct);

                if (request.SalesRepresentativeId.HasValue)
                {
                    var rep = await db.SalesRepresentatives.FirstAsync(r => r.Id == request.SalesRepresentativeId.Value, ct);
                    rep.UserId = entity.Id;
                    await db.SaveChangesAsync(ct);
                }
            }, cancellationToken);

            await auditLogger.LogAsync("Create", nameof(AppUser), entity.Id.ToString(), null,
                new { entity.Username, entity.RoleId, WarehouseIds = warehouseIds, request.SalesRepresentativeId }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<UserDto>> UpdateAsync(int id, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<UserDto>(Permissions.Security.UsersUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Users
                .Include(u => u.WarehouseAccesses)
                .Include(u => u.SalesRepresentative)
                .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
            if (entity is null)
                return Result<UserDto>.Failure("User.NotFound", "User not found.", ErrorType.NotFound);

            if (currentUser.UserId == id && !request.IsActive)
                return Result<UserDto>.Failure("User.CannotDeactivateSelf", "You cannot deactivate your own account.", ErrorType.BusinessRule);

            var username = request.Username.Trim();
            if (await db.Users.AnyAsync(u => u.Id != id && u.Username == username, cancellationToken))
                return Result<UserDto>.Failure("User.DuplicateUsername", $"Username '{username}' already exists.", ErrorType.Conflict);

            var newRole = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.RoleId, cancellationToken);
            if (newRole is null || !newRole.IsActive)
                return Result<UserDto>.Failure("Role.Invalid", "Selected role does not exist or is inactive.", ErrorType.BusinessRule);

            // Protect against leaving the system with zero active Admin users
            var currentRoleIsAdmin = await db.Roles.AnyAsync(r => r.Id == entity.RoleId && r.NameEn == "Admin", cancellationToken);
            var targetRoleIsAdmin = newRole.NameEn.Equals("Admin", StringComparison.OrdinalIgnoreCase);
            if (currentRoleIsAdmin && (!targetRoleIsAdmin || !request.IsActive))
            {
                var otherActiveAdmins = await db.Users.CountAsync(
                    u => u.Id != id && u.IsActive && u.Role.NameEn == "Admin", cancellationToken);
                if (otherActiveAdmins == 0)
                {
                    return Result<UserDto>.Failure(
                        "User.LastAdminProtected",
                        "Cannot deactivate or change the role of the last active Admin user.",
                        ErrorType.BusinessRule);
                }
            }

            var warehouseIds = request.AssignedWarehouseIds.Distinct().ToList();
            if (warehouseIds.Count > 0)
            {
                var foundCount = await db.Warehouses.CountAsync(w => warehouseIds.Contains(w.Id), cancellationToken);
                if (foundCount != warehouseIds.Count)
                    return Result<UserDto>.Failure("Warehouse.NotFound", "One or more assigned warehouses do not exist.", ErrorType.NotFound);
            }

            if (request.SalesRepresentativeId.HasValue)
            {
                var targetRep = await db.SalesRepresentatives.FirstOrDefaultAsync(r => r.Id == request.SalesRepresentativeId.Value, cancellationToken);
                if (targetRep is null)
                    return Result<UserDto>.Failure("SalesRep.NotFound", "Selected sales representative does not exist.", ErrorType.NotFound);
                if (targetRep.UserId.HasValue && targetRep.UserId != id)
                    return Result<UserDto>.Failure("SalesRep.AlreadyLinked", "Selected sales representative is already linked to another user.", ErrorType.Conflict);
            }

            var oldValues = new
            {
                entity.Username,
                entity.RoleId,
                entity.IsActive,
                Warehouses = entity.WarehouseAccesses.Select(w => w.WarehouseId).ToList(),
                SalesRepresentativeId = entity.SalesRepresentative?.Id
            };

            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.Username = username;
            entity.FullNameAr = request.FullNameAr.Trim();
            entity.FullNameEn = request.FullNameEn.Trim();
            entity.RoleId = request.RoleId;
            entity.IsActive = request.IsActive;

            var desiredWh = warehouseIds.ToHashSet();
            foreach (var rem in entity.WarehouseAccesses.Where(w => !desiredWh.Contains(w.WarehouseId)).ToList())
                entity.WarehouseAccesses.Remove(rem);

            var existingWh = entity.WarehouseAccesses.Select(w => w.WarehouseId).ToHashSet();
            foreach (var wid in desiredWh.Where(w => !existingWh.Contains(w)))
                entity.WarehouseAccesses.Add(new UserWarehouseAccess { WarehouseId = wid });

            await db.ExecuteInTransactionAsync(async ct =>
            {
                if (entity.SalesRepresentative is not null && entity.SalesRepresentative.Id != request.SalesRepresentativeId)
                {
                    entity.SalesRepresentative.UserId = null;
                }

                if (request.SalesRepresentativeId.HasValue && entity.SalesRepresentative?.Id != request.SalesRepresentativeId.Value)
                {
                    var newRep = await db.SalesRepresentatives.FirstAsync(r => r.Id == request.SalesRepresentativeId.Value, ct);
                    newRep.UserId = id;
                }

                await db.SaveChangesAsync(ct);
            }, cancellationToken);

            await auditLogger.LogAsync("Update", nameof(AppUser), id.ToString(), oldValues,
                new { entity.Username, entity.RoleId, entity.IsActive, Warehouses = warehouseIds, request.SalesRepresentativeId }, cancellationToken);

            return await GetByIdAsync(id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result> ResetPasswordAsync(int id, ResetUserPasswordRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.Security.UsersUpdate) is { } authError)
            return Task.FromResult(authError);

        return resetPasswordValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
            if (entity is null)
                return Result.Failure("User.NotFound", "User not found.", ErrorType.NotFound);

            entity.PasswordHash = passwordHasher.HashPassword(request.NewPassword);

            var now = dateTime.UtcNow;
            var activeTokens = await db.RefreshTokens
                .Where(t => t.UserId == id && t.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);
            foreach (var token in activeTokens)
                token.RevokedAtUtc = now;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("ResetPassword", nameof(AppUser), id.ToString(), null, new { entity.Username }, cancellationToken);

            return Result.Success();
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.Security.UsersDelete) is { } authError)
            return authError;

        if (currentUser.UserId == id)
            return Result.Failure("User.CannotDeleteSelf", "You cannot delete your own account.", ErrorType.BusinessRule);

        var entity = await db.Users
            .Include(u => u.Role)
            .Include(u => u.SalesRepresentative)
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("User.NotFound", "User not found.", ErrorType.NotFound);

        if (entity.Role.NameEn.Equals("Admin", StringComparison.OrdinalIgnoreCase))
        {
            var otherActiveAdmins = await db.Users.CountAsync(
                u => u.Id != id && u.IsActive && u.Role.NameEn == "Admin", cancellationToken);
            if (otherActiveAdmins == 0)
                return Result.Failure("User.LastAdminProtected", "Cannot delete the last active Admin user.", ErrorType.BusinessRule);
        }

        if (entity.SalesRepresentative is not null)
            return Result.Failure("User.LinkedToSalesRep", "Cannot delete a user linked to a sales representative. Unlink or deactivate instead.", ErrorType.BusinessRule);

        db.Users.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(AppUser), id.ToString(), new { entity.Username }, null, cancellationToken);

        return Result.Success();
    }
}
