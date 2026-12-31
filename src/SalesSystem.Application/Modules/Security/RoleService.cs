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

public interface IRoleService
{
    Result<IReadOnlyList<PermissionDefinitionDto>> GetPermissionCatalog();
    Task<Result<PagedResult<RoleDto>>> GetPagedAsync(RoleFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<RoleDetailDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<RoleDetailDto>> CreateAsync(CreateRoleRequest request, CancellationToken cancellationToken = default);
    Task<Result<RoleDetailDto>> UpdateAsync(int id, UpdateRoleRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed class RoleService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IValidator<RoleFilterRequest> filterValidator,
    IValidator<CreateRoleRequest> createValidator,
    IValidator<UpdateRoleRequest> updateValidator) : IRoleService
{
    public Result<IReadOnlyList<PermissionDefinitionDto>> GetPermissionCatalog()
    {
        if (currentUser.CheckPermission<IReadOnlyList<PermissionDefinitionDto>>(Permissions.Security.RolesView) is { } authError)
            return authError;

        return Result<IReadOnlyList<PermissionDefinitionDto>>.Success(Permissions.Catalog);
    }

    public Task<Result<PagedResult<RoleDto>>> GetPagedAsync(RoleFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<RoleDto>>(Permissions.Security.RolesView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.Roles.AsNoTracking();

            if (request.IsActive.HasValue)
                query = query.Where(r => r.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(r =>
                    r.NameAr.Contains(term) ||
                    r.NameEn.Contains(term) ||
                    (r.Description != null && r.Description.Contains(term)));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("namear", false) => query.OrderBy(r => r.NameAr).ThenBy(r => r.Id),
                ("namear", true) => query.OrderByDescending(r => r.NameAr).ThenByDescending(r => r.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(r => r.NameEn).ThenByDescending(r => r.Id)
                    : query.OrderBy(r => r.NameEn).ThenBy(r => r.Id)
            };

            var paged = await query
                .Select(r => new RoleDto(
                    r.Id,
                    r.NameAr,
                    r.NameEn,
                    r.Description,
                    r.IsSystemRole,
                    r.IsActive,
                    r.Users.Count,
                    r.Permissions.Count,
                    r.CreatedAtUtc,
                    r.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<RoleDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<RoleDetailDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<RoleDetailDto>(Permissions.Security.RolesView) is { } authError)
            return authError;

        var dto = await db.Roles.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new RoleDetailDto(
                r.Id,
                r.NameAr,
                r.NameEn,
                r.Description,
                r.IsSystemRole,
                r.IsActive,
                r.CreatedAtUtc,
                r.RowVersion,
                r.Permissions.Select(p => p.PermissionCode).OrderBy(p => p).ToList()))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<RoleDetailDto>.Failure("Role.NotFound", "Role not found.", ErrorType.NotFound)
            : Result<RoleDetailDto>.Success(dto);
    }

    public Task<Result<RoleDetailDto>> CreateAsync(CreateRoleRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<RoleDetailDto>(Permissions.Security.RolesCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            if (await db.Roles.AnyAsync(r => r.NameAr == nameAr || r.NameEn == nameEn, cancellationToken))
                return Result<RoleDetailDto>.Failure("Role.Duplicate", "A role with the same name already exists.", ErrorType.Conflict);

            var entity = new Role
            {
                NameAr = nameAr,
                NameEn = nameEn,
                Description = request.Description?.Trim(),
                IsSystemRole = false,
                IsActive = request.IsActive,
                Permissions = request.PermissionCodes
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(code => new RolePermission { PermissionCode = code })
                    .ToList()
            };

            db.Roles.Add(entity);
            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Create", nameof(Role), entity.Id.ToString(), null,
                new { entity.NameEn, Permissions = request.PermissionCodes }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<RoleDetailDto>> UpdateAsync(int id, UpdateRoleRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<RoleDetailDto>(Permissions.Security.RolesUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Roles
                .Include(r => r.Permissions)
                .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
            if (entity is null)
                return Result<RoleDetailDto>.Failure("Role.NotFound", "Role not found.", ErrorType.NotFound);

            if (entity.IsSystemRole && entity.NameEn.Equals("Admin", StringComparison.OrdinalIgnoreCase))
            {
                return Result<RoleDetailDto>.Failure(
                    "Role.ProtectedAdmin",
                    "The built-in Admin role cannot be modified.",
                    ErrorType.BusinessRule);
            }

            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();
            if (await db.Roles.AnyAsync(r => r.Id != id && (r.NameAr == nameAr || r.NameEn == nameEn), cancellationToken))
                return Result<RoleDetailDto>.Failure("Role.Duplicate", "A role with the same name already exists.", ErrorType.Conflict);

            var oldPermissions = entity.Permissions.Select(p => p.PermissionCode).ToList();
            db.SetOriginalRowVersion(entity, request.RowVersion);

            if (!entity.IsSystemRole)
            {
                entity.NameAr = nameAr;
                entity.NameEn = nameEn;
            }
            entity.Description = request.Description?.Trim();
            entity.IsActive = request.IsActive;

            var desired = request.PermissionCodes.Distinct(StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var rem in entity.Permissions.Where(p => !desired.Contains(p.PermissionCode)).ToList())
                entity.Permissions.Remove(rem);

            var existingCodes = entity.Permissions.Select(p => p.PermissionCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var code in desired.Where(c => !existingCodes.Contains(c)))
                entity.Permissions.Add(new RolePermission { PermissionCode = code });

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(Role), entity.Id.ToString(),
                new { Permissions = oldPermissions },
                new { entity.NameEn, entity.IsActive, Permissions = desired }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.Security.RolesDelete) is { } authError)
            return authError;

        var entity = await db.Roles.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Role.NotFound", "Role not found.", ErrorType.NotFound);

        if (entity.IsSystemRole)
            return Result.Failure("Role.SystemProtected", "System roles cannot be deleted.", ErrorType.BusinessRule);

        if (await db.Users.AnyAsync(u => u.RoleId == id, cancellationToken))
            return Result.Failure("Role.InUse", "Cannot delete a role assigned to users. Reassign or deactivate instead.", ErrorType.BusinessRule);

        db.Roles.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(Role), id.ToString(), new { entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }
}
