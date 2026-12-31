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

public interface IProductBatchService
{
    Task<Result<PagedResult<ProductBatchDto>>> GetPagedAsync(ProductBatchFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<ProductBatchDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<ProductBatchDto>> CreateAsync(CreateProductBatchRequest request, CancellationToken cancellationToken = default);
    Task<Result<ProductBatchDto>> UpdateAsync(int id, UpdateProductBatchRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(ProductBatchFilterRequest request, CancellationToken cancellationToken = default);
}

public sealed class ProductBatchService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IMasterDataUsageGuard usageGuard,
    IAuditLogger auditLogger,
    IExcelExportService excelExport,
    IValidator<ProductBatchFilterRequest> filterValidator,
    IValidator<CreateProductBatchRequest> createValidator,
    IValidator<UpdateProductBatchRequest> updateValidator) : IProductBatchService
{
    private IQueryable<ProductBatch> BuildFilteredQuery(ProductBatchFilterRequest request)
    {
        var query = db.ProductBatches.AsNoTracking();

        if (request.ProductId.HasValue)
            query = query.Where(b => b.ProductId == request.ProductId.Value);

        if (request.IsActive.HasValue)
            query = query.Where(b => b.IsActive == request.IsActive.Value);

        if (request.ExpiringBefore.HasValue)
            query = query.Where(b => b.ExpirationDate.HasValue && b.ExpirationDate.Value <= request.ExpiringBefore.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(b =>
                b.BatchNumber.Contains(term) ||
                b.Product.Code.Contains(term) ||
                b.Product.NameAr.Contains(term) ||
                b.Product.NameEn.Contains(term));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("batchnumber", false) => query.OrderBy(b => b.BatchNumber).ThenBy(b => b.Id),
            ("batchnumber", true) => query.OrderByDescending(b => b.BatchNumber).ThenByDescending(b => b.Id),
            ("expirationdate", false) => query.OrderBy(b => b.ExpirationDate).ThenBy(b => b.Id),
            ("expirationdate", true) => query.OrderByDescending(b => b.ExpirationDate).ThenByDescending(b => b.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(b => b.Id)
                : query.OrderBy(b => b.ExpirationDate).ThenBy(b => b.Id)
        };
    }

    public Task<Result<PagedResult<ProductBatchDto>>> GetPagedAsync(ProductBatchFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<ProductBatchDto>>(Permissions.MasterData.CatalogView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var paged = await BuildFilteredQuery(request)
                .Select(b => new ProductBatchDto(
                    b.Id,
                    b.ProductId,
                    b.Product.Code,
                    b.Product.NameAr,
                    b.Product.NameEn,
                    b.BatchNumber,
                    b.ProductionDate,
                    b.ExpirationDate,
                    b.IsActive,
                    b.CreatedAtUtc,
                    b.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<ProductBatchDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<ProductBatchDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductBatchDto>(Permissions.MasterData.CatalogView) is { } authError)
            return authError;

        var dto = await db.ProductBatches.AsNoTracking()
            .Where(b => b.Id == id)
            .Select(b => new ProductBatchDto(
                b.Id, b.ProductId, b.Product.Code, b.Product.NameAr, b.Product.NameEn,
                b.BatchNumber, b.ProductionDate, b.ExpirationDate, b.IsActive, b.CreatedAtUtc, b.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<ProductBatchDto>.Failure("Batch.NotFound", "Product batch not found.", ErrorType.NotFound)
            : Result<ProductBatchDto>.Success(dto);
    }

    public Task<Result<ProductBatchDto>> CreateAsync(CreateProductBatchRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductBatchDto>(Permissions.MasterData.CatalogCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (!await db.Products.AnyAsync(p => p.Id == request.ProductId, cancellationToken))
                return Result<ProductBatchDto>.Failure("Product.NotFound", "Selected product does not exist.", ErrorType.NotFound);

            var batchNumber = request.BatchNumber.Trim();
            if (await db.ProductBatches.AnyAsync(b => b.ProductId == request.ProductId && b.BatchNumber == batchNumber, cancellationToken))
                return Result<ProductBatchDto>.Failure("Batch.Duplicate", $"Batch '{batchNumber}' already exists for this product.", ErrorType.Conflict);

            var entity = new ProductBatch
            {
                ProductId = request.ProductId,
                BatchNumber = batchNumber,
                ProductionDate = request.ProductionDate,
                ExpirationDate = request.ExpirationDate,
                IsActive = request.IsActive
            };

            db.ProductBatches.Add(entity);
            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Create", nameof(ProductBatch), entity.Id.ToString(), null,
                new { entity.ProductId, entity.BatchNumber, entity.ExpirationDate }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<ProductBatchDto>> UpdateAsync(int id, UpdateProductBatchRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ProductBatchDto>(Permissions.MasterData.CatalogUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.ProductBatches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
            if (entity is null)
                return Result<ProductBatchDto>.Failure("Batch.NotFound", "Product batch not found.", ErrorType.NotFound);

            if (!await db.Products.AnyAsync(p => p.Id == request.ProductId, cancellationToken))
                return Result<ProductBatchDto>.Failure("Product.NotFound", "Selected product does not exist.", ErrorType.NotFound);

            var batchNumber = request.BatchNumber.Trim();
            if (await db.ProductBatches.AnyAsync(b => b.Id != id && b.ProductId == request.ProductId && b.BatchNumber == batchNumber, cancellationToken))
                return Result<ProductBatchDto>.Failure("Batch.Duplicate", $"Batch '{batchNumber}' already exists for this product.", ErrorType.Conflict);

            var oldValues = new { entity.ProductId, entity.BatchNumber, entity.ProductionDate, entity.ExpirationDate, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.ProductId = request.ProductId;
            entity.BatchNumber = batchNumber;
            entity.ProductionDate = request.ProductionDate;
            entity.ExpirationDate = request.ExpirationDate;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(ProductBatch), entity.Id.ToString(), oldValues,
                new { entity.ProductId, entity.BatchNumber, entity.ProductionDate, entity.ExpirationDate, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.CatalogDelete) is { } authError)
            return authError;

        var entity = await db.ProductBatches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Batch.NotFound", "Product batch not found.", ErrorType.NotFound);

        if (await usageGuard.ProductBatchHasTransactionsAsync(id, cancellationToken))
            return Result.Failure("Batch.HasTransactions", "Cannot delete a batch with stock transactions. Deactivate it instead.", ErrorType.BusinessRule);

        db.ProductBatches.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(ProductBatch), id.ToString(), new { entity.ProductId, entity.BatchNumber }, null, cancellationToken);

        return Result.Success();
    }

    public async Task<Result<ExportFileResponse>> ExportExcelAsync(ProductBatchFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildFilteredQuery(request)
            .Take(5000)
            .Select(b => new ProductBatchDto(
                b.Id, b.ProductId, b.Product.Code, b.Product.NameAr, b.Product.NameEn,
                b.BatchNumber, b.ProductionDate, b.ExpirationDate, b.IsActive, b.CreatedAtUtc, b.RowVersion))
            .ToListAsync(cancellationToken);

        var columns = new List<ExportColumn<ProductBatchDto>>
        {
            new("Product Code", x => x.ProductCode),
            new("Product Name", x => x.ProductNameEn),
            new("Batch Number", x => x.BatchNumber),
            new("Production Date", x => x.ProductionDate?.ToString("yyyy-MM-dd") ?? "-"),
            new("Expiration Date", x => x.ExpirationDate?.ToString("yyyy-MM-dd") ?? "-"),
            new("Active", x => x.IsActive ? "Yes" : "No")
        };

        return Result<ExportFileResponse>.Success(excelExport.Export("ProductBatches", "product-batches", rows, columns));
    }
}
