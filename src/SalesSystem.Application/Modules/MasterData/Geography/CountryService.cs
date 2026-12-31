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

public interface ICountryService
{
    Task<Result<PagedResult<CountryDto>>> GetPagedAsync(CountryFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<CountryDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<CountryDto>> CreateAsync(CreateCountryRequest request, CancellationToken cancellationToken = default);
    Task<Result<CountryDto>> UpdateAsync(int id, UpdateCountryRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed class CountryService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IValidator<CountryFilterRequest> filterValidator,
    IValidator<CreateCountryRequest> createValidator,
    IValidator<UpdateCountryRequest> updateValidator) : ICountryService
{
    public Task<Result<PagedResult<CountryDto>>> GetPagedAsync(CountryFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<CountryDto>>(Permissions.MasterData.GeographyView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.Countries.AsNoTracking();

            if (request.IsActive.HasValue)
                query = query.Where(c => c.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(c => c.NameAr.Contains(term) || c.NameEn.Contains(term));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("namear", false) => query.OrderBy(c => c.NameAr).ThenBy(c => c.Id),
                ("namear", true) => query.OrderByDescending(c => c.NameAr).ThenByDescending(c => c.Id),
                ("nameen", false) => query.OrderBy(c => c.NameEn).ThenBy(c => c.Id),
                ("nameen", true) => query.OrderByDescending(c => c.NameEn).ThenByDescending(c => c.Id),
                ("isactive", false) => query.OrderBy(c => c.IsActive).ThenBy(c => c.Id),
                ("isactive", true) => query.OrderByDescending(c => c.IsActive).ThenByDescending(c => c.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(c => c.Id)
                    : query.OrderBy(c => c.NameEn).ThenBy(c => c.Id)
            };

            var paged = await query
                .Select(c => new CountryDto(c.Id, c.NameAr, c.NameEn, c.IsActive, c.CreatedAtUtc, c.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<CountryDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<CountryDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CountryDto>(Permissions.MasterData.GeographyView) is { } authError)
            return authError;

        var dto = await db.Countries.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CountryDto(c.Id, c.NameAr, c.NameEn, c.IsActive, c.CreatedAtUtc, c.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<CountryDto>.Failure("Country.NotFound", "Country not found.", ErrorType.NotFound)
            : Result<CountryDto>.Success(dto);
    }

    public Task<Result<CountryDto>> CreateAsync(CreateCountryRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CountryDto>(Permissions.MasterData.GeographyCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            var duplicate = await db.Countries.AnyAsync(
                c => c.NameAr == nameAr || c.NameEn == nameEn, cancellationToken);
            if (duplicate)
                return Result<CountryDto>.Failure("Country.Duplicate", "A country with the same name already exists.", ErrorType.Conflict);

            var entity = new Country { NameAr = nameAr, NameEn = nameEn, IsActive = request.IsActive };
            db.Countries.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            await auditLogger.LogAsync("Create", nameof(Country), entity.Id.ToString(), null, new { entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return Result<CountryDto>.Success(new CountryDto(entity.Id, entity.NameAr, entity.NameEn, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, cancellationToken);
    }

    public Task<Result<CountryDto>> UpdateAsync(int id, UpdateCountryRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CountryDto>(Permissions.MasterData.GeographyUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Countries.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (entity is null)
                return Result<CountryDto>.Failure("Country.NotFound", "Country not found.", ErrorType.NotFound);

            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            var duplicate = await db.Countries.AnyAsync(
                c => c.Id != id && (c.NameAr == nameAr || c.NameEn == nameEn), cancellationToken);
            if (duplicate)
                return Result<CountryDto>.Failure("Country.Duplicate", "A country with the same name already exists.", ErrorType.Conflict);

            var oldValues = new { entity.NameAr, entity.NameEn, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.NameAr = nameAr;
            entity.NameEn = nameEn;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(Country), entity.Id.ToString(), oldValues, new { entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return Result<CountryDto>.Success(new CountryDto(entity.Id, entity.NameAr, entity.NameEn, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.GeographyDelete) is { } authError)
            return authError;

        var entity = await db.Countries.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Country.NotFound", "Country not found.", ErrorType.NotFound);

        var hasCities = await db.Cities.AnyAsync(c => c.CountryId == id, cancellationToken);
        if (hasCities)
            return Result.Failure("Country.InUse", "Cannot delete a country that has linked cities. Deactivate it instead.", ErrorType.BusinessRule);

        db.Countries.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(Country), id.ToString(), new { entity.NameAr, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }
}
