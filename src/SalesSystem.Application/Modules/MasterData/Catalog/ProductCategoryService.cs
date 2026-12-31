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

public interface IProductCategoryService
{
    Task<Result<PagedResult<ProductCategoryDto>>> GetPagedAsync(ProductCategoryFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<ProductCategoryDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<ProductCategoryDto>> CreateAsync(CreateProductCategoryRequest request, CancellationToken cancellationToken = default);
    Task<Result<ProductCategoryDto>> UpdateAsync(int id, UpdateProductCategoryRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed class ProductCategoryService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IValidator<ProductCategoryFilterRequest> filterValidator,
    IValidator<CreateProductCategoryRequest> createValidator,
    IValidator<UpdateProductCategoryRequest> updateValidator) : IProductCategoryService
{
    public Task<Result<PagedResult<ProductCategoryDto>>> GetPagedAsync(ProductCategoryFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<ProductCategoryDto>>(Permissions.MasterData.CatalogView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.ProductCategories.AsNoTracking();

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
                _ => request.SortDescending
                    ? query.OrderByDescending(c => c.NameEn).ThenByDescending(c => c.Id)
                    : query.OrderBy(c => c.NameEn).ThenBy(c => c.Id)
            };

            var paged = await query
                .Select(c => new ProductCategoryDto(c.Id, c.NameAr, c.NameEn, c.IsActive, c.CreatedAtUtc, c.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<ProductCategoryDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<ProductCategoryDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductCategoryDto>(Permissions.MasterData.CatalogView) is { } authError)
            return authError;

        var dto = await db.ProductCategories.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new ProductCategoryDto(c.Id, c.NameAr, c.NameEn, c.IsActive, c.CreatedAtUtc, c.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<ProductCategoryDto>.Failure("Category.NotFound", "Product category not found.", ErrorType.NotFound)
            : Result<ProductCategoryDto>.Success(dto);
    }

    public Task<Result<ProductCategoryDto>> CreateAsync(CreateProductCategoryRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductCategoryDto>(Permissions.MasterData.CatalogCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            if (await db.ProductCategories.AnyAsync(c => c.NameAr == nameAr || c.NameEn == nameEn, cancellationToken))
                return Result<ProductCategoryDto>.Failure("Category.Duplicate", "A category with the same name already exists.", ErrorType.Conflict);

            var entity = new ProductCategory { NameAr = nameAr, NameEn = nameEn, IsActive = request.IsActive };
            db.ProductCategories.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            await auditLogger.LogAsync("Create", nameof(ProductCategory), entity.Id.ToString(), null, new { entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return Result<ProductCategoryDto>.Success(new ProductCategoryDto(entity.Id, entity.NameAr, entity.NameEn, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, cancellationToken);
    }

    public Task<Result<ProductCategoryDto>> UpdateAsync(int id, UpdateProductCategoryRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductCategoryDto>(Permissions.MasterData.CatalogUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.ProductCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (entity is null)
                return Result<ProductCategoryDto>.Failure("Category.NotFound", "Product category not found.", ErrorType.NotFound);

            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            if (await db.ProductCategories.AnyAsync(c => c.Id != id && (c.NameAr == nameAr || c.NameEn == nameEn), cancellationToken))
                return Result<ProductCategoryDto>.Failure("Category.Duplicate", "A category with the same name already exists.", ErrorType.Conflict);

            var oldValues = new { entity.NameAr, entity.NameEn, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.NameAr = nameAr;
            entity.NameEn = nameEn;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(ProductCategory), entity.Id.ToString(), oldValues, new { entity.NameAr, entity.NameEn, entity.IsActive }, cancellationToken);

            return Result<ProductCategoryDto>.Success(new ProductCategoryDto(entity.Id, entity.NameAr, entity.NameEn, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.CatalogDelete) is { } authError)
            return authError;

        var entity = await db.ProductCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Category.NotFound", "Product category not found.", ErrorType.NotFound);

        var hasProducts = await db.Products.AnyAsync(p => p.CategoryId == id, cancellationToken);
        if (hasProducts)
            return Result.Failure("Category.InUse", "Cannot delete a category linked to products. Deactivate it instead.", ErrorType.BusinessRule);

        db.ProductCategories.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(ProductCategory), id.ToString(), new { entity.NameAr, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }
}
