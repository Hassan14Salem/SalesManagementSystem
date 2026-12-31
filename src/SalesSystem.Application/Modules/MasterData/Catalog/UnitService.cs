using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Catalog;

public interface IUnitService
{
    Task<Result<PagedResult<UnitDto>>> GetPagedAsync(UnitFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<UnitDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<UnitDto>> CreateAsync(CreateUnitRequest request, CancellationToken cancellationToken = default);
    Task<Result<UnitDto>> UpdateAsync(int id, UpdateUnitRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed class UnitService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IValidator<UnitFilterRequest> filterValidator,
    IValidator<CreateUnitRequest> createValidator,
    IValidator<UpdateUnitRequest> updateValidator) : IUnitService
{
    public Task<Result<PagedResult<UnitDto>>> GetPagedAsync(UnitFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<UnitDto>>(Permissions.MasterData.CatalogView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.Units.AsNoTracking();

            if (request.IsActive.HasValue)
                query = query.Where(u => u.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(u => u.NameAr.Contains(term) || u.NameEn.Contains(term));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("namear", false) => query.OrderBy(u => u.NameAr).ThenBy(u => u.Id),
                ("namear", true) => query.OrderByDescending(u => u.NameAr).ThenByDescending(u => u.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(u => u.NameEn).ThenByDescending(u => u.Id)
                    : query.OrderBy(u => u.NameEn).ThenBy(u => u.Id)
            };

            var paged = await query
                .Select(u => new UnitDto(u.Id, u.NameAr, u.NameEn, u.IsActive, u.CreatedAtUtc, u.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<UnitDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<UnitDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<UnitDto>(Permissions.MasterData.CatalogView) is { } authError)
            return authError;

        var dto = await db.Units.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new UnitDto(u.Id, u.NameAr, u.NameEn, u.IsActive, u.CreatedAtUtc, u.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<UnitDto>.Failure("Unit.NotFound", "Unit not found.", ErrorType.NotFound)
            : Result<UnitDto>.Success(dto);
    }

    public Task<Result<UnitDto>> CreateAsync(CreateUnitRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<UnitDto>(Permissions.MasterData.CatalogCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            if (await db.Units.AnyAsync(u => u.NameAr == nameAr || u.NameEn == nameEn, cancellationToken))
                return Result<UnitDto>.Failure("Unit.Duplicate", "A unit with the same name already exists.", ErrorType.Conflict);

            var entity = new Unit { NameAr = nameAr, NameEn = nameEn, IsActive = request.IsActive };
            db.Units.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            await auditLogger.LogAsync("Create", nameof(Unit), entity.Id.ToString(), null, new { entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return Result<UnitDto>.Success(new UnitDto(entity.Id, entity.NameAr, entity.NameEn, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, cancellationToken);
    }

    public Task<Result<UnitDto>> UpdateAsync(int id, UpdateUnitRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<UnitDto>(Permissions.MasterData.CatalogUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Units.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
            if (entity is null)
                return Result<UnitDto>.Failure("Unit.NotFound", "Unit not found.", ErrorType.NotFound);

            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            if (await db.Units.AnyAsync(u => u.Id != id && (u.NameAr == nameAr || u.NameEn == nameEn), cancellationToken))
                return Result<UnitDto>.Failure("Unit.Duplicate", "A unit with the same name already exists.", ErrorType.Conflict);

            var oldValues = new { entity.NameAr, entity.NameEn, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.NameAr = nameAr;
            entity.NameEn = nameEn;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(Unit), entity.Id.ToString(), oldValues, new { entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return Result<UnitDto>.Success(new UnitDto(entity.Id, entity.NameAr, entity.NameEn, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.CatalogDelete) is { } authError)
            return authError;

        var entity = await db.Units.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Unit.NotFound", "Unit not found.", ErrorType.NotFound);

        var inUse = await db.Products.AnyAsync(p => p.BaseUnitId == id, cancellationToken)
                    || await db.ProductUnits.AnyAsync(pu => pu.UnitId == id, cancellationToken);
        if (inUse)
            return Result.Failure("Unit.InUse", "Cannot delete a unit linked to products. Deactivate it instead.", ErrorType.BusinessRule);

        db.Units.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(Unit), id.ToString(), new { entity.NameAr, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }
}
