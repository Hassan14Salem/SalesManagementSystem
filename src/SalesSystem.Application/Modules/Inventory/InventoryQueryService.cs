using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;

namespace SalesSystem.Application.Modules.Inventory;

public interface IInventoryQueryService
{
    Task<Result<PagedResult<StockBalanceDto>>> GetStockBalancesAsync(StockBalanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportBalancesExcelAsync(StockBalanceFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportBalancesPdfAsync(StockBalanceFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<PagedResult<StockTransactionDto>>> GetStockLedgerAsync(StockTransactionFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportLedgerExcelAsync(StockTransactionFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportLedgerPdfAsync(StockTransactionFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<PagedResult<BatchExpiryReportItemDto>>> GetExpiryReportAsync(BatchExpiryReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExpiryExcelAsync(BatchExpiryReportFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExpiryPdfAsync(BatchExpiryReportFilterRequest request, bool isArabic, CancellationToken ct = default);
}

public sealed class InventoryQueryService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    ISystemSettingsAccessor settingsAccessor,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<StockBalanceFilterRequest> balanceValidator,
    IValidator<StockTransactionFilterRequest> ledgerValidator,
    IValidator<BatchExpiryReportFilterRequest> expiryValidator) : IInventoryQueryService
{
    private const int MaxExportRows = 5000;

    public Task<Result<PagedResult<StockBalanceDto>>> GetStockBalancesAsync(StockBalanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<StockBalanceDto>>(Permissions.Inventory.View) is { } authError)
            return Task.FromResult(authError);

        return balanceValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
                return currentUser.WarehouseForbidden<PagedResult<StockBalanceDto>>(request.WarehouseId.Value);

            var query = await BuildBalancesQueryAsync(request, ct);
            var paged = await query.ToPagedResultAsync(request, ct);
            return Result<PagedResult<StockBalanceDto>>.Success(paged);
        }, ct);
    }

    public async Task<Result<ExportFileResponse>> ExportBalancesExcelAsync(StockBalanceFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Inventory.Export) is { } authError)
            return authError;

        if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
            return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

        var query = await BuildBalancesQueryAsync(request, ct);
        var rows = await query.Take(MaxExportRows).ToListAsync(ct);

        var file = excelExport.Export(
            isArabic ? "أرصدة_المخزون" : "StockBalances",
            "StockBalances",
            rows,
            BuildBalancesColumns(isArabic));

        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportBalancesPdfAsync(StockBalanceFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Inventory.Print) is { } authError)
            return authError;

        if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
            return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

        var query = await BuildBalancesQueryAsync(request, ct);
        var rows = await query.Take(MaxExportRows).ToListAsync(ct);

        var file = pdfExport.ExportTable(
            isArabic ? "تقرير أرصدة المخزون والتكلفة" : "Stock Balances & Costing Report",
            "StockBalances",
            isArabic,
            rows,
            BuildBalancesColumns(isArabic, formatQuantities: true));

        return Result<ExportFileResponse>.Success(file);
    }

    private async Task<IQueryable<StockBalanceDto>> BuildBalancesQueryAsync(StockBalanceFilterRequest request, CancellationToken ct)
    {
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var query = db.StockBalances.AsNoTracking();

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowedIds = currentUser.AllowedWarehouseIds;
            query = query.Where(b => allowedIds.Contains(b.WarehouseId));
        }

        if (request.WarehouseId.HasValue)
            query = query.Where(b => b.WarehouseId == request.WarehouseId.Value);

        if (request.ProductId.HasValue)
            query = query.Where(b => b.ProductId == request.ProductId.Value);

        if (request.AvailableForSaleOnly)
            query = query.Where(b => b.StockStatus == StockStatus.Available);
        else if (request.StockStatus.HasValue)
            query = query.Where(b => b.StockStatus == request.StockStatus.Value);

        if (!request.IncludeZeroBalances)
            query = query.Where(b => b.QuantityOnHand != 0m);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(b =>
                b.Product.Code.Contains(term) ||
                b.Product.NameAr.Contains(term) ||
                b.Product.NameEn.Contains(term) ||
                b.Warehouse.NameAr.Contains(term) ||
                b.Warehouse.NameEn.Contains(term) ||
                (b.ProductBatch != null && b.ProductBatch.BatchNumber.Contains(term)));
        }

        query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("quantity", false) => query.OrderBy(b => b.QuantityOnHand).ThenBy(b => b.Id),
            ("quantity", true) => query.OrderByDescending(b => b.QuantityOnHand).ThenByDescending(b => b.Id),
            _ => query.OrderBy(b => b.Warehouse.NameEn).ThenBy(b => b.Product.Code).ThenBy(b => b.StockStatus).ThenBy(b => b.Id)
        };

        var lowStockEnabled = runtime.EnableMinimumStockAlerts;
        var lowThreshold = runtime.DefaultMinimumStockThreshold;

        return query.Select(b => new StockBalanceDto(
            b.Id,
            b.WarehouseId,
            b.Warehouse.NameAr,
            b.Warehouse.NameEn,
            b.Warehouse.Type,
            b.ProductId,
            b.Product.Code,
            b.Product.NameAr,
            b.Product.NameEn,
            b.Product.BaseUnit.NameAr,
            b.Product.BaseUnit.NameEn,
            b.ProductBatchId,
            b.ProductBatch != null ? b.ProductBatch.BatchNumber : null,
            b.ProductBatch != null ? b.ProductBatch.ExpirationDate : null,
            b.StockStatus,
            b.QuantityOnHand,
            db.ProductCosts
                .Where(c => c.ProductId == b.ProductId)
                .Select(c => (decimal?)c.AverageCost)
                .FirstOrDefault() ?? 0m,
            decimal.Round(
                b.QuantityOnHand * (db.ProductCosts
                    .Where(c => c.ProductId == b.ProductId)
                    .Select(c => (decimal?)c.AverageCost)
                    .FirstOrDefault() ?? 0m),
                4),
            lowStockEnabled && b.StockStatus == StockStatus.Available && b.QuantityOnHand <= lowThreshold));
    }

    private static IReadOnlyList<ExportColumn<StockBalanceDto>> BuildBalancesColumns(bool isArabic, bool formatQuantities = false) =>
    [
        new(isArabic ? "المستودع" : "Warehouse", r => isArabic ? r.WarehouseNameAr : r.WarehouseNameEn),
        new(isArabic ? "كود الصنف" : "Product Code", r => r.ProductCode),
        new(isArabic ? "اسم الصنف" : "Product Name", r => isArabic ? r.ProductNameAr : r.ProductNameEn),
        new(isArabic ? "الوحدة الأساسية" : "Base Unit", r => isArabic ? r.BaseUnitNameAr : r.BaseUnitNameEn),
        new(isArabic ? "رقم التشغيلة" : "Batch Number", r => r.BatchNumber ?? "-"),
        new(isArabic ? "تاريخ الصلاحية" : "Expiry Date", r => r.ExpirationDate.HasValue ? r.ExpirationDate.Value.ToString("yyyy-MM-dd") : "-"),
        new(isArabic ? "حالة المخزون" : "Status", r => r.StockStatus.ToString()),
        new(isArabic ? "الكمية" : "Quantity", r => formatQuantities ? QuantityFormatting.Format(r.QuantityOnHand) : r.QuantityOnHand),
        new(isArabic ? "متوسط التكلفة" : "Average Cost", r => r.AverageCost),
        new(isArabic ? "قيمة المخزون" : "Stock Value", r => r.TotalValue)
    ];

    public Task<Result<PagedResult<StockTransactionDto>>> GetStockLedgerAsync(StockTransactionFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<StockTransactionDto>>(Permissions.Inventory.View) is { } authError)
            return Task.FromResult(authError);

        return ledgerValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
                return currentUser.WarehouseForbidden<PagedResult<StockTransactionDto>>(request.WarehouseId.Value);

            var query = await BuildLedgerQueryAsync(request, ct);
            var paged = await ProjectLedger(query).ToPagedResultAsync(request, ct);
            return Result<PagedResult<StockTransactionDto>>.Success(paged);
        }, ct);
    }

    public async Task<Result<ExportFileResponse>> ExportLedgerExcelAsync(StockTransactionFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Inventory.Export) is { } authError)
            return authError;

        if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
            return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

        var rows = await ProjectLedger(await BuildLedgerQueryAsync(request, ct))
            .Take(MaxExportRows)
            .ToListAsync(ct);

        var file = excelExport.Export(
            isArabic ? "سجل_المخزون" : "StockLedger",
            "StockLedger",
            rows,
            BuildLedgerColumns(isArabic));

        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportLedgerPdfAsync(StockTransactionFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Inventory.Print) is { } authError)
            return authError;

        if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
            return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

        var rows = await ProjectLedger(await BuildLedgerQueryAsync(request, ct))
            .Take(MaxExportRows)
            .ToListAsync(ct);

        var file = pdfExport.ExportTable(
            isArabic ? "تقرير حركة المخزون" : "Stock Movements Ledger",
            "StockLedger",
            isArabic,
            rows,
            BuildLedgerColumns(isArabic, formatQuantities: true));

        return Result<ExportFileResponse>.Success(file);
    }

    public Task<Result<PagedResult<BatchExpiryReportItemDto>>> GetExpiryReportAsync(BatchExpiryReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<BatchExpiryReportItemDto>>(Permissions.Inventory.View) is { } authError)
            return Task.FromResult(authError);

        return expiryValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
                return currentUser.WarehouseForbidden<PagedResult<BatchExpiryReportItemDto>>(request.WarehouseId.Value);

            var today = DateOnly.FromDateTime(dateTime.UtcNow.UtcDateTime);
            var rawPaged = await (await BuildExpiryProjectionAsync(request, today, ct)).ToPagedResultAsync(request, ct);
            var mappedItems = rawPaged.Items.Select(x => ToExpiryDto(x, today)).ToList();

            return Result<PagedResult<BatchExpiryReportItemDto>>.Success(
                new PagedResult<BatchExpiryReportItemDto>(mappedItems, rawPaged.TotalCount, rawPaged.PageNumber, rawPaged.PageSize));
        }, ct);
    }

    public async Task<Result<ExportFileResponse>> ExportExpiryExcelAsync(BatchExpiryReportFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Inventory.Export) is { } authError)
            return authError;

        if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
            return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

        var today = DateOnly.FromDateTime(dateTime.UtcNow.UtcDateTime);
        var rows = (await (await BuildExpiryProjectionAsync(request, today, ct))
            .Take(MaxExportRows)
            .ToListAsync(ct))
            .Select(x => ToExpiryDto(x, today))
            .ToList();

        var file = excelExport.Export(
            isArabic ? "تقرير_الصلاحية" : "ExpiryReport",
            "BatchExpiry",
            rows,
            BuildExpiryColumns(isArabic));

        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportExpiryPdfAsync(BatchExpiryReportFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Inventory.Print) is { } authError)
            return authError;

        if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
            return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

        var today = DateOnly.FromDateTime(dateTime.UtcNow.UtcDateTime);
        var rows = (await (await BuildExpiryProjectionAsync(request, today, ct))
            .Take(MaxExportRows)
            .ToListAsync(ct))
            .Select(x => ToExpiryDto(x, today))
            .ToList();

        var file = pdfExport.ExportTable(
            isArabic ? "تقرير صلاحية التشغيلات" : "Batch Expiry Report",
            "BatchExpiry",
            isArabic,
            rows,
            BuildExpiryColumns(isArabic, formatQuantities: true));

        return Result<ExportFileResponse>.Success(file);
    }

    private async Task<IQueryable<Domain.Entities.Inventory.StockTransaction>> BuildLedgerQueryAsync(
        StockTransactionFilterRequest request,
        CancellationToken ct)
    {
        var fy = await settingsAccessor.GetActiveFinancialYearPeriodAsync(ct);
        var fromDate = request.FromDate ?? fy.StartDate;
        var toDate = request.ToDate ?? fy.EndDate;
        var fromUtc = new DateTimeOffset(fromDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toUtcExclusive = new DateTimeOffset(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var query = db.StockTransactions.AsNoTracking()
            .Where(t => t.TransactionDateUtc >= fromUtc && t.TransactionDateUtc < toUtcExclusive);

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowedIds = currentUser.AllowedWarehouseIds;
            query = query.Where(t => allowedIds.Contains(t.WarehouseId));
        }

        if (request.WarehouseId.HasValue)
            query = query.Where(t => t.WarehouseId == request.WarehouseId.Value);

        if (request.ProductId.HasValue)
            query = query.Where(t => t.ProductId == request.ProductId.Value);

        if (request.StockStatus.HasValue)
            query = query.Where(t => t.StockStatus == request.StockStatus.Value);

        if (request.ReferenceType.HasValue)
            query = query.Where(t => t.ReferenceType == request.ReferenceType.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(t =>
                t.ReferenceNumber.Contains(term) ||
                t.Product.Code.Contains(term) ||
                t.Product.NameAr.Contains(term) ||
                t.Product.NameEn.Contains(term));
        }

        return query.OrderByDescending(t => t.TransactionDateUtc).ThenByDescending(t => t.Id);
    }

    private static IQueryable<StockTransactionDto> ProjectLedger(IQueryable<Domain.Entities.Inventory.StockTransaction> query) =>
        query.Select(t => new StockTransactionDto(
            t.Id,
            t.WarehouseId,
            t.Warehouse.NameAr,
            t.Warehouse.NameEn,
            t.ProductId,
            t.Product.Code,
            t.Product.NameAr,
            t.Product.NameEn,
            t.ProductBatchId,
            t.ProductBatch != null ? t.ProductBatch.BatchNumber : null,
            t.UnitId,
            t.Unit.NameAr,
            t.Unit.NameEn,
            t.Quantity,
            t.BaseQuantity,
            t.StockStatus,
            t.Direction,
            t.UnitCost,
            t.TotalCost,
            t.BalanceAfter,
            t.ReferenceType,
            t.ReferenceId,
            t.ReferenceNumber,
            t.IsReversal,
            t.TransactionDateUtc,
            t.Username,
            t.Notes));

    private sealed record BatchExpiryProjectionRow(
        int WarehouseId,
        string WarehouseNameAr,
        string WarehouseNameEn,
        int ProductId,
        string ProductCode,
        string ProductNameAr,
        string ProductNameEn,
        int ProductBatchId,
        string BatchNumber,
        DateOnly? ProductionDate,
        DateOnly ExpirationDate,
        StockStatus StockStatus,
        decimal QuantityOnHand);

    private static BatchExpiryReportItemDto ToExpiryDto(BatchExpiryProjectionRow row, DateOnly today) => new(
        row.WarehouseId,
        row.WarehouseNameAr,
        row.WarehouseNameEn,
        row.ProductId,
        row.ProductCode,
        row.ProductNameAr,
        row.ProductNameEn,
        row.ProductBatchId,
        row.BatchNumber,
        row.ProductionDate,
        row.ExpirationDate,
        row.StockStatus,
        row.QuantityOnHand,
        row.ExpirationDate.DayNumber - today.DayNumber,
        row.ExpirationDate < today);

    private async Task<IQueryable<BatchExpiryProjectionRow>> BuildExpiryProjectionAsync(
        BatchExpiryReportFilterRequest request,
        DateOnly today,
        CancellationToken ct)
    {
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var daysWindow = request.WithinDays ?? runtime.ExpiryWarningDays;
        var cutoffDate = today.AddDays(daysWindow);

        var query = db.StockBalances.AsNoTracking()
            .Where(b => b.ProductBatchId != null && b.QuantityOnHand > 0m && b.ProductBatch!.ExpirationDate != null);

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowedIds = currentUser.AllowedWarehouseIds;
            query = query.Where(b => allowedIds.Contains(b.WarehouseId));
        }

        if (request.WarehouseId.HasValue)
            query = query.Where(b => b.WarehouseId == request.WarehouseId.Value);

        if (request.ProductId.HasValue)
            query = query.Where(b => b.ProductId == request.ProductId.Value);

        query = request.ExpiredOnly
            ? query.Where(b => b.ProductBatch!.ExpirationDate!.Value < today)
            : query.Where(b => b.ProductBatch!.ExpirationDate!.Value <= cutoffDate);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(b =>
                b.Product.Code.Contains(term) ||
                b.Product.NameAr.Contains(term) ||
                b.Product.NameEn.Contains(term) ||
                b.ProductBatch!.BatchNumber.Contains(term));
        }

        return query
            .OrderBy(b => b.ProductBatch!.ExpirationDate!.Value)
            .ThenBy(b => b.Id)
            .Select(b => new BatchExpiryProjectionRow(
                b.WarehouseId,
                b.Warehouse.NameAr,
                b.Warehouse.NameEn,
                b.ProductId,
                b.Product.Code,
                b.Product.NameAr,
                b.Product.NameEn,
                b.ProductBatchId!.Value,
                b.ProductBatch!.BatchNumber,
                b.ProductBatch.ProductionDate,
                b.ProductBatch.ExpirationDate!.Value,
                b.StockStatus,
                b.QuantityOnHand));
    }

    private static IReadOnlyList<ExportColumn<StockTransactionDto>> BuildLedgerColumns(bool isArabic, bool formatQuantities = false) =>
    [
        new(isArabic ? "المستند" : "Reference", r => r.ReferenceNumber),
        new(isArabic ? "المستودع" : "Warehouse", r => isArabic ? r.WarehouseNameAr : r.WarehouseNameEn),
        new(isArabic ? "الكود" : "Code", r => r.ProductCode),
        new(isArabic ? "المنتج" : "Product", r => isArabic ? r.ProductNameAr : r.ProductNameEn),
        new(isArabic ? "الحالة" : "Status", r => r.StockStatus.ToString()),
        new(isArabic ? "الحركة" : "Direction", r => r.Direction.ToString()),
        new(isArabic ? "الكمية الأساسية" : "Base Qty", r => formatQuantities ? QuantityFormatting.Format(r.BaseQuantity) : r.BaseQuantity),
        new(isArabic ? "تكلفة الوحدة" : "Unit Cost", r => r.UnitCost),
        new(isArabic ? "الرصيد بعد" : "Balance After", r => formatQuantities ? QuantityFormatting.Format(r.BalanceAfter) : r.BalanceAfter),
        new(isArabic ? "المستخدم" : "User", r => r.Username)
    ];

    private static IReadOnlyList<ExportColumn<BatchExpiryReportItemDto>> BuildExpiryColumns(bool isArabic, bool formatQuantities = false) =>
    [
        new(isArabic ? "المستودع" : "Warehouse", r => isArabic ? r.WarehouseNameAr : r.WarehouseNameEn),
        new(isArabic ? "الكود" : "Code", r => r.ProductCode),
        new(isArabic ? "المنتج" : "Product", r => isArabic ? r.ProductNameAr : r.ProductNameEn),
        new(isArabic ? "التشغيلة" : "Batch", r => r.BatchNumber),
        new(isArabic ? "تاريخ الانتهاء" : "Expiry Date", r => r.ExpirationDate.ToString("yyyy-MM-dd")),
        new(isArabic ? "الكمية" : "Qty", r => formatQuantities ? QuantityFormatting.Format(r.QuantityOnHand) : r.QuantityOnHand),
        new(isArabic ? "الحالة" : "Status", r => r.StockStatus.ToString()),
        new(isArabic ? "الأيام المتبقية" : "Days Left", r => r.DaysUntilExpiry)
    ];
}
