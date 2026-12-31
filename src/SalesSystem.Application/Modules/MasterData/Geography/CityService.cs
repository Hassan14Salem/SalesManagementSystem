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

public interface ICityService
{
    Task<Result<PagedResult<CityDto>>> GetPagedAsync(CityFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<CityDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<CityDto>> CreateAsync(CreateCityRequest request, CancellationToken cancellationToken = default);
    Task<Result<CityDto>> UpdateAsync(int id, UpdateCityRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed class CityService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IValidator<CityFilterRequest> filterValidator,
    IValidator<CreateCityRequest> createValidator,
    IValidator<UpdateCityRequest> updateValidator) : ICityService
{
    public Task<Result<PagedResult<CityDto>>> GetPagedAsync(CityFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<CityDto>>(Permissions.MasterData.GeographyView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.Cities.AsNoTracking();

            if (request.CountryId.HasValue)
                query = query.Where(c => c.CountryId == request.CountryId.Value);

            if (request.IsActive.HasValue)
                query = query.Where(c => c.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(c => c.NameAr.Contains(term) || c.NameEn.Contains(term) || c.Country.NameAr.Contains(term) || c.Country.NameEn.Contains(term));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("namear", false) => query.OrderBy(c => c.NameAr).ThenBy(c => c.Id),
                ("namear", true) => query.OrderByDescending(c => c.NameAr).ThenByDescending(c => c.Id),
                ("nameen", false) => query.OrderBy(c => c.NameEn).ThenBy(c => c.Id),
                ("nameen", true) => query.OrderByDescending(c => c.NameEn).ThenByDescending(c => c.Id),
                ("country", false) => query.OrderBy(c => c.Country.NameEn).ThenBy(c => c.Id),
                ("country", true) => query.OrderByDescending(c => c.Country.NameEn).ThenByDescending(c => c.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(c => c.Id)
                    : query.OrderBy(c => c.NameEn).ThenBy(c => c.Id)
            };

            var paged = await query
                .Select(c => new CityDto(
                    c.Id, c.CountryId, c.Country.NameAr, c.Country.NameEn,
                    c.NameAr, c.NameEn, c.IsActive, c.CreatedAtUtc, c.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<CityDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<CityDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CityDto>(Permissions.MasterData.GeographyView) is { } authError)
            return authError;

        var dto = await db.Cities.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CityDto(
                c.Id, c.CountryId, c.Country.NameAr, c.Country.NameEn,
                c.NameAr, c.NameEn, c.IsActive, c.CreatedAtUtc, c.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<CityDto>.Failure("City.NotFound", "City not found.", ErrorType.NotFound)
            : Result<CityDto>.Success(dto);
    }

    public Task<Result<CityDto>> CreateAsync(CreateCityRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CityDto>(Permissions.MasterData.GeographyCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var countryExists = await db.Countries.AnyAsync(c => c.Id == request.CountryId, cancellationToken);
            if (!countryExists)
                return Result<CityDto>.Failure("Country.NotFound", "Selected country does not exist.", ErrorType.NotFound);

            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            var duplicate = await db.Cities.AnyAsync(
                c => c.CountryId == request.CountryId && (c.NameAr == nameAr || c.NameEn == nameEn), cancellationToken);
            if (duplicate)
                return Result<CityDto>.Failure("City.Duplicate", "A city with the same name already exists in this country.", ErrorType.Conflict);

            var entity = new City { CountryId = request.CountryId, NameAr = nameAr, NameEn = nameEn, IsActive = request.IsActive };
            db.Cities.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            await auditLogger.LogAsync("Create", nameof(City), entity.Id.ToString(), null, new { entity.CountryId, entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<CityDto>> UpdateAsync(int id, UpdateCityRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CityDto>(Permissions.MasterData.GeographyUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Cities.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (entity is null)
                return Result<CityDto>.Failure("City.NotFound", "City not found.", ErrorType.NotFound);

            var countryExists = await db.Countries.AnyAsync(c => c.Id == request.CountryId, cancellationToken);
            if (!countryExists)
                return Result<CityDto>.Failure("Country.NotFound", "Selected country does not exist.", ErrorType.NotFound);

            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            var duplicate = await db.Cities.AnyAsync(
                c => c.Id != id && c.CountryId == request.CountryId && (c.NameAr == nameAr || c.NameEn == nameEn), cancellationToken);
            if (duplicate)
                return Result<CityDto>.Failure("City.Duplicate", "A city with the same name already exists in this country.", ErrorType.Conflict);

            var oldValues = new { entity.CountryId, entity.NameAr, entity.NameEn, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.CountryId = request.CountryId;
            entity.NameAr = nameAr;
            entity.NameEn = nameEn;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(City), entity.Id.ToString(), oldValues, new { entity.CountryId, entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.GeographyDelete) is { } authError)
            return authError;

        var entity = await db.Cities.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("City.NotFound", "City not found.", ErrorType.NotFound);

        var hasAreas = await db.Areas.AnyAsync(a => a.CityId == id, cancellationToken);
        if (hasAreas)
            return Result.Failure("City.InUse", "Cannot delete a city that has linked areas. Deactivate it instead.", ErrorType.BusinessRule);

        db.Cities.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(City), id.ToString(), new { entity.NameAr, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }
}
