using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Warehouses;

public interface ISalesRepresentativeService
{
    Task<Result<PagedResult<SalesRepresentativeDto>>> GetPagedAsync(SalesRepresentativeFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<SalesRepresentativeDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<SalesRepresentativeDto>> CreateAsync(CreateSalesRepresentativeRequest request, CancellationToken cancellationToken = default);
    Task<Result<SalesRepresentativeDto>> UpdateAsync(int id, UpdateSalesRepresentativeRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed class SalesRepresentativeService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IValidator<SalesRepresentativeFilterRequest> filterValidator,
    IValidator<CreateSalesRepresentativeRequest> createValidator,
    IValidator<UpdateSalesRepresentativeRequest> updateValidator) : ISalesRepresentativeService
{
    public Task<Result<PagedResult<SalesRepresentativeDto>>> GetPagedAsync(SalesRepresentativeFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<SalesRepresentativeDto>>(Permissions.MasterData.WarehousesView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.SalesRepresentatives.AsNoTracking();

            if (request.IsActive.HasValue)
                query = query.Where(r => r.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(r => r.Code.Contains(term) || r.NameAr.Contains(term) || r.NameEn.Contains(term));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("code", false) => query.OrderBy(r => r.Code).ThenBy(r => r.Id),
                ("code", true) => query.OrderByDescending(r => r.Code).ThenByDescending(r => r.Id),
                ("namear", false) => query.OrderBy(r => r.NameAr).ThenBy(r => r.Id),
                ("namear", true) => query.OrderByDescending(r => r.NameAr).ThenByDescending(r => r.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(r => r.NameEn).ThenByDescending(r => r.Id)
                    : query.OrderBy(r => r.NameEn).ThenBy(r => r.Id)
            };

            var paged = await query
                .Select(r => new SalesRepresentativeDto(r.Id, r.Code, r.NameAr, r.NameEn, r.Phone, r.UserId, r.IsActive, r.CreatedAtUtc, r.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<SalesRepresentativeDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<SalesRepresentativeDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<SalesRepresentativeDto>(Permissions.MasterData.WarehousesView) is { } authError)
            return authError;

        var dto = await db.SalesRepresentatives.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new SalesRepresentativeDto(r.Id, r.Code, r.NameAr, r.NameEn, r.Phone, r.UserId, r.IsActive, r.CreatedAtUtc, r.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<SalesRepresentativeDto>.Failure("SalesRep.NotFound", "Sales representative not found.", ErrorType.NotFound)
            : Result<SalesRepresentativeDto>.Success(dto);
    }

    public Task<Result<SalesRepresentativeDto>> CreateAsync(CreateSalesRepresentativeRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<SalesRepresentativeDto>(Permissions.MasterData.WarehousesCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var code = request.Code.Trim();
            if (await db.SalesRepresentatives.AnyAsync(r => r.Code == code, cancellationToken))
                return Result<SalesRepresentativeDto>.Failure("SalesRep.DuplicateCode", $"Sales representative code '{code}' already exists.", ErrorType.Conflict);

            if (request.UserId.HasValue)
            {
                if (!await db.Users.AnyAsync(u => u.Id == request.UserId.Value, cancellationToken))
                    return Result<SalesRepresentativeDto>.Failure("User.NotFound", "Linked user account does not exist.", ErrorType.NotFound);
                if (await db.SalesRepresentatives.AnyAsync(r => r.UserId == request.UserId.Value, cancellationToken))
                    return Result<SalesRepresentativeDto>.Failure("SalesRep.UserAlreadyLinked", "This user is already linked to another sales representative.", ErrorType.Conflict);
            }

            var entity = new SalesRepresentative
            {
                Code = code,
                NameAr = request.NameAr.Trim(),
                NameEn = request.NameEn.Trim(),
                Phone = request.Phone?.Trim(),
                UserId = request.UserId,
                IsActive = request.IsActive
            };

            db.SalesRepresentatives.Add(entity);
            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Create", nameof(SalesRepresentative), entity.Id.ToString(), null, new { entity.Code, entity.NameEn }, cancellationToken);

            return Result<SalesRepresentativeDto>.Success(new SalesRepresentativeDto(entity.Id, entity.Code, entity.NameAr, entity.NameEn, entity.Phone, entity.UserId, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, cancellationToken);
    }

    public Task<Result<SalesRepresentativeDto>> UpdateAsync(int id, UpdateSalesRepresentativeRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<SalesRepresentativeDto>(Permissions.MasterData.WarehousesUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.SalesRepresentatives.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
            if (entity is null)
                return Result<SalesRepresentativeDto>.Failure("SalesRep.NotFound", "Sales representative not found.", ErrorType.NotFound);

            var code = request.Code.Trim();
            if (await db.SalesRepresentatives.AnyAsync(r => r.Id != id && r.Code == code, cancellationToken))
                return Result<SalesRepresentativeDto>.Failure("SalesRep.DuplicateCode", $"Sales representative code '{code}' already exists.", ErrorType.Conflict);

            if (request.UserId.HasValue)
            {
                if (!await db.Users.AnyAsync(u => u.Id == request.UserId.Value, cancellationToken))
                    return Result<SalesRepresentativeDto>.Failure("User.NotFound", "Linked user account does not exist.", ErrorType.NotFound);
                if (await db.SalesRepresentatives.AnyAsync(r => r.Id != id && r.UserId == request.UserId.Value, cancellationToken))
                    return Result<SalesRepresentativeDto>.Failure("SalesRep.UserAlreadyLinked", "This user is already linked to another sales representative.", ErrorType.Conflict);
            }

            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.Code = code;
            entity.NameAr = request.NameAr.Trim();
            entity.NameEn = request.NameEn.Trim();
            entity.Phone = request.Phone?.Trim();
            entity.UserId = request.UserId;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(SalesRepresentative), entity.Id.ToString(), null, new { entity.Code, entity.NameEn, entity.IsActive }, cancellationToken);

            return Result<SalesRepresentativeDto>.Success(new SalesRepresentativeDto(entity.Id, entity.Code, entity.NameAr, entity.NameEn, entity.Phone, entity.UserId, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.WarehousesDelete) is { } authError)
            return authError;

        var entity = await db.SalesRepresentatives.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("SalesRep.NotFound", "Sales representative not found.", ErrorType.NotFound);

        var hasWarehouse = await db.Warehouses.AnyAsync(w => w.SalesRepresentativeId == id, cancellationToken);
        if (hasWarehouse)
            return Result.Failure("SalesRep.InUse", "Cannot delete a sales representative linked to a warehouse. Deactivate instead.", ErrorType.BusinessRule);

        db.SalesRepresentatives.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(SalesRepresentative), id.ToString(), new { entity.Code, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }
}
