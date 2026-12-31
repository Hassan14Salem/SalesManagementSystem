using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Catalog;

public interface IProductService
{
    Task<Result<PagedResult<ProductDto>>> GetPagedAsync(ProductFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<ProductDetailDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<ProductDetailDto>> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default);
    Task<Result<ProductDetailDto>> UpdateAsync(int id, UpdateProductRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(ProductFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(ProductFilterRequest request, bool isRtl, CancellationToken cancellationToken = default);
}

public sealed class ProductService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IMasterDataUsageGuard usageGuard,
    IAuditLogger auditLogger,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<ProductFilterRequest> filterValidator,
    IValidator<CreateProductRequest> createValidator,
    IValidator<UpdateProductRequest> updateValidator) : IProductService
{
    private IQueryable<Product> BuildFilteredQuery(ProductFilterRequest request)
    {
        var query = db.Products.AsNoTracking();

        if (request.CategoryId.HasValue)
            query = query.Where(p => p.CategoryId == request.CategoryId.Value);

        if (request.IsActive.HasValue)
            query = query.Where(p => p.IsActive == request.IsActive.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(p =>
                p.Code.Contains(term) ||
                p.NameAr.Contains(term) ||
                p.NameEn.Contains(term));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("code", false) => query.OrderBy(p => p.Code).ThenBy(p => p.Id),
            ("code", true) => query.OrderByDescending(p => p.Code).ThenByDescending(p => p.Id),
            ("namear", false) => query.OrderBy(p => p.NameAr).ThenBy(p => p.Id),
            ("namear", true) => query.OrderByDescending(p => p.NameAr).ThenByDescending(p => p.Id),
            ("price", false) => query.OrderBy(p => p.DefaultSellingPrice).ThenBy(p => p.Id),
            ("price", true) => query.OrderByDescending(p => p.DefaultSellingPrice).ThenByDescending(p => p.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(p => p.NameEn).ThenByDescending(p => p.Id)
                : query.OrderBy(p => p.NameEn).ThenBy(p => p.Id)
        };
    }

    public Task<Result<PagedResult<ProductDto>>> GetPagedAsync(ProductFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<ProductDto>>(Permissions.MasterData.CatalogView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var paged = await BuildFilteredQuery(request)
                .Select(p => new ProductDto(
                    p.Id,
                    p.Code,
                    p.NameAr,
                    p.NameEn,
                    p.Description,
                    p.CategoryId,
                    p.Category.NameAr,
                    p.Category.NameEn,
                    p.BaseUnitId,
                    p.BaseUnit.NameAr,
                    p.BaseUnit.NameEn,
                    p.DefaultSellingPrice,
                    p.IsActive,
                    p.CreatedAtUtc,
                    p.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<ProductDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<ProductDetailDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductDetailDto>(Permissions.MasterData.CatalogView) is { } authError)
            return authError;

        var dto = await db.Products.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new ProductDetailDto(
                p.Id,
                p.Code,
                p.NameAr,
                p.NameEn,
                p.Description,
                p.CategoryId,
                p.Category.NameAr,
                p.Category.NameEn,
                p.BaseUnitId,
                p.BaseUnit.NameAr,
                p.BaseUnit.NameEn,
                p.DefaultSellingPrice,
                p.IsActive,
                p.CreatedAtUtc,
                p.RowVersion,
                p.ProductUnits
                    .OrderBy(u => u.ConversionFactor)
                    .Select(u => new ProductUnitDto(
                        u.Id,
                        u.UnitId,
                        u.Unit.NameAr,
                        u.Unit.NameEn,
                        u.ConversionFactor,
                        u.IsPurchaseUnit,
                        u.IsSalesUnit))
                    .ToList()))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<ProductDetailDto>.Failure("Product.NotFound", "Product not found.", ErrorType.NotFound)
            : Result<ProductDetailDto>.Success(dto);
    }

    public Task<Result<ProductDetailDto>> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductDetailDto>(Permissions.MasterData.CatalogCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var code = request.Code.Trim();
            if (await db.Products.AnyAsync(p => p.Code == code, cancellationToken))
                return Result<ProductDetailDto>.Failure("Product.DuplicateCode", $"Product code '{code}' already exists.", ErrorType.Conflict);

            var refError = await ValidateReferencesAsync(request.CategoryId, request.BaseUnitId, request.AdditionalUnits, cancellationToken);
            if (refError is not null)
                return refError;

            var entity = new Product
            {
                Code = code,
                NameAr = request.NameAr.Trim(),
                NameEn = request.NameEn.Trim(),
                Description = request.Description?.Trim(),
                CategoryId = request.CategoryId,
                BaseUnitId = request.BaseUnitId,
                DefaultSellingPrice = request.DefaultSellingPrice,
                IsActive = request.IsActive
            };

            foreach (var unit in request.AdditionalUnits)
            {
                entity.ProductUnits.Add(new ProductUnit
                {
                    UnitId = unit.UnitId,
                    ConversionFactor = unit.ConversionFactor,
                    IsPurchaseUnit = unit.IsPurchaseUnit,
                    IsSalesUnit = unit.IsSalesUnit
                });
            }

            db.Products.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            await auditLogger.LogAsync("Create", nameof(Product), entity.Id.ToString(), null,
                new { entity.Code, entity.NameEn, entity.CategoryId, entity.BaseUnitId, entity.DefaultSellingPrice }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<ProductDetailDto>> UpdateAsync(int id, UpdateProductRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductDetailDto>(Permissions.MasterData.CatalogUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Products
                .Include(p => p.ProductUnits)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (entity is null)
                return Result<ProductDetailDto>.Failure("Product.NotFound", "Product not found.", ErrorType.NotFound);

            var code = request.Code.Trim();
            if (await db.Products.AnyAsync(p => p.Id != id && p.Code == code, cancellationToken))
                return Result<ProductDetailDto>.Failure("Product.DuplicateCode", $"Product code '{code}' already exists.", ErrorType.Conflict);

            var refError = await ValidateReferencesAsync(request.CategoryId, request.BaseUnitId, request.AdditionalUnits, cancellationToken);
            if (refError is not null)
                return refError;

            var oldValues = new { entity.Code, entity.NameEn, entity.CategoryId, entity.BaseUnitId, entity.DefaultSellingPrice, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);

            entity.Code = code;
            entity.NameAr = request.NameAr.Trim();
            entity.NameEn = request.NameEn.Trim();
            entity.Description = request.Description?.Trim();
            entity.CategoryId = request.CategoryId;
            entity.BaseUnitId = request.BaseUnitId;
            entity.DefaultSellingPrice = request.DefaultSellingPrice;
            entity.IsActive = request.IsActive;

            var requestedUnitIds = request.AdditionalUnits.Select(u => u.UnitId).ToHashSet();
            var toRemove = entity.ProductUnits.Where(u => !requestedUnitIds.Contains(u.UnitId)).ToList();
            foreach (var rem in toRemove)
                entity.ProductUnits.Remove(rem);

            foreach (var reqUnit in request.AdditionalUnits)
            {
                var existing = entity.ProductUnits.FirstOrDefault(u => u.UnitId == reqUnit.UnitId);
                if (existing is null)
                {
                    entity.ProductUnits.Add(new ProductUnit
                    {
                        UnitId = reqUnit.UnitId,
                        ConversionFactor = reqUnit.ConversionFactor,
                        IsPurchaseUnit = reqUnit.IsPurchaseUnit,
                        IsSalesUnit = reqUnit.IsSalesUnit
                    });
                }
                else
                {
                    existing.ConversionFactor = reqUnit.ConversionFactor;
                    existing.IsPurchaseUnit = reqUnit.IsPurchaseUnit;
                    existing.IsSalesUnit = reqUnit.IsSalesUnit;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(Product), entity.Id.ToString(), oldValues,
                new { entity.Code, entity.NameEn, entity.CategoryId, entity.BaseUnitId, entity.DefaultSellingPrice, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.CatalogDelete) is { } authError)
            return authError;

        var entity = await db.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Product.NotFound", "Product not found.", ErrorType.NotFound);

        if (await db.ProductBatches.AnyAsync(b => b.ProductId == id, cancellationToken))
            return Result.Failure("Product.HasBatches", "Cannot delete a product that has batches. Deactivate it instead.", ErrorType.BusinessRule);

        if (await usageGuard.ProductHasTransactionsAsync(id, cancellationToken))
            return Result.Failure("Product.HasTransactions", "Cannot delete a product with stock or invoice transactions. Deactivate it instead.", ErrorType.BusinessRule);

        db.Products.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(Product), id.ToString(), new { entity.Code, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }

    public async Task<Result<ExportFileResponse>> ExportExcelAsync(ProductFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildExportRowsAsync(request, cancellationToken);
        var columns = new List<ExportColumn<ProductDto>>
        {
            new("Code", x => x.Code),
            new("Name (AR)", x => x.NameAr),
            new("Name (EN)", x => x.NameEn),
            new("Category", x => x.CategoryNameEn),
            new("Base Unit", x => x.BaseUnitNameEn),
            new("Default Selling Price", x => x.DefaultSellingPrice),
            new("Active", x => x.IsActive ? "Yes" : "No")
        };

        return Result<ExportFileResponse>.Success(excelExport.Export("Products", "products", rows, columns));
    }

    public async Task<Result<ExportFileResponse>> ExportPdfAsync(ProductFilterRequest request, bool isRtl, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildExportRowsAsync(request, cancellationToken);
        var columns = isRtl
            ? new List<ExportColumn<ProductDto>>
            {
                new("الكود", x => x.Code),
                new("الاسم بالعربية", x => x.NameAr),
                new("التصنيف", x => x.CategoryNameAr),
                new("الوحدة الأساسية", x => x.BaseUnitNameAr),
                new("سعر البيع الافتراضي", x => x.DefaultSellingPrice.ToString("N2")),
                new("الحالة", x => x.IsActive ? "نشط" : "غير نشط")
            }
            : new List<ExportColumn<ProductDto>>
            {
                new("Code", x => x.Code),
                new("Name (EN)", x => x.NameEn),
                new("Category", x => x.CategoryNameEn),
                new("Base Unit", x => x.BaseUnitNameEn),
                new("Default Price", x => x.DefaultSellingPrice.ToString("N2")),
                new("Status", x => x.IsActive ? "Active" : "Inactive")
            };

        return Result<ExportFileResponse>.Success(
            pdfExport.ExportTable(isRtl ? "قائمة المنتجات" : "Products Report", "products", isRtl, rows, columns));
    }

    private Task<List<ProductDto>> BuildExportRowsAsync(ProductFilterRequest request, CancellationToken cancellationToken) =>
        BuildFilteredQuery(request)
            .Take(5000)
            .Select(p => new ProductDto(
                p.Id, p.Code, p.NameAr, p.NameEn, p.Description,
                p.CategoryId, p.Category.NameAr, p.Category.NameEn,
                p.BaseUnitId, p.BaseUnit.NameAr, p.BaseUnit.NameEn,
                p.DefaultSellingPrice, p.IsActive, p.CreatedAtUtc, p.RowVersion))
            .ToListAsync(cancellationToken);

    private async Task<Result<ProductDetailDto>?> ValidateReferencesAsync(
        int categoryId,
        int baseUnitId,
        IReadOnlyList<SaveProductUnitRequest> additionalUnits,
        CancellationToken cancellationToken)
    {
        if (!await db.ProductCategories.AnyAsync(c => c.Id == categoryId, cancellationToken))
            return Result<ProductDetailDto>.Failure("Category.NotFound", "Selected category does not exist.", ErrorType.NotFound);

        var requiredUnitIds = additionalUnits.Select(u => u.UnitId).Append(baseUnitId).Distinct().ToList();
        var existingUnitCount = await db.Units.CountAsync(u => requiredUnitIds.Contains(u.Id), cancellationToken);
        if (existingUnitCount != requiredUnitIds.Count)
            return Result<ProductDetailDto>.Failure("Unit.NotFound", "One or more selected units do not exist.", ErrorType.NotFound);

        return null;
    }
}
