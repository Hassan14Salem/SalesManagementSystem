using System.Text.Json;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Import;
using SalesSystem.Application.Abstractions.Inventory;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Application.Modules.Inventory;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Import;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Domain.Entities.Financial;
using SalesSystem.Domain.Entities.Import;
using SalesSystem.Domain.Entities.Inventory;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Application.Modules.Import;

public interface IDataImportService
{
    ExportFileResponse GenerateTemplate(ImportType importType);
    Task<Result<object>> PreviewImportAsync(ImportType type, Stream excelStream, CancellationToken ct = default);
    Task<Result<CommitImportResultDto>> CommitImportAsync(CommitImportRequest request, CancellationToken ct = default);
    Task<Result<PagedResult<DataImportJobDto>>> GetHistoryAsync(DataImportJobFilterRequest request, CancellationToken ct = default);
}

public sealed class DataImportService(
    IApplicationDbContext db,
    IExcelImportService excelService,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    ISystemSettingsAccessor settingsAccessor,
    IFinancialVoucherService financialVoucherService,
    IStockMovementService stockMovementService,
    IValidator<CommitImportRequest> commitValidator,
    IValidator<DataImportJobFilterRequest> filterValidator,
    ILogger<DataImportService> logger) : IDataImportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ExportFileResponse GenerateTemplate(ImportType importType)
    {
        return excelService.GenerateTemplate(importType);
    }

    public async Task<Result<object>> PreviewImportAsync(ImportType type, Stream excelStream, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<object>(Permissions.DataImport.View) is { } authError)
            return authError;

        var rawResult = excelService.ParseSheet(excelStream);
        if (rawResult.IsFailure)
            return Result<object>.Failure(rawResult.Error!);

        var rawData = rawResult.Value!;
        if (rawData.Rows.Count == 0)
        {
            return Result<object>.Failure("Import.EmptySheet", "The uploaded sheet does not contain any data rows.", ErrorType.Validation);
        }

        return type switch
        {
            ImportType.Categories => await PreviewCategoriesAsync(rawData, ct),
            ImportType.Units => await PreviewUnitsAsync(rawData, ct),
            ImportType.Warehouses => await PreviewWarehousesAsync(rawData, ct),
            ImportType.Products => await PreviewProductsAsync(rawData, ct),
            ImportType.Customers => await PreviewCustomersAsync(rawData, ct),
            ImportType.Suppliers => await PreviewSuppliersAsync(rawData, ct),
            ImportType.InventoryOpeningBalance => await PreviewInventoryOpeningAsync(rawData, ct),
            ImportType.FinancialOpeningBalance => await PreviewFinancialOpeningAsync(rawData, ct),
            _ => Result<object>.Failure("Import.UnsupportedType", "Unsupported import type.", ErrorType.Validation)
        };
    }

    public async Task<Result<CommitImportResultDto>> CommitImportAsync(CommitImportRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<CommitImportResultDto>(Permissions.DataImport.Execute) is { } authError)
            return authError;

        return await commitValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var job = new DataImportJob
            {
                ImportType = request.ImportType,
                FileName = request.FileName.Trim(),
                Status = ImportJobStatus.Pending
            };

            db.DataImportJobs.Add(job);
            await db.SaveChangesAsync(ct);

            try
            {
                CommitImportResultDto result = request.ImportType switch
                {
                    ImportType.Categories => await CommitCategoriesAsync(job, request.RowsJson, ct),
                    ImportType.Units => await CommitUnitsAsync(job, request.RowsJson, ct),
                    ImportType.Warehouses => await CommitWarehousesAsync(job, request.RowsJson, ct),
                    ImportType.Products => await CommitProductsAsync(job, request.RowsJson, ct),
                    ImportType.Customers => await CommitCustomersAsync(job, request.RowsJson, ct),
                    ImportType.Suppliers => await CommitSuppliersAsync(job, request.RowsJson, ct),
                    ImportType.InventoryOpeningBalance => await CommitInventoryOpeningAsync(job, request.RowsJson, ct),
                    ImportType.FinancialOpeningBalance => await CommitFinancialOpeningAsync(job, request.RowsJson, ct),
                    _ => throw new InvalidOperationException($"Unsupported import type {request.ImportType}")
                };

                return Result<CommitImportResultDto>.Success(result);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to commit import job {JobId}", job.Id);
                job.MarkFailed(ex.Message);
                await db.SaveChangesAsync(ct);
                return Result<CommitImportResultDto>.Failure("Import.CommitFailed", $"Failed to commit import: {ex.Message}", ErrorType.Validation);
            }
        }, ct);
    }

    public async Task<Result<PagedResult<DataImportJobDto>>> GetHistoryAsync(DataImportJobFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<DataImportJobDto>>(Permissions.DataImport.View) is { } authError)
            return authError;

        return await filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.DataImportJobs.AsNoTracking();

            if (request.ImportType.HasValue)
                query = query.Where(j => j.ImportType == request.ImportType.Value);

            if (request.Status.HasValue)
                query = query.Where(j => j.Status == request.Status.Value);

            query = query.OrderByDescending(j => j.CreatedAtUtc);

            var total = await query.CountAsync(ct);
            var items = await query
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(j => new DataImportJobDto(
                    j.Id,
                    j.ImportType,
                    j.FileName,
                    j.TotalRows,
                    j.ValidRows,
                    j.ErrorRows,
                    j.Status,
                    j.ErrorSummary,
                    j.CreatedAtUtc,
                    j.CreatedBy ?? "System"))
                .ToListAsync(ct);

            return Result<PagedResult<DataImportJobDto>>.Success(
                new PagedResult<DataImportJobDto>(items, total, request.PageNumber, request.PageSize));
        }, ct);
    }

    // ==========================================
    // 1. Categories Preview & Commit
    // ==========================================
    private async Task<Result<object>> PreviewCategoriesAsync(RawExcelData raw, CancellationToken ct)
    {
        var existingNamesArList = await db.ProductCategories.AsNoTracking().Select(c => c.NameAr).ToListAsync(ct);
        var existingNamesEnList = await db.ProductCategories.AsNoTracking().Select(c => c.NameEn).ToListAsync(ct);

        var existingNamesAr = new HashSet<string>(existingNamesArList, StringComparer.OrdinalIgnoreCase);
        var existingNamesEn = new HashSet<string>(existingNamesEnList, StringComparer.OrdinalIgnoreCase);

        var seenNamesAr = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesEn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var list = new List<ImportRowPreviewDto<CategoryImportRowDto>>();

        foreach (var r in raw.Rows)
        {
            var errors = new List<ImportRowValidationErrorDto>();
            var nameAr = GetCell(r, "namear");
            var nameEn = GetCell(r, "nameen");
            var activeText = GetCell(r, "isactive");

            var isActive = ParseBool(activeText, defaultValue: true);

            if (string.IsNullOrWhiteSpace(nameAr))
                errors.Add(new("NameAr", "Arabic Name is required."));
            else if (existingNamesAr.Contains(nameAr))
                errors.Add(new("NameAr", $"Arabic Name '{nameAr}' already exists in database."));
            else if (!seenNamesAr.Add(nameAr))
                errors.Add(new("NameAr", $"Duplicate Arabic Name '{nameAr}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameEn))
                errors.Add(new("NameEn", "English Name is required."));
            else if (existingNamesEn.Contains(nameEn))
                errors.Add(new("NameEn", $"English Name '{nameEn}' already exists in database."));
            else if (!seenNamesEn.Add(nameEn))
                errors.Add(new("NameEn", $"Duplicate English Name '{nameEn}' within import sheet."));

            var dto = new CategoryImportRowDto(nameAr, nameEn, isActive);
            list.Add(new(r.RowNumber, errors.Count == 0, errors, dto));
        }

        var validCount = list.Count(x => x.IsValid);
        var errorCount = list.Count(x => !x.IsValid);

        return Result<object>.Success(new ExcelImportPreviewResponse<CategoryImportRowDto>(
            ImportType.Categories, list.Count, validCount, errorCount, errorCount == 0 && validCount > 0, list));
    }

    private async Task<CommitImportResultDto> CommitCategoriesAsync(DataImportJob job, string rowsJson, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<List<CategoryImportRowDto>>(rowsJson, JsonOptions) ?? [];
        if (rows.Count == 0)
            throw new InvalidOperationException("No category rows provided for commit.");

        var entities = rows.Select(r => new ProductCategory
        {
            NameAr = r.NameAr.Trim(),
            NameEn = r.NameEn.Trim(),
            IsActive = r.IsActive
        }).ToList();

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.ProductCategories.AddRange(entities);
            job.MarkCompleted(entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} categories.");
            await db.SaveChangesAsync(innerCt);
        }, ct);

        return new CommitImportResultDto(job.Id, ImportType.Categories, entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} categories.");
    }

    // ==========================================
    // 2. Units Preview & Commit
    // ==========================================
    private async Task<Result<object>> PreviewUnitsAsync(RawExcelData raw, CancellationToken ct)
    {
        var existingNamesArList = await db.Units.AsNoTracking().Select(u => u.NameAr).ToListAsync(ct);
        var existingNamesEnList = await db.Units.AsNoTracking().Select(u => u.NameEn).ToListAsync(ct);

        var existingNamesAr = new HashSet<string>(existingNamesArList, StringComparer.OrdinalIgnoreCase);
        var existingNamesEn = new HashSet<string>(existingNamesEnList, StringComparer.OrdinalIgnoreCase);

        var seenNamesAr = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesEn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var list = new List<ImportRowPreviewDto<UnitImportRowDto>>();

        foreach (var r in raw.Rows)
        {
            var errors = new List<ImportRowValidationErrorDto>();
            var nameAr = GetCell(r, "namear");
            var nameEn = GetCell(r, "nameen");
            var activeText = GetCell(r, "isactive");

            var isActive = ParseBool(activeText, defaultValue: true);

            if (string.IsNullOrWhiteSpace(nameAr))
                errors.Add(new("NameAr", "Arabic Name is required."));
            else if (existingNamesAr.Contains(nameAr))
                errors.Add(new("NameAr", $"Arabic Name '{nameAr}' already exists in database."));
            else if (!seenNamesAr.Add(nameAr))
                errors.Add(new("NameAr", $"Duplicate Arabic Name '{nameAr}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameEn))
                errors.Add(new("NameEn", "English Name is required."));
            else if (existingNamesEn.Contains(nameEn))
                errors.Add(new("NameEn", $"English Name '{nameEn}' already exists in database."));
            else if (!seenNamesEn.Add(nameEn))
                errors.Add(new("NameEn", $"Duplicate English Name '{nameEn}' within import sheet."));

            var dto = new UnitImportRowDto(nameAr, nameEn, isActive);
            list.Add(new(r.RowNumber, errors.Count == 0, errors, dto));
        }

        var validCount = list.Count(x => x.IsValid);
        var errorCount = list.Count(x => !x.IsValid);

        return Result<object>.Success(new ExcelImportPreviewResponse<UnitImportRowDto>(
            ImportType.Units, list.Count, validCount, errorCount, errorCount == 0 && validCount > 0, list));
    }

    private async Task<CommitImportResultDto> CommitUnitsAsync(DataImportJob job, string rowsJson, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<List<UnitImportRowDto>>(rowsJson, JsonOptions) ?? [];
        if (rows.Count == 0)
            throw new InvalidOperationException("No unit rows provided for commit.");

        var entities = rows.Select(r => new Unit
        {
            NameAr = r.NameAr.Trim(),
            NameEn = r.NameEn.Trim(),
            IsActive = r.IsActive
        }).ToList();

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.Units.AddRange(entities);
            job.MarkCompleted(entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} units.");
            await db.SaveChangesAsync(innerCt);
        }, ct);

        return new CommitImportResultDto(job.Id, ImportType.Units, entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} units.");
    }

    // ==========================================
    // 3. Warehouses Preview & Commit
    // ==========================================
    private async Task<Result<object>> PreviewWarehousesAsync(RawExcelData raw, CancellationToken ct)
    {
        var existingCodesList = await db.Warehouses.AsNoTracking().Select(w => w.Code).ToListAsync(ct);
        var existingNamesArList = await db.Warehouses.AsNoTracking().Select(w => w.NameAr).ToListAsync(ct);
        var existingNamesEnList = await db.Warehouses.AsNoTracking().Select(w => w.NameEn).ToListAsync(ct);

        var existingCodes = new HashSet<string>(existingCodesList, StringComparer.OrdinalIgnoreCase);
        var existingNamesAr = new HashSet<string>(existingNamesArList, StringComparer.OrdinalIgnoreCase);
        var existingNamesEn = new HashSet<string>(existingNamesEnList, StringComparer.OrdinalIgnoreCase);

        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesAr = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesEn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var list = new List<ImportRowPreviewDto<WarehouseImportRowDto>>();

        foreach (var r in raw.Rows)
        {
            var errors = new List<ImportRowValidationErrorDto>();
            var code = GetCell(r, "code");
            var nameAr = GetCell(r, "namear");
            var nameEn = GetCell(r, "nameen");
            var typeStr = GetCell(r, "type");
            var desc = GetCell(r, "description");
            var activeText = GetCell(r, "isactive");

            var isActive = ParseBool(activeText, defaultValue: true);

            if (string.IsNullOrWhiteSpace(code))
                errors.Add(new("Code", "Warehouse Code is required."));
            else if (existingCodes.Contains(code))
                errors.Add(new("Code", $"Warehouse Code '{code}' already exists in database."));
            else if (!seenCodes.Add(code))
                errors.Add(new("Code", $"Duplicate Warehouse Code '{code}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameAr))
                errors.Add(new("NameAr", "Arabic Name is required."));
            else if (existingNamesAr.Contains(nameAr))
                errors.Add(new("NameAr", $"Arabic Name '{nameAr}' already exists in database."));
            else if (!seenNamesAr.Add(nameAr))
                errors.Add(new("NameAr", $"Duplicate Arabic Name '{nameAr}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameEn))
                errors.Add(new("NameEn", "English Name is required."));
            else if (existingNamesEn.Contains(nameEn))
                errors.Add(new("NameEn", $"English Name '{nameEn}' already exists in database."));
            else if (!seenNamesEn.Add(nameEn))
                errors.Add(new("NameEn", $"Duplicate English Name '{nameEn}' within import sheet."));

            if (string.IsNullOrWhiteSpace(typeStr))
                errors.Add(new("Type", "Warehouse Type is required ('Main' or 'SubWarehouse')."));
            else if (!typeStr.Equals("Main", StringComparison.OrdinalIgnoreCase) && !typeStr.Equals("SubWarehouse", StringComparison.OrdinalIgnoreCase))
                errors.Add(new("Type", $"Invalid Warehouse Type '{typeStr}'. Must be 'Main' or 'SubWarehouse'."));

            var dto = new WarehouseImportRowDto(code, nameAr, nameEn, typeStr, string.IsNullOrWhiteSpace(desc) ? null : desc, isActive);
            list.Add(new(r.RowNumber, errors.Count == 0, errors, dto));
        }

        var validCount = list.Count(x => x.IsValid);
        var errorCount = list.Count(x => !x.IsValid);

        return Result<object>.Success(new ExcelImportPreviewResponse<WarehouseImportRowDto>(
            ImportType.Warehouses, list.Count, validCount, errorCount, errorCount == 0 && validCount > 0, list));
    }

    private async Task<CommitImportResultDto> CommitWarehousesAsync(DataImportJob job, string rowsJson, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<List<WarehouseImportRowDto>>(rowsJson, JsonOptions) ?? [];
        if (rows.Count == 0)
            throw new InvalidOperationException("No warehouse rows provided for commit.");

        var entities = rows.Select(r => new Warehouse
        {
            Code = r.Code.Trim(),
            NameAr = r.NameAr.Trim(),
            NameEn = r.NameEn.Trim(),
            Type = r.Type.Equals("Main", StringComparison.OrdinalIgnoreCase) ? WarehouseType.Main : WarehouseType.SubWarehouse,
            IsActive = r.IsActive
        }).ToList();

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.Warehouses.AddRange(entities);
            job.MarkCompleted(entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} warehouses.");
            await db.SaveChangesAsync(innerCt);
        }, ct);

        return new CommitImportResultDto(job.Id, ImportType.Warehouses, entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} warehouses.");
    }

    // ==========================================
    // 4. Products Preview & Commit
    // ==========================================
    private async Task<Result<object>> PreviewProductsAsync(RawExcelData raw, CancellationToken ct)
    {
        var allCats = await db.ProductCategories.AsNoTracking().Where(c => c.IsActive).ToListAsync(ct);
        var allUnits = await db.Units.AsNoTracking().Where(u => u.IsActive).ToListAsync(ct);

        var existingCodesList = await db.Products.AsNoTracking().Select(p => p.Code).ToListAsync(ct);
        var existingNamesArList = await db.Products.AsNoTracking().Select(p => p.NameAr).ToListAsync(ct);
        var existingNamesEnList = await db.Products.AsNoTracking().Select(p => p.NameEn).ToListAsync(ct);

        var existingCodes = new HashSet<string>(existingCodesList, StringComparer.OrdinalIgnoreCase);
        var existingNamesAr = new HashSet<string>(existingNamesArList, StringComparer.OrdinalIgnoreCase);
        var existingNamesEn = new HashSet<string>(existingNamesEnList, StringComparer.OrdinalIgnoreCase);

        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesAr = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesEn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var list = new List<ImportRowPreviewDto<ProductImportRowDto>>();

        foreach (var r in raw.Rows)
        {
            var errors = new List<ImportRowValidationErrorDto>();
            var code = GetCell(r, "code");
            var nameAr = GetCell(r, "namear");
            var nameEn = GetCell(r, "nameen");
            var catName = GetCell(r, "categoryname");
            var unitName = GetCell(r, "baseunitname");
            var priceText = GetCell(r, "defaultsellingprice");
            var desc = GetCell(r, "description");
            var activeText = GetCell(r, "isactive");

            var isActive = ParseBool(activeText, defaultValue: true);
            var sellingPrice = ParseDecimal(priceText, defaultValue: 0m);

            if (string.IsNullOrWhiteSpace(code))
                errors.Add(new("Code", "Product Code is required."));
            else if (existingCodes.Contains(code))
                errors.Add(new("Code", $"Product Code '{code}' already exists in database."));
            else if (!seenCodes.Add(code))
                errors.Add(new("Code", $"Duplicate Product Code '{code}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameAr))
                errors.Add(new("NameAr", "Arabic Name is required."));
            else if (existingNamesAr.Contains(nameAr))
                errors.Add(new("NameAr", $"Arabic Name '{nameAr}' already exists in database."));
            else if (!seenNamesAr.Add(nameAr))
                errors.Add(new("NameAr", $"Duplicate Arabic Name '{nameAr}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameEn))
                errors.Add(new("NameEn", "English Name is required."));
            else if (existingNamesEn.Contains(nameEn))
                errors.Add(new("NameEn", $"English Name '{nameEn}' already exists in database."));
            else if (!seenNamesEn.Add(nameEn))
                errors.Add(new("NameEn", $"Duplicate English Name '{nameEn}' within import sheet."));

            if (string.IsNullOrWhiteSpace(catName))
                errors.Add(new("CategoryName", "Category Name is required."));
            else if (!allCats.Any(c => c.NameEn.Equals(catName, StringComparison.OrdinalIgnoreCase) || c.NameAr.Equals(catName, StringComparison.OrdinalIgnoreCase)))
                errors.Add(new("CategoryName", $"Category '{catName}' does not exist or is inactive."));

            if (string.IsNullOrWhiteSpace(unitName))
                errors.Add(new("BaseUnitName", "Base Unit Name is required."));
            else if (!allUnits.Any(u => u.NameEn.Equals(unitName, StringComparison.OrdinalIgnoreCase) || u.NameAr.Equals(unitName, StringComparison.OrdinalIgnoreCase)))
                errors.Add(new("BaseUnitName", $"Unit '{unitName}' does not exist or is inactive."));

            if (sellingPrice < 0)
                errors.Add(new("DefaultSellingPrice", "Selling Price cannot be negative."));

            var dto = new ProductImportRowDto(code, nameAr, nameEn, catName, unitName, sellingPrice, string.IsNullOrWhiteSpace(desc) ? null : desc, isActive);
            list.Add(new(r.RowNumber, errors.Count == 0, errors, dto));
        }

        var validCount = list.Count(x => x.IsValid);
        var errorCount = list.Count(x => !x.IsValid);

        return Result<object>.Success(new ExcelImportPreviewResponse<ProductImportRowDto>(
            ImportType.Products, list.Count, validCount, errorCount, errorCount == 0 && validCount > 0, list));
    }

    private async Task<CommitImportResultDto> CommitProductsAsync(DataImportJob job, string rowsJson, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<List<ProductImportRowDto>>(rowsJson, JsonOptions) ?? [];
        if (rows.Count == 0)
            throw new InvalidOperationException("No product rows provided for commit.");

        var allCats = await db.ProductCategories.Where(c => c.IsActive).ToListAsync(ct);
        var allUnits = await db.Units.Where(u => u.IsActive).ToListAsync(ct);

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            var productsToAdd = new List<Product>(rows.Count);

            foreach (var r in rows)
            {
                var cat = allCats.First(c => c.NameEn.Equals(r.CategoryName, StringComparison.OrdinalIgnoreCase) || c.NameAr.Equals(r.CategoryName, StringComparison.OrdinalIgnoreCase));
                var unit = allUnits.First(u => u.NameEn.Equals(r.BaseUnitName, StringComparison.OrdinalIgnoreCase) || u.NameAr.Equals(r.BaseUnitName, StringComparison.OrdinalIgnoreCase));

                var product = new Product
                {
                    Code = r.Code.Trim(),
                    NameAr = r.NameAr.Trim(),
                    NameEn = r.NameEn.Trim(),
                    CategoryId = cat.Id,
                    BaseUnitId = unit.Id,
                    DefaultSellingPrice = r.DefaultSellingPrice,
                    Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim(),
                    IsActive = r.IsActive
                };

                // Add base unit to ProductUnits
                product.ProductUnits.Add(new ProductUnit
                {
                    UnitId = unit.Id,
                    ConversionFactor = 1m,
                    IsPurchaseUnit = true,
                    IsSalesUnit = true
                });

                productsToAdd.Add(product);
            }

            db.Products.AddRange(productsToAdd);
            job.MarkCompleted(productsToAdd.Count, productsToAdd.Count, 0, $"Successfully imported {productsToAdd.Count} products.");
            await db.SaveChangesAsync(innerCt);
        }, ct);

        return new CommitImportResultDto(job.Id, ImportType.Products, rows.Count, rows.Count, 0, $"Successfully imported {rows.Count} products.");
    }

    // ==========================================
    // 5. Customers Preview & Commit
    // ==========================================
    private async Task<Result<object>> PreviewCustomersAsync(RawExcelData raw, CancellationToken ct)
    {
        var existingCodesList = await db.Customers.AsNoTracking().Select(c => c.Code).ToListAsync(ct);
        var existingNamesArList = await db.Customers.AsNoTracking().Select(c => c.NameAr).ToListAsync(ct);
        var existingNamesEnList = await db.Customers.AsNoTracking().Select(c => c.NameEn).ToListAsync(ct);

        var existingCodes = new HashSet<string>(existingCodesList, StringComparer.OrdinalIgnoreCase);
        var existingNamesAr = new HashSet<string>(existingNamesArList, StringComparer.OrdinalIgnoreCase);
        var existingNamesEn = new HashSet<string>(existingNamesEnList, StringComparer.OrdinalIgnoreCase);

        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesAr = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesEn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var list = new List<ImportRowPreviewDto<CustomerImportRowDto>>();

        foreach (var r in raw.Rows)
        {
            var errors = new List<ImportRowValidationErrorDto>();
            var code = GetCell(r, "code");
            var nameAr = GetCell(r, "namear");
            var nameEn = GetCell(r, "nameen");
            var phone = GetCell(r, "phone");
            var email = GetCell(r, "email");
            var areaName = GetCell(r, "areaname");
            var address = GetCell(r, "detailedaddress");
            var creditLimitText = GetCell(r, "creditlimit");
            var activeText = GetCell(r, "isactive");

            var isActive = ParseBool(activeText, defaultValue: true);
            var creditLimit = ParseDecimal(creditLimitText, defaultValue: 0m);

            if (string.IsNullOrWhiteSpace(code))
                errors.Add(new("Code", "Customer Code is required."));
            else if (existingCodes.Contains(code))
                errors.Add(new("Code", $"Customer Code '{code}' already exists in database."));
            else if (!seenCodes.Add(code))
                errors.Add(new("Code", $"Duplicate Customer Code '{code}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameAr))
                errors.Add(new("NameAr", "Arabic Name is required."));
            else if (existingNamesAr.Contains(nameAr))
                errors.Add(new("NameAr", $"Arabic Name '{nameAr}' already exists in database."));
            else if (!seenNamesAr.Add(nameAr))
                errors.Add(new("NameAr", $"Duplicate Arabic Name '{nameAr}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameEn))
                errors.Add(new("NameEn", "English Name is required."));
            else if (existingNamesEn.Contains(nameEn))
                errors.Add(new("NameEn", $"English Name '{nameEn}' already exists in database."));
            else if (!seenNamesEn.Add(nameEn))
                errors.Add(new("NameEn", $"Duplicate English Name '{nameEn}' within import sheet."));

            if (creditLimit < 0)
                errors.Add(new("CreditLimit", "Credit Limit cannot be negative."));

            var dto = new CustomerImportRowDto(code, nameAr, nameEn, string.IsNullOrWhiteSpace(phone) ? null : phone, string.IsNullOrWhiteSpace(email) ? null : email, string.IsNullOrWhiteSpace(areaName) ? null : areaName, string.IsNullOrWhiteSpace(address) ? null : address, creditLimit, isActive);
            list.Add(new(r.RowNumber, errors.Count == 0, errors, dto));
        }

        var validCount = list.Count(x => x.IsValid);
        var errorCount = list.Count(x => !x.IsValid);

        return Result<object>.Success(new ExcelImportPreviewResponse<CustomerImportRowDto>(
            ImportType.Customers, list.Count, validCount, errorCount, errorCount == 0 && validCount > 0, list));
    }

    private async Task<CommitImportResultDto> CommitCustomersAsync(DataImportJob job, string rowsJson, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<List<CustomerImportRowDto>>(rowsJson, JsonOptions) ?? [];
        if (rows.Count == 0)
            throw new InvalidOperationException("No customer rows provided for commit.");

        var allAreas = await db.Areas.Where(a => a.IsActive).ToListAsync(ct);
        var defaultArea = allAreas.FirstOrDefault();
        if (defaultArea is null)
        {
            // If no area exists, create a default area
            var country = await db.Countries.FirstOrDefaultAsync(c => c.IsActive, ct) ?? new Country { NameAr = "المملكة العربية السعودية", NameEn = "Saudi Arabia", IsActive = true };
            if (country.Id == 0) { db.Countries.Add(country); await db.SaveChangesAsync(ct); }
            var city = await db.Cities.FirstOrDefaultAsync(c => c.CountryId == country.Id && c.IsActive, ct) ?? new City { NameAr = "الرياض", NameEn = "Riyadh", CountryId = country.Id, IsActive = true };
            if (city.Id == 0) { db.Cities.Add(city); await db.SaveChangesAsync(ct); }
            defaultArea = new Area { NameAr = "المنطقة الوسطى", NameEn = "Central Area", CityId = city.Id, IsActive = true };
            db.Areas.Add(defaultArea);
            await db.SaveChangesAsync(ct);
            allAreas.Add(defaultArea);
        }

        var defaultRep = await db.SalesRepresentatives.FirstOrDefaultAsync(r => r.IsActive, ct);

        var entities = rows.Select(r =>
        {
            var area = (!string.IsNullOrWhiteSpace(r.AreaName) ? allAreas.FirstOrDefault(a => a.NameEn.Equals(r.AreaName, StringComparison.OrdinalIgnoreCase) || a.NameAr.Equals(r.AreaName, StringComparison.OrdinalIgnoreCase)) : null) ?? defaultArea;
            return new Customer
            {
                Code = r.Code.Trim(),
                NameAr = r.NameAr.Trim(),
                NameEn = r.NameEn.Trim(),
                Phone = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone.Trim(),
                Email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim(),
                AreaId = area.Id,
                DetailedAddress = string.IsNullOrWhiteSpace(r.DetailedAddress) ? null : r.DetailedAddress.Trim(),
                CreditLimit = r.CreditLimit,
                HasUnlimitedCredit = r.CreditLimit == 0m,
                SalesRepresentativeId = defaultRep?.Id,
                IsActive = r.IsActive
            };
        }).ToList();

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.Customers.AddRange(entities);
            if (defaultRep != null)
            {
                var assignments = entities.Select(c => new CustomerSalesRepresentativeAssignment
                {
                    Customer = c,
                    SalesRepresentativeId = defaultRep.Id,
                    AssignedAtUtc = dateTime.UtcNow,
                    AssignedBy = currentUser.Username ?? "Import",
                    IsCurrent = true,
                    Notes = "Initial assignment from Excel import"
                });
                db.CustomerSalesRepresentativeAssignments.AddRange(assignments);
            }
            job.MarkCompleted(entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} customers.");
            await db.SaveChangesAsync(innerCt);
        }, ct);

        return new CommitImportResultDto(job.Id, ImportType.Customers, entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} customers.");
    }

    // ==========================================
    // 6. Suppliers Preview & Commit
    // ==========================================
    private async Task<Result<object>> PreviewSuppliersAsync(RawExcelData raw, CancellationToken ct)
    {
        var existingCodesList = await db.Suppliers.AsNoTracking().Select(s => s.Code).ToListAsync(ct);
        var existingNamesArList = await db.Suppliers.AsNoTracking().Select(s => s.NameAr).ToListAsync(ct);
        var existingNamesEnList = await db.Suppliers.AsNoTracking().Select(s => s.NameEn).ToListAsync(ct);

        var existingCodes = new HashSet<string>(existingCodesList, StringComparer.OrdinalIgnoreCase);
        var existingNamesAr = new HashSet<string>(existingNamesArList, StringComparer.OrdinalIgnoreCase);
        var existingNamesEn = new HashSet<string>(existingNamesEnList, StringComparer.OrdinalIgnoreCase);

        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesAr = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNamesEn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var list = new List<ImportRowPreviewDto<SupplierImportRowDto>>();

        foreach (var r in raw.Rows)
        {
            var errors = new List<ImportRowValidationErrorDto>();
            var code = GetCell(r, "code");
            var nameAr = GetCell(r, "namear");
            var nameEn = GetCell(r, "nameen");
            var phone = GetCell(r, "phone");
            var email = GetCell(r, "email");
            var areaName = GetCell(r, "areaname");
            var address = GetCell(r, "detailedaddress");
            var activeText = GetCell(r, "isactive");

            var isActive = ParseBool(activeText, defaultValue: true);

            if (string.IsNullOrWhiteSpace(code))
                errors.Add(new("Code", "Supplier Code is required."));
            else if (existingCodes.Contains(code))
                errors.Add(new("Code", $"Supplier Code '{code}' already exists in database."));
            else if (!seenCodes.Add(code))
                errors.Add(new("Code", $"Duplicate Supplier Code '{code}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameAr))
                errors.Add(new("NameAr", "Arabic Name is required."));
            else if (existingNamesAr.Contains(nameAr))
                errors.Add(new("NameAr", $"Arabic Name '{nameAr}' already exists in database."));
            else if (!seenNamesAr.Add(nameAr))
                errors.Add(new("NameAr", $"Duplicate Arabic Name '{nameAr}' within import sheet."));

            if (string.IsNullOrWhiteSpace(nameEn))
                errors.Add(new("NameEn", "English Name is required."));
            else if (existingNamesEn.Contains(nameEn))
                errors.Add(new("NameEn", $"English Name '{nameEn}' already exists in database."));
            else if (!seenNamesEn.Add(nameEn))
                errors.Add(new("NameEn", $"Duplicate English Name '{nameEn}' within import sheet."));

            var dto = new SupplierImportRowDto(code, nameAr, nameEn, string.IsNullOrWhiteSpace(phone) ? null : phone, string.IsNullOrWhiteSpace(email) ? null : email, string.IsNullOrWhiteSpace(areaName) ? null : areaName, string.IsNullOrWhiteSpace(address) ? null : address, isActive);
            list.Add(new(r.RowNumber, errors.Count == 0, errors, dto));
        }

        var validCount = list.Count(x => x.IsValid);
        var errorCount = list.Count(x => !x.IsValid);

        return Result<object>.Success(new ExcelImportPreviewResponse<SupplierImportRowDto>(
            ImportType.Suppliers, list.Count, validCount, errorCount, errorCount == 0 && validCount > 0, list));
    }

    private async Task<CommitImportResultDto> CommitSuppliersAsync(DataImportJob job, string rowsJson, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<List<SupplierImportRowDto>>(rowsJson, JsonOptions) ?? [];
        if (rows.Count == 0)
            throw new InvalidOperationException("No supplier rows provided for commit.");

        var allAreas = await db.Areas.Where(a => a.IsActive).ToListAsync(ct);
        var defaultArea = allAreas.FirstOrDefault();
        if (defaultArea is null)
        {
            var country = await db.Countries.FirstOrDefaultAsync(c => c.IsActive, ct) ?? new Country { NameAr = "المملكة العربية السعودية", NameEn = "Saudi Arabia", IsActive = true };
            if (country.Id == 0) { db.Countries.Add(country); await db.SaveChangesAsync(ct); }
            var city = await db.Cities.FirstOrDefaultAsync(c => c.CountryId == country.Id && c.IsActive, ct) ?? new City { NameAr = "الرياض", NameEn = "Riyadh", CountryId = country.Id, IsActive = true };
            if (city.Id == 0) { db.Cities.Add(city); await db.SaveChangesAsync(ct); }
            defaultArea = new Area { NameAr = "المنطقة الوسطى", NameEn = "Central Area", CityId = city.Id, IsActive = true };
            db.Areas.Add(defaultArea);
            await db.SaveChangesAsync(ct);
            allAreas.Add(defaultArea);
        }

        var entities = rows.Select(r =>
        {
            var area = (!string.IsNullOrWhiteSpace(r.AreaName) ? allAreas.FirstOrDefault(a => a.NameEn.Equals(r.AreaName, StringComparison.OrdinalIgnoreCase) || a.NameAr.Equals(r.AreaName, StringComparison.OrdinalIgnoreCase)) : null) ?? defaultArea;
            return new Supplier
            {
                Code = r.Code.Trim(),
                NameAr = r.NameAr.Trim(),
                NameEn = r.NameEn.Trim(),
                Phone = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone.Trim(),
                Email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim(),
                AreaId = area.Id,
                DetailedAddress = string.IsNullOrWhiteSpace(r.DetailedAddress) ? null : r.DetailedAddress.Trim(),
                IsActive = r.IsActive
            };
        }).ToList();

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.Suppliers.AddRange(entities);
            job.MarkCompleted(entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} suppliers.");
            await db.SaveChangesAsync(innerCt);
        }, ct);

        return new CommitImportResultDto(job.Id, ImportType.Suppliers, entities.Count, entities.Count, 0, $"Successfully imported {entities.Count} suppliers.");
    }

    // ==========================================
    // 7. Inventory Opening Balance Preview & Commit
    // ==========================================
    private async Task<Result<object>> PreviewInventoryOpeningAsync(RawExcelData raw, CancellationToken ct)
    {
        var warehouses = await db.Warehouses.AsNoTracking().Where(w => w.IsActive).ToDictionaryAsync(w => w.Code, w => w, StringComparer.OrdinalIgnoreCase, ct);
        var products = await db.Products.AsNoTracking().Include(p => p.ProductUnits).Where(p => p.IsActive).ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase, ct);
        var units = await db.Units.AsNoTracking().Where(u => u.IsActive).ToListAsync(ct);

        var runtimeSettings = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var businessToday = BusinessTimeZoneResolver.ToBusinessDate(dateTime.UtcNow, runtimeSettings.BusinessTimeZoneId);

        var list = new List<ImportRowPreviewDto<InventoryOpeningBalanceRowDto>>();

        foreach (var r in raw.Rows)
        {
            var errors = new List<ImportRowValidationErrorDto>();
            var whCode = GetCell(r, "warehousecode");
            var prodCode = GetCell(r, "productcode");
            var unitName = GetCell(r, "unitname");
            var qtyText = GetCell(r, "quantity");
            var costText = GetCell(r, "unitcost");
            var statusText = GetCell(r, "stockstatus");
            var batchNum = GetCell(r, "batchnumber");
            var expText = GetCell(r, "expirydate");
            var notes = GetCell(r, "notes");

            var qty = ParseDecimal(qtyText, defaultValue: 0m);
            var cost = ParseDecimal(costText, defaultValue: 0m);
            var expDate = ParseNullableDate(expText);

            if (string.IsNullOrWhiteSpace(whCode))
                errors.Add(new("WarehouseCode", "Warehouse Code is required."));
            else if (!warehouses.ContainsKey(whCode))
                errors.Add(new("WarehouseCode", $"Warehouse '{whCode}' does not exist or is inactive."));

            Product? product = null;
            if (string.IsNullOrWhiteSpace(prodCode))
                errors.Add(new("ProductCode", "Product Code is required."));
            else if (!products.TryGetValue(prodCode, out product))
                errors.Add(new("ProductCode", $"Product '{prodCode}' does not exist or is inactive."));

            var matchedUnit = units.FirstOrDefault(u => u.NameEn.Equals(unitName, StringComparison.OrdinalIgnoreCase) || u.NameAr.Equals(unitName, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrWhiteSpace(unitName))
                errors.Add(new("UnitName", "Unit Name is required."));
            else if (matchedUnit is null)
                errors.Add(new("UnitName", $"Unit '{unitName}' does not exist or is inactive."));
            else if (product != null && product.BaseUnitId != matchedUnit.Id && !product.ProductUnits.Any(pu => pu.UnitId == matchedUnit.Id))
                errors.Add(new("UnitName", $"Unit '{unitName}' is not assigned to product '{prodCode}'."));

            if (qty <= 0)
                errors.Add(new("Quantity", "Quantity must be greater than zero."));
            else if (qty != decimal.Truncate(qty))
                errors.Add(new("Quantity", "Quantity must be a whole number (integer). Fractional quantities are not permitted."));

            if (cost < 0)
                errors.Add(new("UnitCost", "Unit Cost cannot be negative."));

            var stockStatus = StockStatus.Available;
            if (string.IsNullOrWhiteSpace(statusText))
                errors.Add(new("StockStatus", "Stock Status is required (Available, Damaged, Expired)."));
            else if (!Enum.TryParse(statusText, true, out stockStatus))
                errors.Add(new("StockStatus", $"Invalid Stock Status '{statusText}'. Allowed: Available, Damaged, Expired."));

            if (!string.IsNullOrWhiteSpace(batchNum) && expDate.HasValue && expDate.Value < businessToday)
            {
                if (stockStatus != StockStatus.Expired)
                    errors.Add(new("ExpiryDate", "Product with past expiry date must have Stock Status 'Expired'."));
            }

            var dto = new InventoryOpeningBalanceRowDto(
                whCode,
                prodCode,
                unitName,
                qty,
                cost,
                stockStatus.ToString(),
                string.IsNullOrWhiteSpace(batchNum) ? null : batchNum,
                expDate,
                string.IsNullOrWhiteSpace(notes) ? null : notes);

            list.Add(new(r.RowNumber, errors.Count == 0, errors, dto));
        }

        var validCount = list.Count(x => x.IsValid);
        var errorCount = list.Count(x => !x.IsValid);

        return Result<object>.Success(new ExcelImportPreviewResponse<InventoryOpeningBalanceRowDto>(
            ImportType.InventoryOpeningBalance, list.Count, validCount, errorCount, errorCount == 0 && validCount > 0, list));
    }

    private async Task<CommitImportResultDto> CommitInventoryOpeningAsync(DataImportJob job, string rowsJson, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<List<InventoryOpeningBalanceRowDto>>(rowsJson, JsonOptions) ?? [];
        if (rows.Count == 0)
            throw new InvalidOperationException("No inventory opening balance rows provided for commit.");

        var whCodes = rows.Select(r => r.WarehouseCode).Distinct().ToList();
        var prodCodes = rows.Select(r => r.ProductCode).Distinct().ToList();

        var warehouses = await db.Warehouses.Where(w => whCodes.Contains(w.Code)).ToDictionaryAsync(w => w.Code, w => w, StringComparer.OrdinalIgnoreCase, ct);
        var products = await db.Products.Include(p => p.ProductUnits).Where(p => prodCodes.Contains(p.Code)).ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase, ct);
        var units = await db.Units.Where(u => u.IsActive).ToListAsync(ct);

        var today = DateOnly.FromDateTime(dateTime.UtcNow.DateTime);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        var groupedByWarehouse = rows.GroupBy(r => r.WarehouseCode, StringComparer.OrdinalIgnoreCase).ToList();
        var totalLinesCreated = 0;

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            foreach (var whGroup in groupedByWarehouse)
            {
                var warehouse = warehouses[whGroup.Key];

                var doc = new InventoryDocument
                {
                    DocumentType = InventoryDocumentType.OpeningBalance,
                    DocumentNumber = $"IOB-{warehouse.Code}-{today:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}",
                    DocumentDate = today,
                    WarehouseId = warehouse.Id,
                    Status = DocumentStatus.Approved,
                    Reason = "Opening Balance Data Import",
                    Notes = $"Imported from file '{job.FileName}'",
                    ApprovedAtUtc = now,
                    ApprovedBy = actor
                };

                db.InventoryDocuments.Add(doc);
                await db.SaveChangesAsync(innerCt);

                foreach (var r in whGroup)
                {
                    var product = products[r.ProductCode];
                    var unit = units.First(u => u.NameEn.Equals(r.UnitName, StringComparison.OrdinalIgnoreCase) || u.NameAr.Equals(r.UnitName, StringComparison.OrdinalIgnoreCase));
                    var stockStatus = Enum.Parse<StockStatus>(r.StockStatus, true);

                    int? batchId = null;
                    if (!string.IsNullOrWhiteSpace(r.BatchNumber))
                    {
                        var batch = await db.ProductBatches.FirstOrDefaultAsync(b => b.ProductId == product.Id && b.BatchNumber == r.BatchNumber.Trim(), innerCt);
                        if (batch == null)
                        {
                            batch = new ProductBatch
                            {
                                ProductId = product.Id,
                                BatchNumber = r.BatchNumber.Trim(),
                                ExpirationDate = r.ExpiryDate,
                                IsActive = true
                            };
                            db.ProductBatches.Add(batch);
                            await db.SaveChangesAsync(innerCt);
                        }
                        batchId = batch.Id;
                    }

                    var baseQty = product.NormalizeToBaseUnit(r.Quantity, unit.Id);
                    var lineTotal = decimal.Round(baseQty * r.UnitCost, 4, MidpointRounding.AwayFromZero);

                    var line = new InventoryDocumentLine
                    {
                        InventoryDocumentId = doc.Id,
                        ProductId = product.Id,
                        ProductBatchId = batchId,
                        UnitId = unit.Id,
                        Quantity = r.Quantity,
                        BaseQuantity = baseQty,
                        UnitCost = r.UnitCost,
                        LineTotal = lineTotal,
                        StockStatus = stockStatus,
                        Notes = r.Notes
                    };

                    db.InventoryDocumentLines.Add(line);
                    await db.SaveChangesAsync(innerCt);

                    // Post Inbound Stock Movement to WarehouseProductCost, WarehouseProductBalance, and StockTransactions
                    var postResult = await stockMovementService.PostInboundAsync(new StockMovementPostingRequest(
                        warehouse.Id,
                        product.Id,
                        batchId,
                        unit.Id,
                        r.Quantity,
                        baseQty,
                        r.UnitCost,
                        stockStatus,
                        StockReferenceType.InventoryOpeningBalance,
                        doc.Id,
                        line.Id,
                        doc.DocumentNumber,
                        r.Notes ?? "Opening Balance"), innerCt);

                    if (postResult.IsFailure)
                        throw new InvalidOperationException($"Stock posting failed for product {product.Code}: {postResult.Error?.Message}");

                    totalLinesCreated++;
                }
            }

            job.MarkCompleted(rows.Count, rows.Count, 0, $"Successfully imported opening stock for {totalLinesCreated} item lines across {groupedByWarehouse.Count} warehouses.");
            await db.SaveChangesAsync(innerCt);
        }, ct);

        return new CommitImportResultDto(job.Id, ImportType.InventoryOpeningBalance, rows.Count, rows.Count, 0, $"Successfully imported opening stock for {totalLinesCreated} item lines.");
    }

    // ==========================================
    // 8. Financial Opening Balance Preview & Commit
    // ==========================================
    private async Task<Result<object>> PreviewFinancialOpeningAsync(RawExcelData raw, CancellationToken ct)
    {
        var customers = await db.Customers.AsNoTracking().Where(c => c.IsActive).ToDictionaryAsync(c => c.Code, c => c, StringComparer.OrdinalIgnoreCase, ct);
        var suppliers = await db.Suppliers.AsNoTracking().Where(s => s.IsActive).ToDictionaryAsync(s => s.Code, s => s, StringComparer.OrdinalIgnoreCase, ct);
        var banks = await db.BankAccounts.AsNoTracking().Where(b => b.IsActive).ToDictionaryAsync(b => b.Code, b => b, StringComparer.OrdinalIgnoreCase, ct);

        var runtimeSettings = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var businessToday = BusinessTimeZoneResolver.ToBusinessDate(dateTime.UtcNow, runtimeSettings.BusinessTimeZoneId);

        var list = new List<ImportRowPreviewDto<FinancialOpeningBalanceRowDto>>();

        foreach (var r in raw.Rows)
        {
            var errors = new List<ImportRowValidationErrorDto>();
            var typeStr = GetCell(r, "openingtype");
            var code = GetCell(r, "code");
            var dateText = GetCell(r, "documentdate");
            var amtText = GetCell(r, "amount");
            var notes = GetCell(r, "notes");

            var amount = ParseDecimal(amtText, defaultValue: 0m);
            var docDate = ParseNullableDate(dateText) ?? businessToday;

            if (string.IsNullOrWhiteSpace(typeStr))
            {
                errors.Add(new("OpeningType", "Opening Type is required (CustomerReceivable, SupplierPayable, CashTreasury, BankAccount)."));
            }
            else if (!Enum.TryParse<FinancialOpeningType>(typeStr, true, out var fType))
            {
                errors.Add(new("OpeningType", $"Invalid Opening Type '{typeStr}'. Allowed: CustomerReceivable, SupplierPayable, CashTreasury, BankAccount."));
            }
            else
            {
                switch (fType)
                {
                    case FinancialOpeningType.CustomerReceivable:
                        if (string.IsNullOrWhiteSpace(code))
                            errors.Add(new("Code", "Customer Code is required for CustomerReceivable opening balance."));
                        else if (!customers.ContainsKey(code))
                            errors.Add(new("Code", $"Customer '{code}' does not exist or is inactive."));
                        break;

                    case FinancialOpeningType.SupplierPayable:
                        if (string.IsNullOrWhiteSpace(code))
                            errors.Add(new("Code", "Supplier Code is required for SupplierPayable opening balance."));
                        else if (!suppliers.ContainsKey(code))
                            errors.Add(new("Code", $"Supplier '{code}' does not exist or is inactive."));
                        break;

                    case FinancialOpeningType.BankAccount:
                        if (string.IsNullOrWhiteSpace(code))
                            errors.Add(new("Code", "Bank Account Code is required for BankAccount opening balance."));
                        else if (!banks.ContainsKey(code))
                            errors.Add(new("Code", $"Bank Account '{code}' does not exist or is inactive."));
                        break;

                    case FinancialOpeningType.CashTreasury:
                        break;
                }
            }

            if (amount <= 0)
                errors.Add(new("Amount", "Opening balance amount must be greater than zero."));

            var dto = new FinancialOpeningBalanceRowDto(
                typeStr,
                string.IsNullOrWhiteSpace(code) ? null : code,
                docDate,
                amount,
                string.IsNullOrWhiteSpace(notes) ? null : notes);

            list.Add(new(r.RowNumber, errors.Count == 0, errors, dto));
        }

        var validCount = list.Count(x => x.IsValid);
        var errorCount = list.Count(x => !x.IsValid);

        return Result<object>.Success(new ExcelImportPreviewResponse<FinancialOpeningBalanceRowDto>(
            ImportType.FinancialOpeningBalance, list.Count, validCount, errorCount, errorCount == 0 && validCount > 0, list));
    }

    private async Task<CommitImportResultDto> CommitFinancialOpeningAsync(DataImportJob job, string rowsJson, CancellationToken ct)
    {
        var rows = JsonSerializer.Deserialize<List<FinancialOpeningBalanceRowDto>>(rowsJson, JsonOptions) ?? [];
        if (rows.Count == 0)
            throw new InvalidOperationException("No financial opening balance rows provided for commit.");

        var custCodes = rows.Where(r => r.OpeningType.Equals("CustomerReceivable", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(r.Code)).Select(r => r.Code!).Distinct().ToList();
        var suppCodes = rows.Where(r => r.OpeningType.Equals("SupplierPayable", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(r.Code)).Select(r => r.Code!).Distinct().ToList();
        var bankCodes = rows.Where(r => r.OpeningType.Equals("BankAccount", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(r.Code)).Select(r => r.Code!).Distinct().ToList();

        var customers = await db.Customers.Where(c => custCodes.Contains(c.Code)).ToDictionaryAsync(c => c.Code, c => c, StringComparer.OrdinalIgnoreCase, ct);
        var suppliers = await db.Suppliers.Where(s => suppCodes.Contains(s.Code)).ToDictionaryAsync(s => s.Code, s => s, StringComparer.OrdinalIgnoreCase, ct);
        var banks = await db.BankAccounts.Where(b => bankCodes.Contains(b.Code)).ToDictionaryAsync(b => b.Code, b => b, StringComparer.OrdinalIgnoreCase, ct);

        var count = 0;

        foreach (var r in rows)
        {
            var fType = Enum.Parse<FinancialOpeningType>(r.OpeningType, true);

            switch (fType)
            {
                case FinancialOpeningType.CustomerReceivable:
                {
                    var customer = customers[r.Code!];
                    var req = new CreateFinancialVoucherRequest(
                        FinancialVoucherType.CustomerOpeningBalance,
                        null,
                        r.DocumentDate,
                        r.Amount,
                        PaymentMethod.Cash,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        customer.Id,
                        null,
                        null,
                        null,
                        $"Customer Opening Balance: {customer.Code}",
                        r.Notes ?? "Opening Balance Import");

                    var created = await financialVoucherService.CreateAsync(req, ct);
                    if (created.IsFailure)
                        throw new InvalidOperationException($"Failed to create customer opening voucher: {created.Error?.Message}");

                    var approved = await financialVoucherService.ApproveAsync(created.Value!.Id, new ApproveDocumentRequest(created.Value.RowVersion), ct);
                    if (approved.IsFailure)
                        throw new InvalidOperationException($"Failed to approve customer opening voucher: {approved.Error?.Message}");
                    count++;
                    break;
                }

                case FinancialOpeningType.SupplierPayable:
                {
                    var supplier = suppliers[r.Code!];
                    var req = new CreateFinancialVoucherRequest(
                        FinancialVoucherType.SupplierOpeningBalance,
                        null,
                        r.DocumentDate,
                        r.Amount,
                        PaymentMethod.Cash,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        supplier.Id,
                        null,
                        $"Supplier Opening Balance: {supplier.Code}",
                        r.Notes ?? "Opening Balance Import");

                    var created = await financialVoucherService.CreateAsync(req, ct);
                    if (created.IsFailure)
                        throw new InvalidOperationException($"Failed to create supplier opening voucher: {created.Error?.Message}");

                    var approved = await financialVoucherService.ApproveAsync(created.Value!.Id, new ApproveDocumentRequest(created.Value.RowVersion), ct);
                    if (approved.IsFailure)
                        throw new InvalidOperationException($"Failed to approve supplier opening voucher: {approved.Error?.Message}");
                    count++;
                    break;
                }

                case FinancialOpeningType.CashTreasury:
                {
                    var req = new CreateFinancialVoucherRequest(
                        FinancialVoucherType.TreasuryOpeningBalance,
                        null,
                        r.DocumentDate,
                        r.Amount,
                        PaymentMethod.Cash,
                        PaymentAccountType.MainCashTreasury,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        "Main Cash Treasury Opening Float",
                        r.Notes ?? "Opening Balance Import");

                    var created = await financialVoucherService.CreateAsync(req, ct);
                    if (created.IsFailure)
                        throw new InvalidOperationException($"Failed to create cash treasury opening voucher: {created.Error?.Message}");

                    var approved = await financialVoucherService.ApproveAsync(created.Value!.Id, new ApproveDocumentRequest(created.Value.RowVersion), ct);
                    if (approved.IsFailure)
                        throw new InvalidOperationException($"Failed to approve cash treasury opening voucher: {approved.Error?.Message}");
                    count++;
                    break;
                }

                case FinancialOpeningType.BankAccount:
                {
                    var bank = banks[r.Code!];
                    var req = new CreateFinancialVoucherRequest(
                        FinancialVoucherType.TreasuryOpeningBalance,
                        null,
                        r.DocumentDate,
                        r.Amount,
                        PaymentMethod.BankTransfer,
                        PaymentAccountType.BankAccount,
                        bank.Id,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        $"Bank Opening Balance: {bank.BankNameEn}",
                        r.Notes ?? "Opening Balance Import");

                    var created = await financialVoucherService.CreateAsync(req, ct);
                    if (created.IsFailure)
                        throw new InvalidOperationException($"Failed to create bank opening voucher: {created.Error?.Message}");

                    var approved = await financialVoucherService.ApproveAsync(created.Value!.Id, new ApproveDocumentRequest(created.Value.RowVersion), ct);
                    if (approved.IsFailure)
                        throw new InvalidOperationException($"Failed to approve bank opening voucher: {approved.Error?.Message}");
                    count++;
                    break;
                }
            }
        }

        job.MarkCompleted(rows.Count, count, 0, $"Successfully posted {count} financial opening vouchers.");
        await db.SaveChangesAsync(ct);

        return new CommitImportResultDto(job.Id, ImportType.FinancialOpeningBalance, rows.Count, count, 0, $"Successfully posted {count} financial opening vouchers.");
    }

    // ==========================================
    // Helper Methods
    // ==========================================
    private static string GetCell(RawExcelRow row, string key)
    {
        return row.Cells.TryGetValue(key, out var val) ? val.Trim() : string.Empty;
    }

    private static bool ParseBool(string? text, bool defaultValue)
    {
        if (string.IsNullOrWhiteSpace(text))
            return defaultValue;

        var t = text.Trim().ToLowerInvariant();
        return t is "1" or "true" or "yes" or "نعم" or "صحيح";
    }

    private static decimal ParseDecimal(string? text, decimal defaultValue)
    {
        if (string.IsNullOrWhiteSpace(text))
            return defaultValue;

        return decimal.TryParse(text.Trim(), out var val) ? val : defaultValue;
    }

    private static int ParseInt(string? text, int defaultValue)
    {
        if (string.IsNullOrWhiteSpace(text))
            return defaultValue;

        return int.TryParse(text.Trim(), out var val) ? val : defaultValue;
    }

    private static DateOnly? ParseNullableDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        if (DateOnly.TryParse(text.Trim(), out var d))
            return d;

        if (DateTime.TryParse(text.Trim(), out var dt))
            return DateOnly.FromDateTime(dt);

        return null;
    }
}
