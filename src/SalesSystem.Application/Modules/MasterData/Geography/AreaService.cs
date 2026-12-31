using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Geography;

public interface IAreaService
{
    Task<Result<PagedResult<AreaDto>>> GetPagedAsync(AreaFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<AreaDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<AreaDto>> CreateAsync(CreateAreaRequest request, CancellationToken cancellationToken = default);
    Task<Result<AreaDto>> UpdateAsync(int id, UpdateAreaRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed class AreaService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IValidator<AreaFilterRequest> filterValidator,
    IValidator<CreateAreaRequest> createValidator,
    IValidator<UpdateAreaRequest> updateValidator) : IAreaService
{
    public Task<Result<PagedResult<AreaDto>>> GetPagedAsync(AreaFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<AreaDto>>(Permissions.MasterData.GeographyView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.Areas.AsNoTracking();

            if (request.CountryId.HasValue)
                query = query.Where(a => a.City.CountryId == request.CountryId.Value);

            if (request.CityId.HasValue)
                query = query.Where(a => a.CityId == request.CityId.Value);

            if (request.IsActive.HasValue)
                query = query.Where(a => a.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(a =>
                    a.NameAr.Contains(term) ||
                    a.NameEn.Contains(term) ||
                    a.City.NameAr.Contains(term) ||
                    a.City.NameEn.Contains(term));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("namear", false) => query.OrderBy(a => a.NameAr).ThenBy(a => a.Id),
                ("namear", true) => query.OrderByDescending(a => a.NameAr).ThenByDescending(a => a.Id),
                ("nameen", false) => query.OrderBy(a => a.NameEn).ThenBy(a => a.Id),
                ("nameen", true) => query.OrderByDescending(a => a.NameEn).ThenByDescending(a => a.Id),
                ("city", false) => query.OrderBy(a => a.City.NameEn).ThenBy(a => a.Id),
                ("city", true) => query.OrderByDescending(a => a.City.NameEn).ThenByDescending(a => a.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(a => a.Id)
                    : query.OrderBy(a => a.NameEn).ThenBy(a => a.Id)
            };

            var paged = await query
                .Select(a => new AreaDto(
                    a.Id, a.CityId, a.City.NameAr, a.City.NameEn,
                    a.City.CountryId, a.City.Country.NameAr, a.City.Country.NameEn,
                    a.NameAr, a.NameEn, a.IsActive, a.CreatedAtUtc, a.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<AreaDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<AreaDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<AreaDto>(Permissions.MasterData.GeographyView) is { } authError)
            return authError;

        var dto = await db.Areas.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new AreaDto(
                a.Id, a.CityId, a.City.NameAr, a.City.NameEn,
                a.City.CountryId, a.City.Country.NameAr, a.City.Country.NameEn,
                a.NameAr, a.NameEn, a.IsActive, a.CreatedAtUtc, a.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<AreaDto>.Failure("Area.NotFound", "Area not found.", ErrorType.NotFound)
            : Result<AreaDto>.Success(dto);
    }

    public Task<Result<AreaDto>> CreateAsync(CreateAreaRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<AreaDto>(Permissions.MasterData.GeographyCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var cityExists = await db.Cities.AnyAsync(c => c.Id == request.CityId, cancellationToken);
            if (!cityExists)
                return Result<AreaDto>.Failure("City.NotFound", "Selected city does not exist.", ErrorType.NotFound);

            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            var duplicate = await db.Areas.AnyAsync(
                a => a.CityId == request.CityId && (a.NameAr == nameAr || a.NameEn == nameEn), cancellationToken);
            if (duplicate)
                return Result<AreaDto>.Failure("Area.Duplicate", "An area with the same name already exists in this city.", ErrorType.Conflict);

            var entity = new Area { CityId = request.CityId, NameAr = nameAr, NameEn = nameEn, IsActive = request.IsActive };
            db.Areas.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            await auditLogger.LogAsync("Create", nameof(Area), entity.Id.ToString(), null, new { entity.CityId, entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<AreaDto>> UpdateAsync(int id, UpdateAreaRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<AreaDto>(Permissions.MasterData.GeographyUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Areas.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
            if (entity is null)
                return Result<AreaDto>.Failure("Area.NotFound", "Area not found.", ErrorType.NotFound);

            var cityExists = await db.Cities.AnyAsync(c => c.Id == request.CityId, cancellationToken);
            if (!cityExists)
                return Result<AreaDto>.Failure("City.NotFound", "Selected city does not exist.", ErrorType.NotFound);

            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            var duplicate = await db.Areas.AnyAsync(
                a => a.Id != id && a.CityId == request.CityId && (a.NameAr == nameAr || a.NameEn == nameEn), cancellationToken);
            if (duplicate)
                return Result<AreaDto>.Failure("Area.Duplicate", "An area with the same name already exists in this city.", ErrorType.Conflict);

            var oldValues = new { entity.CityId, entity.NameAr, entity.NameEn, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.CityId = request.CityId;
            entity.NameAr = nameAr;
            entity.NameEn = nameEn;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(Area), entity.Id.ToString(), oldValues, new { entity.CityId, entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.GeographyDelete) is { } authError)
            return authError;

        var entity = await db.Areas.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Area.NotFound", "Area not found.", ErrorType.NotFound);

        var inUse = await db.Customers.AnyAsync(c => c.AreaId == id, cancellationToken)
                    || await db.Suppliers.AnyAsync(s => s.AreaId == id, cancellationToken);
        if (inUse)
            return Result.Failure("Area.InUse", "Cannot delete an area linked to customers or suppliers. Deactivate it instead.", ErrorType.BusinessRule);

        db.Areas.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(Area), id.ToString(), new { entity.NameAr, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }
}
