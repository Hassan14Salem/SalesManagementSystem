using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Inventory;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Application.Modules.Sales;

public interface ISalesReturnService
{
    Task<Result<PagedResult<SalesReturnDto>>> GetPagedAsync(SalesReturnFilterRequest request, CancellationToken ct = default);
    Task<Result<SalesReturnDetailDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<SalesReturnDetailDto>> CreateAsync(CreateSalesReturnRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<SalesReturnDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default);
    Task<Result<SalesReturnDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(SalesReturnFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(SalesReturnFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportDocumentPdfAsync(int id, bool isArabic, CancellationToken ct = default);
}

public sealed class SalesReturnService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsAccessor settingsAccessor,
    IStockMovementService stockMovementService,
    ICustomerLedgerService customerLedgerService,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<SalesReturnFilterRequest> filterValidator,
    IValidator<CreateSalesReturnRequest> createValidator) : ISalesReturnService
{
    private const int MaxExportRows = 5000;

    public Task<Result<PagedResult<SalesReturnDto>>> GetPagedAsync(SalesReturnFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<SalesReturnDto>>(Permissions.Sales.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var projected = BuildFilteredQuery(request).Select(r => new SalesReturnDto(
                r.Id,
                r.ReturnNumber,
                r.ReturnDate,
                r.Status,
                r.SalesInvoiceId,
                r.SalesInvoice.InvoiceNumber,
                r.CustomerId,
                r.Customer.NameAr,
                r.Customer.NameEn,
                r.WarehouseId,
                r.Warehouse.NameAr,
                r.Warehouse.NameEn,
                r.Subtotal,
                r.TaxAmount,
                r.TotalReturnAmount,
                r.ReturnedCostOfGoodsSold,
                r.ReceivableDeductionAmount,
                r.RefundPayableAmount,
                r.Reason,
                r.Notes,
                r.CreatedAtUtc,
                r.ApprovedBy,
                r.CancelledAtUtc,
                r.CancelledBy,
                r.CancellationReason,
                r.RowVersion));

            var page = await projected.ToPagedResultAsync(request, ct);
            return Result<PagedResult<SalesReturnDto>>.Success(page);
        }, ct);
    }

    public async Task<Result<SalesReturnDetailDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesReturnDetailDto>(Permissions.Sales.View) is { } authError)
            return authError;

        var dto = await db.SalesReturns
            .AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new SalesReturnDetailDto(
                r.Id,
                r.ReturnNumber,
                r.ReturnDate,
                r.Status,
                r.SalesInvoiceId,
                r.SalesInvoice.InvoiceNumber,
                r.CustomerId,
                r.Customer.NameAr,
                r.Customer.NameEn,
                r.WarehouseId,
                r.Warehouse.NameAr,
                r.Warehouse.NameEn,
                r.Subtotal,
                r.TaxAmount,
                r.TotalReturnAmount,
                r.ReturnedCostOfGoodsSold,
                r.ReceivableDeductionAmount,
                r.RefundPayableAmount,
                r.Reason,
                r.Notes,
                r.CreatedAtUtc,
                r.CreatedBy,
                r.ApprovedAtUtc,
                r.ApprovedBy,
                r.CancelledAtUtc,
                r.CancelledBy,
                r.CancellationReason,
                r.RowVersion,
                r.Lines.OrderBy(l => l.Id).Select(l => new SalesReturnLineDto(
                    l.Id,
                    l.SalesInvoiceLineId,
                    l.ProductId,
                    l.Product.Code,
                    l.Product.NameAr,
                    l.Product.NameEn,
                    l.ProductBatchId,
                    l.ProductBatch != null ? l.ProductBatch.BatchNumber : null,
                    l.UnitId,
                    l.Unit.NameAr,
                    l.Unit.NameEn,
                    l.Quantity,
                    l.BaseQuantity,
                    l.UnitPrice,
                    l.TaxRate,
                    l.LineSubtotal,
                    l.LineTotal,
                    l.UnitCostAtSale,
                    l.LineReturnedCost,
                    l.StockStatus,
                    l.Reason,
                    l.Notes)).ToList()))
            .FirstOrDefaultAsync(ct);

        if (dto is null)
            return Result<SalesReturnDetailDto>.Failure("Sales.ReturnNotFound", "Sales return not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(dto.WarehouseId))
            return currentUser.WarehouseForbidden<SalesReturnDetailDto>(dto.WarehouseId);

        return Result<SalesReturnDetailDto>.Success(dto);
    }

    public Task<Result<SalesReturnDetailDto>> CreateAsync(CreateSalesReturnRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesReturnDetailDto>(Permissions.Sales.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var invoice = await db.SalesInvoices
                .AsNoTracking()
                .Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == request.SalesInvoiceId, ct);

            if (invoice is null)
                return Result<SalesReturnDetailDto>.Failure("Sales.InvoiceNotFound", "Original sales invoice not found.", ErrorType.NotFound);

            if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
                return currentUser.WarehouseForbidden<SalesReturnDetailDto>(invoice.WarehouseId);

            if (invoice.Status != DocumentStatus.Approved)
            {
                return Result<SalesReturnDetailDto>.Failure(
                    "Sales.InvoiceNotApproved",
                    $"Sales returns can only be created for Approved sales invoices. Invoice '{invoice.InvoiceNumber}' is {invoice.Status}.",
                    ErrorType.Validation);
            }

            // Return stock to the original source warehouse by default, or permitted override
            var returnWarehouseId = request.ReturnWarehouseId ?? invoice.WarehouseId;
            if (!currentUser.CanAccessWarehouse(returnWarehouseId))
                return currentUser.WarehouseForbidden<SalesReturnDetailDto>(returnWarehouseId);

            var warehouseActive = await db.Warehouses.AnyAsync(w => w.Id == returnWarehouseId && w.IsActive, ct);
            if (!warehouseActive)
                return Result<SalesReturnDetailDto>.Failure("Sales.InvalidWarehouse", $"Warehouse {returnWarehouseId} was not found or is inactive.", ErrorType.Validation);

            var numberResult = await ResolveReturnNumberAsync(request.ReturnNumber, request.ReturnDate.Year, ct);
            if (numberResult.IsFailure)
                return Result<SalesReturnDetailDto>.Failure(numberResult.Error!);

            var invoiceLineMap = invoice.Lines.ToDictionary(l => l.Id);
            var cumulativeByLine = new Dictionary<int, decimal>();
            var returnLines = new List<SalesReturnLine>(request.Lines.Count);
            decimal subtotal = 0m;
            decimal totalReturnedCost = 0m;

            foreach (var reqLine in request.Lines)
            {
                if (!invoiceLineMap.TryGetValue(reqLine.SalesInvoiceLineId, out var invLine))
                {
                    return Result<SalesReturnDetailDto>.Failure(
                        "Sales.InvalidInvoiceLine",
                        $"Sales invoice line {reqLine.SalesInvoiceLineId} does not belong to invoice '{invoice.InvoiceNumber}'.",
                        ErrorType.Validation);
                }

                var conversionRatio = invLine.BaseQuantity / invLine.Quantity;
                var baseQty = decimal.Round(reqLine.Quantity * conversionRatio, 4, MidpointRounding.AwayFromZero);
                var currentCumulative = cumulativeByLine.GetValueOrDefault(invLine.Id) + baseQty;
                var returnable = invLine.GetRemainingReturnableBaseQuantity();

                if (currentCumulative > returnable)
                {
                    return Result<SalesReturnDetailDto>.Failure(
                        "Sales.ReturnQuantityExceeded",
                        $"Total return quantity ({currentCumulative:N4} base units) exceeds remaining returnable quantity ({returnable:N4}) for line {invLine.Id}.",
                        ErrorType.Validation);
                }

                cumulativeByLine[invLine.Id] = currentCumulative;

                var unitPrice = decimal.Round(invLine.EffectiveNetAmount / invLine.Quantity, 4, MidpointRounding.AwayFromZero);
                var lineSub = decimal.Round(reqLine.Quantity * unitPrice, 4, MidpointRounding.AwayFromZero);
                var lineTotal = decimal.Round(lineSub * (1m + invoice.TaxRate / 100m), 4, MidpointRounding.AwayFromZero);
                var lineCost = decimal.Round(baseQty * invLine.UnitCostAtSale, 4, MidpointRounding.AwayFromZero);

                subtotal += lineSub;
                totalReturnedCost += lineCost;

                returnLines.Add(new SalesReturnLine
                {
                    SalesInvoiceLineId = invLine.Id,
                    ProductId = invLine.ProductId,
                    ProductBatchId = invLine.ProductBatchId,
                    UnitId = invLine.UnitId,
                    Quantity = decimal.Round(reqLine.Quantity, 4, MidpointRounding.AwayFromZero),
                    BaseQuantity = baseQty,
                    UnitPrice = unitPrice,
                    TaxRate = invoice.TaxRate,
                    LineSubtotal = lineSub,
                    LineTotal = lineTotal,
                    UnitCostAtSale = invLine.UnitCostAtSale,
                    LineReturnedCost = lineCost,
                    StockStatus = reqLine.StockStatus,
                    Reason = string.IsNullOrWhiteSpace(reqLine.Reason) ? null : reqLine.Reason.Trim(),
                    Notes = string.IsNullOrWhiteSpace(reqLine.Notes) ? null : reqLine.Notes.Trim()
                });
            }

            subtotal = decimal.Round(subtotal, 4, MidpointRounding.AwayFromZero);
            var taxAmount = decimal.Round(subtotal * (invoice.TaxRate / 100m), 4, MidpointRounding.AwayFromZero);
            var totalReturnAmount = decimal.Round(subtotal + taxAmount, 4, MidpointRounding.AwayFromZero);

            var salesReturn = new SalesReturn
            {
                ReturnNumber = numberResult.Value!,
                ReturnDate = request.ReturnDate,
                Status = DocumentStatus.Draft,
                SalesInvoiceId = invoice.Id,
                CustomerId = invoice.CustomerId,
                WarehouseId = returnWarehouseId,
                Subtotal = subtotal,
                TaxAmount = taxAmount,
                TotalReturnAmount = totalReturnAmount,
                ReturnedCostOfGoodsSold = decimal.Round(totalReturnedCost, 4, MidpointRounding.AwayFromZero),
                Reason = request.Reason.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                Lines = returnLines
            };

            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                db.SalesReturns.Add(salesReturn);
                await db.SaveChangesAsync(innerCt);
                await auditLogger.LogAsync(
                    "Create",
                    nameof(SalesReturn),
                    salesReturn.Id.ToString(),
                    null,
                    new { salesReturn.ReturnNumber, invoice.InvoiceNumber, salesReturn.TotalReturnAmount },
                    innerCt);
            }, ct);

            return await GetByIdAsync(salesReturn.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Sales.Delete) is { } authError)
            return authError;

        var ret = await db.SalesReturns.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (ret is null)
            return Result.Failure("Sales.ReturnNotFound", "Sales return not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(ret.WarehouseId))
            return Result.Failure("Auth.WarehouseForbidden", $"Access to warehouse {ret.WarehouseId} is forbidden.", ErrorType.Forbidden);

        if (ret.Status != DocumentStatus.Draft)
        {
            return Result.Failure(
                "Sales.ReturnImmutable",
                $"Sales return '{ret.ReturnNumber}' is {ret.Status} and cannot be deleted. Cancel via reversal instead.",
                ErrorType.Validation);
        }

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.SalesReturns.Remove(ret);
            await db.SaveChangesAsync(innerCt);
            await auditLogger.LogAsync("Delete", nameof(SalesReturn), id.ToString(), new { ret.ReturnNumber }, null, innerCt);
        }, ct);

        return Result.Success();
    }

    public async Task<Result<SalesReturnDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesReturnDetailDto>(Permissions.Sales.Approve) is { } authError)
            return authError;

        var ret = await db.SalesReturns
            .Include(r => r.Lines)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (ret is null)
            return Result<SalesReturnDetailDto>.Failure("Sales.ReturnNotFound", "Sales return not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(ret.WarehouseId))
            return currentUser.WarehouseForbidden<SalesReturnDetailDto>(ret.WarehouseId);

        if (ret.Status != DocumentStatus.Draft)
        {
            return Result<SalesReturnDetailDto>.Failure(
                "Sales.InvalidStatusTransition",
                $"Sales return '{ret.ReturnNumber}' is {ret.Status} and cannot be approved.",
                ErrorType.Validation);
        }

        var invoice = await db.SalesInvoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == ret.SalesInvoiceId, ct);

        if (invoice is null || invoice.Status != DocumentStatus.Approved)
        {
            return Result<SalesReturnDetailDto>.Failure(
                "Sales.InvoiceNotApproved",
                "Original sales invoice must be Approved before approving a return.",
                ErrorType.Validation);
        }

        db.SetOriginalRowVersion(ret, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";
        var invoiceLinesMap = invoice.Lines.ToDictionary(l => l.Id);

        try
        {
            foreach (var line in ret.Lines)
            {
                if (!invoiceLinesMap.TryGetValue(line.SalesInvoiceLineId, out var invLine))
                    throw new DomainException($"Invoice line {line.SalesInvoiceLineId} not found.");

                db.SetOriginalRowVersion(invLine, invLine.RowVersion);
                invLine.RecordReturnedBaseQuantity(line.BaseQuantity);
            }
        }
        catch (DomainException ex)
        {
            return Result<SalesReturnDetailDto>.Failure("Sales.ReturnQuantityExceeded", ex.Message, ErrorType.Validation);
        }

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                foreach (var line in ret.Lines)
                {
                    var inboundResult = await stockMovementService.PostInboundAsync(new StockMovementPostingRequest(
                        ret.WarehouseId,
                        line.ProductId,
                        line.ProductBatchId,
                        line.UnitId,
                        line.Quantity,
                        line.BaseQuantity,
                        line.UnitCostAtSale,
                        line.StockStatus,
                        StockReferenceType.CustomerReturn,
                        ret.Id,
                        line.Id,
                        ret.ReturnNumber,
                        line.Reason ?? ret.Reason), innerCt);

                    if (inboundResult.IsFailure)
                        throw new TransactionAbortException(inboundResult.Error!);
                }

                var balance = await customerLedgerService.GetOrCreateBalanceAsync(ret.CustomerId, innerCt);
                var receivableDeduction = Math.Min(ret.TotalReturnAmount, Math.Min(invoice.RemainingAmount, Math.Max(0m, balance.ReceivableBalance)));
                receivableDeduction = decimal.Round(receivableDeduction, 4, MidpointRounding.AwayFromZero);
                var refundPayable = decimal.Round(ret.TotalReturnAmount - receivableDeduction, 4, MidpointRounding.AwayFromZero);

                invoice.ApplyReturn(ret.Subtotal, ret.TaxAmount, ret.TotalReturnAmount, ret.ReturnedCostOfGoodsSold, receivableDeduction);
                ret.MarkApproved(now, actor, receivableDeduction, refundPayable);

                var ledgerResult = await customerLedgerService.PostLedgerEntryAsync(
                    ret.CustomerId,
                    CustomerTransactionType.SalesReturn,
                    ret.TotalReturnAmount,
                    receivableDelta: -receivableDeduction,
                    refundPayableDelta: refundPayable,
                    ret.Id,
                    ret.ReturnNumber,
                    isReversal: false,
                    $"Approved sales return {ret.ReturnNumber} for invoice {invoice.InvoiceNumber}",
                    innerCt);

                if (ledgerResult.IsFailure)
                    throw new TransactionAbortException(ledgerResult.Error!);

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Approve",
                    nameof(SalesReturn),
                    ret.Id.ToString(),
                    new { Status = DocumentStatus.Draft },
                    new
                    {
                        Status = ret.Status,
                        ret.TotalReturnAmount,
                        ret.ReceivableDeductionAmount,
                        ret.RefundPayableAmount,
                        invoice.NetHistoricalProfit
                    },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<SalesReturnDetailDto>.Failure(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<SalesReturnDetailDto>.Failure(
                "Concurrency.Conflict",
                "This sales return, invoice, or customer balance was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }

        return await GetByIdAsync(ret.Id, ct);
    }

    public async Task<Result<SalesReturnDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesReturnDetailDto>(Permissions.Sales.Cancel) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<SalesReturnDetailDto>.Failure("Sales.CancellationReasonRequired", "Cancellation reason is required.", ErrorType.Validation);

        var ret = await db.SalesReturns
            .Include(r => r.Lines)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (ret is null)
            return Result<SalesReturnDetailDto>.Failure("Sales.ReturnNotFound", "Sales return not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(ret.WarehouseId))
            return currentUser.WarehouseForbidden<SalesReturnDetailDto>(ret.WarehouseId);

        if (ret.Status != DocumentStatus.Approved)
        {
            return Result<SalesReturnDetailDto>.Failure(
                "Sales.InvalidStatusTransition",
                $"Only Approved sales returns can be cancelled via reversal. Current status is {ret.Status}.",
                ErrorType.Validation);
        }

        var invoice = await db.SalesInvoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == ret.SalesInvoiceId, ct);

        if (invoice is null)
            return Result<SalesReturnDetailDto>.Failure("Sales.InvoiceNotFound", "Original sales invoice not found.", ErrorType.NotFound);

        db.SetOriginalRowVersion(ret, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";
        var invoiceLinesMap = invoice.Lines.ToDictionary(l => l.Id);

        try
        {
            foreach (var line in ret.Lines)
            {
                if (invoiceLinesMap.TryGetValue(line.SalesInvoiceLineId, out var invLine))
                    invLine.ReverseReturnedBaseQuantity(line.BaseQuantity);
            }

            invoice.ReverseReturn(ret.Subtotal, ret.TaxAmount, ret.TotalReturnAmount, ret.ReturnedCostOfGoodsSold, ret.ReceivableDeductionAmount);
            ret.MarkCancelled(now, actor, request.Reason);
        }
        catch (DomainException ex)
        {
            return Result<SalesReturnDetailDto>.Failure("Sales.InvalidState", ex.Message, ErrorType.Validation);
        }

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                var stockReverseResult = await stockMovementService.ReverseReferenceDocumentAsync(
                    StockReferenceType.CustomerReturn,
                    ret.Id,
                    request.Reason,
                    innerCt);

                if (stockReverseResult.IsFailure)
                    throw new TransactionAbortException(stockReverseResult.Error!);

                var ledgerReverseResult = await customerLedgerService.PostLedgerEntryAsync(
                    ret.CustomerId,
                    CustomerTransactionType.ReturnReversal,
                    ret.TotalReturnAmount,
                    receivableDelta: ret.ReceivableDeductionAmount,
                    refundPayableDelta: -ret.RefundPayableAmount,
                    ret.Id,
                    ret.ReturnNumber,
                    isReversal: true,
                    $"Cancellation of sales return {ret.ReturnNumber}: {request.Reason.Trim()}",
                    innerCt);

                if (ledgerReverseResult.IsFailure)
                    throw new TransactionAbortException(ledgerReverseResult.Error!);

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Cancel",
                    nameof(SalesReturn),
                    ret.Id.ToString(),
                    new { Status = DocumentStatus.Approved },
                    new { Status = ret.Status, ret.CancellationReason },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<SalesReturnDetailDto>.Failure(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<SalesReturnDetailDto>.Failure(
                "Concurrency.Conflict",
                "This sales return or customer balance was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }

        return await GetByIdAsync(ret.Id, ct);
    }

    public Task<Result<ExportFileResponse>> ExportExcelAsync(SalesReturnFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var rows = await BuildFilteredQuery(request)
                .Take(MaxExportRows)
                .Select(r => new SalesReturnDto(
                    r.Id, r.ReturnNumber, r.ReturnDate, r.Status, r.SalesInvoiceId,
                    r.SalesInvoice.InvoiceNumber, r.CustomerId, r.Customer.NameAr, r.Customer.NameEn,
                    r.WarehouseId, r.Warehouse.NameAr, r.Warehouse.NameEn, r.Subtotal, r.TaxAmount,
                    r.TotalReturnAmount, r.ReturnedCostOfGoodsSold, r.ReceivableDeductionAmount,
                    r.RefundPayableAmount, r.Reason, r.Notes, r.CreatedAtUtc, r.ApprovedBy,
                    r.CancelledAtUtc, r.CancelledBy, r.CancellationReason, r.RowVersion))
                .ToListAsync(ct);

            return Result<ExportFileResponse>.Success(excelExport.Export(
                isArabic ? "مرتجعات المبيعات" : "SalesReturns",
                "SalesReturns",
                rows,
                BuildExportColumns(isArabic)));
        }, ct);
    }

    public Task<Result<ExportFileResponse>> ExportPdfAsync(SalesReturnFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var rows = await BuildFilteredQuery(request)
                .Take(MaxExportRows)
                .Select(r => new SalesReturnDto(
                    r.Id, r.ReturnNumber, r.ReturnDate, r.Status, r.SalesInvoiceId,
                    r.SalesInvoice.InvoiceNumber, r.CustomerId, r.Customer.NameAr, r.Customer.NameEn,
                    r.WarehouseId, r.Warehouse.NameAr, r.Warehouse.NameEn, r.Subtotal, r.TaxAmount,
                    r.TotalReturnAmount, r.ReturnedCostOfGoodsSold, r.ReceivableDeductionAmount,
                    r.RefundPayableAmount, r.Reason, r.Notes, r.CreatedAtUtc, r.ApprovedBy,
                    r.CancelledAtUtc, r.CancelledBy, r.CancellationReason, r.RowVersion))
                .ToListAsync(ct);

            return Result<ExportFileResponse>.Success(pdfExport.ExportTable(
                isArabic ? "تقرير مرتجعات المبيعات" : "Sales Returns Report",
                "SalesReturns",
                isArabic,
                rows,
                BuildExportColumns(isArabic)));
        }, ct);
    }

    public async Task<Result<ExportFileResponse>> ExportDocumentPdfAsync(int id, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is { } authError)
            return authError;

        var returnResult = await GetByIdAsync(id, ct);
        if (returnResult.IsFailure)
            return Result<ExportFileResponse>.Failure(returnResult.Error!);

        var doc = returnResult.Value!;
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);

        var companyHeader = new ReportExportHeader(
            Title: isArabic ? "إشعار مرتجع مبيعات" : "Sales Return Credit Note",
            Subtitle: isArabic ? $"مرتبط بالفاتورة #{doc.OriginalInvoiceNumber}" : $"Referencing Invoice #{doc.OriginalInvoiceNumber}",
            CompanyName: isArabic ? runtime.CompanyNameAr : runtime.CompanyNameEn,
            CompanyLogo: !string.IsNullOrEmpty(runtime.LogoBase64) ? Convert.FromBase64String(runtime.LogoBase64) : null);

        var header = new DocumentHeaderInfo(
            DocumentTitle: isArabic ? "إشعار مرتجع مبيعات" : "Sales Return Credit Note",
            DocumentNumber: doc.ReturnNumber,
            DocumentDate: doc.ReturnDate,
            StatusText: doc.Status.ToString(),
            WarehouseName: isArabic ? doc.WarehouseNameAr : doc.WarehouseNameEn,
            CounterpartyType: isArabic ? "بيانات العميل" : "Customer Information",
            CounterpartyName: isArabic ? doc.CustomerNameAr : doc.CustomerNameEn,
            Notes: doc.Reason);

        var lines = doc.Lines.Select((l, idx) => new DocumentLineItem(
            LineNumber: idx + 1,
            ItemCode: l.ProductCode,
            ItemName: isArabic ? l.ProductNameAr : l.ProductNameEn,
            UnitName: isArabic ? l.UnitNameAr : l.UnitNameEn,
            Quantity: l.Quantity,
            UnitPrice: l.UnitPrice,
            DiscountAmount: 0m,
            TotalAmount: l.LineTotal,
            BatchNumber: l.BatchNumber)).ToList();

        var summary = new DocumentFinancialSummary(
            Subtotal: doc.Subtotal,
            DiscountTotal: 0m,
            NetTotal: doc.Subtotal,
            TaxRate: doc.Subtotal > 0 ? (doc.TaxAmount / doc.Subtotal) * 100m : 0m,
            TaxAmount: doc.TaxAmount,
            ExpensesTotal: 0m,
            GrandTotal: doc.TotalReturnAmount);

        var model = new DocumentPdfModel(companyHeader, header, lines, summary);
        return Result<ExportFileResponse>.Success(pdfExport.ExportDocumentPdf(model, isArabic));
    }

    private IQueryable<SalesReturn> BuildFilteredQuery(SalesReturnFilterRequest request)
    {
        var query = db.SalesReturns.AsNoTracking();

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowed = currentUser.AllowedWarehouseIds;
            query = query.Where(r => allowed.Contains(r.WarehouseId));
        }

        if (request.CustomerId.HasValue)
            query = query.Where(r => r.CustomerId == request.CustomerId.Value);

        if (request.SalesInvoiceId.HasValue)
            query = query.Where(r => r.SalesInvoiceId == request.SalesInvoiceId.Value);

        if (request.Status.HasValue)
            query = query.Where(r => r.Status == request.Status.Value);

        if (request.FromDate.HasValue)
            query = query.Where(r => r.ReturnDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(r => r.ReturnDate <= request.ToDate.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(r =>
                r.ReturnNumber.Contains(term) ||
                r.SalesInvoice.InvoiceNumber.Contains(term) ||
                r.Customer.NameAr.Contains(term) ||
                r.Customer.NameEn.Contains(term));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("total", true) => query.OrderByDescending(r => r.TotalReturnAmount).ThenByDescending(r => r.Id),
            ("total", false) => query.OrderBy(r => r.TotalReturnAmount).ThenBy(r => r.Id),
            ("date", false) => query.OrderBy(r => r.ReturnDate).ThenBy(r => r.Id),
            _ => query.OrderByDescending(r => r.ReturnDate).ThenByDescending(r => r.Id)
        };
    }

    private async Task<Result<string>> ResolveReturnNumberAsync(string? requestedNumber, int year, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(requestedNumber))
        {
            var trimmed = requestedNumber.Trim();
            if (await db.SalesReturns.AnyAsync(r => r.ReturnNumber == trimmed, ct))
                return Result<string>.Failure("Sales.DuplicateReturnNumber", $"Sales return number '{trimmed}' already exists.", ErrorType.Conflict);
            return Result<string>.Success(trimmed);
        }

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var count = await db.SalesReturns.CountAsync(ct);

        for (var attempt = 1; attempt <= 25; attempt++)
        {
            var candidate = SettingsFormattingHelper.FormatDocumentNumber(
                runtime.SalesReturnPrefix,
                year,
                runtime.IncludeYearInDocumentNumber,
                count + attempt,
                runtime.DocumentSequenceDigits);

            if (!await db.SalesReturns.AnyAsync(r => r.ReturnNumber == candidate, ct))
                return Result<string>.Success(candidate);
        }

        return Result<string>.Failure("Sales.NumberGenerationFailed", "Unable to generate a unique sales return number.", ErrorType.Conflict);
    }

    private static IReadOnlyList<ExportColumn<SalesReturnDto>> BuildExportColumns(bool isArabic) =>
    [
        new(isArabic ? "رقم المرتجع" : "Return #", x => x.ReturnNumber),
        new(isArabic ? "التاريخ" : "Date", x => x.ReturnDate.ToString("yyyy-MM-dd")),
        new(isArabic ? "الحالة" : "Status", x => x.Status.ToString()),
        new(isArabic ? "رقم الفاتورة" : "Invoice #", x => x.OriginalInvoiceNumber),
        new(isArabic ? "العميل" : "Customer", x => isArabic ? x.CustomerNameAr : x.CustomerNameEn),
        new(isArabic ? "الإجمالي" : "Total Return", x => x.TotalReturnAmount),
        new(isArabic ? "خصم الذمم" : "Receivable Deducted", x => x.ReceivableDeductionAmount),
        new(isArabic ? "مسترد للعميل" : "Refund Payable", x => x.RefundPayableAmount),
        new(isArabic ? "السبب" : "Reason", x => x.Reason)
    ];

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}
