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
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Purchasing;

namespace SalesSystem.Application.Modules.Purchasing;

public interface IPurchaseReturnService
{
    Task<Result<PagedResult<PurchaseReturnDto>>> GetPagedAsync(PurchaseReturnFilterRequest request, CancellationToken ct = default);
    Task<Result<PurchaseReturnDetailDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<PurchaseReturnDetailDto>> CreateAsync(CreatePurchaseReturnRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<PurchaseReturnDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default);
    Task<Result<PurchaseReturnDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(PurchaseReturnFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(PurchaseReturnFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportDocumentPdfAsync(int id, bool isArabic, CancellationToken ct = default);
}

public sealed class PurchaseReturnService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsAccessor settingsAccessor,
    IStockMovementService stockMovementService,
    ISupplierLedgerService supplierLedgerService,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<PurchaseReturnFilterRequest> filterValidator,
    IValidator<CreatePurchaseReturnRequest> createValidator) : IPurchaseReturnService
{
    private const int MaxExportRows = 5000;

    public Task<Result<PagedResult<PurchaseReturnDto>>> GetPagedAsync(PurchaseReturnFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<PurchaseReturnDto>>(Permissions.Purchasing.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var projected = BuildFilteredQuery(request).Select(r => new PurchaseReturnDto(
                r.Id,
                r.ReturnNumber,
                r.ReturnDate,
                r.Status,
                r.PurchaseInvoiceId,
                r.PurchaseInvoice.InvoiceNumber,
                r.SupplierId,
                r.Supplier.NameAr,
                r.Supplier.NameEn,
                r.WarehouseId,
                r.Warehouse.NameAr,
                r.Warehouse.NameEn,
                r.Subtotal,
                r.TaxAmount,
                r.TotalReturnAmount,
                r.PayableDeductionAmount,
                r.RefundReceivableAmount,
                r.Reason,
                r.Notes,
                r.CreatedAtUtc,
                r.ApprovedBy,
                r.CancelledAtUtc,
                r.CancelledBy,
                r.CancellationReason,
                r.RowVersion));

            var page = await projected.ToPagedResultAsync(request, ct);
            return Result<PagedResult<PurchaseReturnDto>>.Success(page);
        }, ct);
    }

    public async Task<Result<PurchaseReturnDetailDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseReturnDetailDto>(Permissions.Purchasing.View) is { } authError)
            return authError;

        var dto = await db.PurchaseReturns
            .AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new PurchaseReturnDetailDto(
                r.Id,
                r.ReturnNumber,
                r.ReturnDate,
                r.Status,
                r.PurchaseInvoiceId,
                r.PurchaseInvoice.InvoiceNumber,
                r.SupplierId,
                r.Supplier.NameAr,
                r.Supplier.NameEn,
                r.WarehouseId,
                r.Warehouse.NameAr,
                r.Warehouse.NameEn,
                r.Subtotal,
                r.TaxAmount,
                r.TotalReturnAmount,
                r.PayableDeductionAmount,
                r.RefundReceivableAmount,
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
                r.Lines.OrderBy(l => l.Id).Select(l => new PurchaseReturnLineDto(
                    l.Id,
                    l.PurchaseInvoiceLineId,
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
                    l.LineTotal,
                    l.StockStatus,
                    l.Reason,
                    l.Notes)).ToList()))
            .FirstOrDefaultAsync(ct);

        if (dto is null)
            return Result<PurchaseReturnDetailDto>.Failure("Purchasing.ReturnNotFound", "Purchase return not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(dto.WarehouseId))
            return currentUser.WarehouseForbidden<PurchaseReturnDetailDto>(dto.WarehouseId);

        return Result<PurchaseReturnDetailDto>.Success(dto);
    }

    public Task<Result<PurchaseReturnDetailDto>> CreateAsync(CreatePurchaseReturnRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseReturnDetailDto>(Permissions.Purchasing.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var invoice = await db.PurchaseInvoices
                .AsNoTracking()
                .Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == request.PurchaseInvoiceId, ct);

            if (invoice is null)
                return Result<PurchaseReturnDetailDto>.Failure("Purchasing.InvoiceNotFound", "Original purchase invoice not found.", ErrorType.NotFound);

            if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
                return currentUser.WarehouseForbidden<PurchaseReturnDetailDto>(invoice.WarehouseId);

            if (invoice.Status != DocumentStatus.Approved)
            {
                return Result<PurchaseReturnDetailDto>.Failure(
                    "Purchasing.InvoiceNotApproved",
                    $"Purchase returns can only be created for Approved purchase invoices. Invoice '{invoice.InvoiceNumber}' is {invoice.Status}.",
                    ErrorType.Validation);
            }

            var numberResult = await ResolveReturnNumberAsync(request.ReturnNumber, request.ReturnDate.Year, ct);
            if (numberResult.IsFailure)
                return Result<PurchaseReturnDetailDto>.Failure(numberResult.Error!);

            var invoiceLineMap = invoice.Lines.ToDictionary(l => l.Id);
            var cumulativeByLine = new Dictionary<int, decimal>();
            var returnLines = new List<PurchaseReturnLine>(request.Lines.Count);
            decimal subtotal = 0m;

            foreach (var reqLine in request.Lines)
            {
                if (!invoiceLineMap.TryGetValue(reqLine.PurchaseInvoiceLineId, out var invLine))
                {
                    return Result<PurchaseReturnDetailDto>.Failure(
                        "Purchasing.InvalidInvoiceLine",
                        $"Purchase invoice line {reqLine.PurchaseInvoiceLineId} does not belong to invoice '{invoice.InvoiceNumber}'.",
                        ErrorType.Validation);
                }

                var conversionRatio = invLine.BaseQuantity / invLine.Quantity;
                var baseQty = decimal.Round(reqLine.Quantity * conversionRatio, 4, MidpointRounding.AwayFromZero);
                var currentCumulative = cumulativeByLine.GetValueOrDefault(invLine.Id) + baseQty;
                var returnable = invLine.GetRemainingReturnableBaseQuantity();

                if (currentCumulative > returnable)
                {
                    return Result<PurchaseReturnDetailDto>.Failure(
                        "Purchasing.ReturnQuantityExceeded",
                        $"Total return quantity ({currentCumulative:N4} base units) exceeds remaining returnable quantity ({returnable:N4}) for line {invLine.Id}.",
                        ErrorType.Validation);
                }

                cumulativeByLine[invLine.Id] = currentCumulative;

                // Calculate net effective unit price after line & proportional header discount
                var headerDiscountShare = invoice.GoodsSubtotal > 0m
                    ? decimal.Round(invoice.HeaderDiscountAmount * (invLine.LineNetAmount / invoice.GoodsSubtotal), 4, MidpointRounding.AwayFromZero)
                    : 0m;
                var effectiveLineNet = Math.Max(0m, invLine.LineNetAmount - headerDiscountShare);
                var unitPrice = decimal.Round(effectiveLineNet / invLine.Quantity, 4, MidpointRounding.AwayFromZero);
                var lineSub = decimal.Round(reqLine.Quantity * unitPrice, 4, MidpointRounding.AwayFromZero);
                var lineTotal = decimal.Round(lineSub * (1m + invoice.TaxRate / 100m), 4, MidpointRounding.AwayFromZero);

                subtotal += lineSub;

                returnLines.Add(new PurchaseReturnLine
                {
                    PurchaseInvoiceLineId = invLine.Id,
                    ProductId = invLine.ProductId,
                    ProductBatchId = invLine.ProductBatchId,
                    UnitId = invLine.UnitId,
                    Quantity = decimal.Round(reqLine.Quantity, 4, MidpointRounding.AwayFromZero),
                    BaseQuantity = baseQty,
                    UnitPrice = unitPrice,
                    TaxRate = invoice.TaxRate,
                    LineTotal = lineTotal,
                    StockStatus = reqLine.StockStatus,
                    Reason = string.IsNullOrWhiteSpace(reqLine.Reason) ? null : reqLine.Reason.Trim(),
                    Notes = string.IsNullOrWhiteSpace(reqLine.Notes) ? null : reqLine.Notes.Trim()
                });
            }

            subtotal = decimal.Round(subtotal, 4, MidpointRounding.AwayFromZero);
            var taxAmount = decimal.Round(subtotal * (invoice.TaxRate / 100m), 4, MidpointRounding.AwayFromZero);
            var totalReturnAmount = decimal.Round(subtotal + taxAmount, 4, MidpointRounding.AwayFromZero);

            var purchaseReturn = new PurchaseReturn
            {
                ReturnNumber = numberResult.Value!,
                ReturnDate = request.ReturnDate,
                Status = DocumentStatus.Draft,
                PurchaseInvoiceId = invoice.Id,
                SupplierId = invoice.SupplierId,
                WarehouseId = invoice.WarehouseId,
                Subtotal = subtotal,
                TaxAmount = taxAmount,
                TotalReturnAmount = totalReturnAmount,
                Reason = request.Reason.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                Lines = returnLines
            };

            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                db.PurchaseReturns.Add(purchaseReturn);
                await db.SaveChangesAsync(innerCt);
                await auditLogger.LogAsync(
                    "Create",
                    nameof(PurchaseReturn),
                    purchaseReturn.Id.ToString(),
                    null,
                    new { purchaseReturn.ReturnNumber, invoice.InvoiceNumber, purchaseReturn.TotalReturnAmount },
                    innerCt);
            }, ct);

            return await GetByIdAsync(purchaseReturn.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Purchasing.Delete) is { } authError)
            return authError;

        var ret = await db.PurchaseReturns.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (ret is null)
            return Result.Failure("Purchasing.ReturnNotFound", "Purchase return not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(ret.WarehouseId))
            return Result.Failure("Auth.WarehouseForbidden", $"Access to warehouse {ret.WarehouseId} is forbidden.", ErrorType.Forbidden);

        if (ret.Status != DocumentStatus.Draft)
        {
            return Result.Failure(
                "Purchasing.ReturnImmutable",
                $"Purchase return '{ret.ReturnNumber}' is {ret.Status} and cannot be deleted. Cancel via reversal instead.",
                ErrorType.Validation);
        }

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.PurchaseReturns.Remove(ret);
            await db.SaveChangesAsync(innerCt);
            await auditLogger.LogAsync("Delete", nameof(PurchaseReturn), id.ToString(), new { ret.ReturnNumber }, null, innerCt);
        }, ct);

        return Result.Success();
    }

    public async Task<Result<PurchaseReturnDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseReturnDetailDto>(Permissions.Purchasing.Approve) is { } authError)
            return authError;

        var ret = await db.PurchaseReturns
            .Include(r => r.Lines)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (ret is null)
            return Result<PurchaseReturnDetailDto>.Failure("Purchasing.ReturnNotFound", "Purchase return not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(ret.WarehouseId))
            return currentUser.WarehouseForbidden<PurchaseReturnDetailDto>(ret.WarehouseId);

        if (ret.Status != DocumentStatus.Draft)
        {
            return Result<PurchaseReturnDetailDto>.Failure(
                "Purchasing.InvalidStatusTransition",
                $"Purchase return '{ret.ReturnNumber}' is {ret.Status} and cannot be approved.",
                ErrorType.Validation);
        }

        var invoice = await db.PurchaseInvoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == ret.PurchaseInvoiceId, ct);

        if (invoice is null || invoice.Status != DocumentStatus.Approved)
        {
            return Result<PurchaseReturnDetailDto>.Failure(
                "Purchasing.InvoiceNotApproved",
                "Original purchase invoice must be Approved before approving a return.",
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
                if (!invoiceLinesMap.TryGetValue(line.PurchaseInvoiceLineId, out var invLine))
                    throw new DomainException($"Invoice line {line.PurchaseInvoiceLineId} not found.");

                db.SetOriginalRowVersion(invLine, invLine.RowVersion);
                invLine.RecordReturnedBaseQuantity(line.BaseQuantity);
            }
        }
        catch (DomainException ex)
        {
            return Result<PurchaseReturnDetailDto>.Failure("Purchasing.ReturnQuantityExceeded", ex.Message, ErrorType.Validation);
        }

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                foreach (var line in ret.Lines)
                {
                    var outboundResult = await stockMovementService.PostOutboundAsync(new StockMovementPostingRequest(
                        ret.WarehouseId,
                        line.ProductId,
                        line.ProductBatchId,
                        line.UnitId,
                        line.Quantity,
                        line.BaseQuantity,
                        0m,
                        line.StockStatus,
                        StockReferenceType.SupplierReturn,
                        ret.Id,
                        line.Id,
                        ret.ReturnNumber,
                        line.Reason ?? ret.Reason),
                        enforceExpiryPolicy: false,
                        innerCt);

                    if (outboundResult.IsFailure)
                        throw new TransactionAbortException(outboundResult.Error!);
                }

                var balance = await supplierLedgerService.GetOrCreateBalanceAsync(ret.SupplierId, innerCt);
                var payableDeduction = Math.Min(ret.TotalReturnAmount, Math.Min(invoice.RemainingAmount, Math.Max(0m, balance.PayableBalance)));
                payableDeduction = decimal.Round(payableDeduction, 4, MidpointRounding.AwayFromZero);
                var refundReceivable = decimal.Round(ret.TotalReturnAmount - payableDeduction, 4, MidpointRounding.AwayFromZero);

                if (payableDeduction > 0m)
                    invoice.ApplyReturnPayableDeduction(payableDeduction);

                ret.MarkApproved(now, actor, payableDeduction, refundReceivable);

                var ledgerResult = await supplierLedgerService.PostLedgerEntryAsync(
                    ret.SupplierId,
                    SupplierTransactionType.PurchaseReturn,
                    ret.TotalReturnAmount,
                    payableDelta: -payableDeduction,
                    refundReceivableDelta: refundReceivable,
                    ret.Id,
                    ret.ReturnNumber,
                    isReversal: false,
                    $"Approved purchase return {ret.ReturnNumber} for invoice {invoice.InvoiceNumber}",
                    innerCt);

                if (ledgerResult.IsFailure)
                    throw new TransactionAbortException(ledgerResult.Error!);

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Approve",
                    nameof(PurchaseReturn),
                    ret.Id.ToString(),
                    new { Status = DocumentStatus.Draft },
                    new { Status = ret.Status, ret.TotalReturnAmount, ret.PayableDeductionAmount, ret.RefundReceivableAmount },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<PurchaseReturnDetailDto>.Failure(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<PurchaseReturnDetailDto>.Failure(
                "Concurrency.Conflict",
                "This purchase return, invoice, or supplier balance was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }

        return await GetByIdAsync(ret.Id, ct);
    }

    public async Task<Result<PurchaseReturnDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseReturnDetailDto>(Permissions.Purchasing.Cancel) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<PurchaseReturnDetailDto>.Failure("Purchasing.CancellationReasonRequired", "Cancellation reason is required.", ErrorType.Validation);

        var ret = await db.PurchaseReturns
            .Include(r => r.Lines)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (ret is null)
            return Result<PurchaseReturnDetailDto>.Failure("Purchasing.ReturnNotFound", "Purchase return not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(ret.WarehouseId))
            return currentUser.WarehouseForbidden<PurchaseReturnDetailDto>(ret.WarehouseId);

        if (ret.Status != DocumentStatus.Approved)
        {
            return Result<PurchaseReturnDetailDto>.Failure(
                "Purchasing.InvalidStatusTransition",
                $"Only Approved purchase returns can be cancelled via reversal. Current status is {ret.Status}.",
                ErrorType.Validation);
        }

        var invoice = await db.PurchaseInvoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == ret.PurchaseInvoiceId, ct);

        if (invoice is null)
            return Result<PurchaseReturnDetailDto>.Failure("Purchasing.InvoiceNotFound", "Original purchase invoice not found.", ErrorType.NotFound);

        db.SetOriginalRowVersion(ret, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        var invoiceLinesMap = invoice.Lines.ToDictionary(l => l.Id);

        try
        {
            foreach (var line in ret.Lines)
            {
                if (invoiceLinesMap.TryGetValue(line.PurchaseInvoiceLineId, out var invLine))
                    invLine.ReverseReturnedBaseQuantity(line.BaseQuantity);
            }

            if (ret.PayableDeductionAmount > 0m)
                invoice.ReverseReturnPayableDeduction(ret.PayableDeductionAmount);

            ret.MarkCancelled(now, actor, request.Reason);
        }
        catch (DomainException ex)
        {
            return Result<PurchaseReturnDetailDto>.Failure("Purchasing.InvalidState", ex.Message, ErrorType.Validation);
        }

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                var stockReverseResult = await stockMovementService.ReverseReferenceDocumentAsync(
                    StockReferenceType.SupplierReturn,
                    ret.Id,
                    request.Reason,
                    innerCt);

                if (stockReverseResult.IsFailure)
                    throw new TransactionAbortException(stockReverseResult.Error!);

                var ledgerReverseResult = await supplierLedgerService.PostLedgerEntryAsync(
                    ret.SupplierId,
                    SupplierTransactionType.ReturnReversal,
                    ret.TotalReturnAmount,
                    payableDelta: ret.PayableDeductionAmount,
                    refundReceivableDelta: -ret.RefundReceivableAmount,
                    ret.Id,
                    ret.ReturnNumber,
                    isReversal: true,
                    $"Cancellation of purchase return {ret.ReturnNumber}: {request.Reason.Trim()}",
                    innerCt);

                if (ledgerReverseResult.IsFailure)
                    throw new TransactionAbortException(ledgerReverseResult.Error!);

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Cancel",
                    nameof(PurchaseReturn),
                    ret.Id.ToString(),
                    new { Status = DocumentStatus.Approved },
                    new { Status = ret.Status, ret.CancellationReason },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<PurchaseReturnDetailDto>.Failure(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<PurchaseReturnDetailDto>.Failure(
                "Concurrency.Conflict",
                "This purchase return or supplier balance was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }

        return await GetByIdAsync(ret.Id, ct);
    }

    public Task<Result<ExportFileResponse>> ExportExcelAsync(PurchaseReturnFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Purchasing.Export) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var rows = await BuildFilteredQuery(request)
                .Take(MaxExportRows)
                .Select(r => new PurchaseReturnDto(
                    r.Id, r.ReturnNumber, r.ReturnDate, r.Status, r.PurchaseInvoiceId,
                    r.PurchaseInvoice.InvoiceNumber, r.SupplierId, r.Supplier.NameAr, r.Supplier.NameEn,
                    r.WarehouseId, r.Warehouse.NameAr, r.Warehouse.NameEn, r.Subtotal, r.TaxAmount,
                    r.TotalReturnAmount, r.PayableDeductionAmount, r.RefundReceivableAmount,
                    r.Reason, r.Notes, r.CreatedAtUtc, r.ApprovedBy, r.CancelledAtUtc, r.CancelledBy,
                    r.CancellationReason, r.RowVersion))
                .ToListAsync(ct);

            return Result<ExportFileResponse>.Success(excelExport.Export(
                isArabic ? "مرتجعات المشتريات" : "PurchaseReturns",
                "PurchaseReturns",
                rows,
                BuildExportColumns(isArabic)));
        }, ct);
    }

    public Task<Result<ExportFileResponse>> ExportPdfAsync(PurchaseReturnFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Purchasing.Export) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var rows = await BuildFilteredQuery(request)
                .Take(MaxExportRows)
                .Select(r => new PurchaseReturnDto(
                    r.Id, r.ReturnNumber, r.ReturnDate, r.Status, r.PurchaseInvoiceId,
                    r.PurchaseInvoice.InvoiceNumber, r.SupplierId, r.Supplier.NameAr, r.Supplier.NameEn,
                    r.WarehouseId, r.Warehouse.NameAr, r.Warehouse.NameEn, r.Subtotal, r.TaxAmount,
                    r.TotalReturnAmount, r.PayableDeductionAmount, r.RefundReceivableAmount,
                    r.Reason, r.Notes, r.CreatedAtUtc, r.ApprovedBy, r.CancelledAtUtc, r.CancelledBy,
                    r.CancellationReason, r.RowVersion))
                .ToListAsync(ct);

            return Result<ExportFileResponse>.Success(pdfExport.ExportTable(
                isArabic ? "تقرير مرتجعات المشتريات" : "Purchase Returns Report",
                "PurchaseReturns",
                isArabic,
                rows,
                BuildExportColumns(isArabic)));
        }, ct);
    }

    public async Task<Result<ExportFileResponse>> ExportDocumentPdfAsync(int id, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Purchasing.Export) is { } authError)
            return authError;

        var returnResult = await GetByIdAsync(id, ct);
        if (returnResult.IsFailure)
            return Result<ExportFileResponse>.Failure(returnResult.Error!);

        var doc = returnResult.Value!;
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);

        var companyHeader = new ReportExportHeader(
            Title: isArabic ? "إشعار مرتجع مشتريات" : "Purchase Return Debit Note",
            Subtitle: isArabic ? $"مرتبط بالفاتورة #{doc.OriginalInvoiceNumber}" : $"Referencing Invoice #{doc.OriginalInvoiceNumber}",
            CompanyName: isArabic ? runtime.CompanyNameAr : runtime.CompanyNameEn,
            CompanyLogo: !string.IsNullOrEmpty(runtime.LogoBase64) ? Convert.FromBase64String(runtime.LogoBase64) : null);

        var header = new DocumentHeaderInfo(
            DocumentTitle: isArabic ? "إشعار مرتجع مشتريات" : "Purchase Return Debit Note",
            DocumentNumber: doc.ReturnNumber,
            DocumentDate: doc.ReturnDate,
            StatusText: doc.Status.ToString(),
            WarehouseName: isArabic ? doc.WarehouseNameAr : doc.WarehouseNameEn,
            CounterpartyType: isArabic ? "بيانات المورد" : "Supplier Information",
            CounterpartyName: isArabic ? doc.SupplierNameAr : doc.SupplierNameEn,
            Notes: string.IsNullOrWhiteSpace(doc.Notes) ? doc.Reason : $"{doc.Reason} - {doc.Notes}");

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
            TaxRate: 0m,
            TaxAmount: doc.TaxAmount,
            ExpensesTotal: 0m,
            GrandTotal: doc.TotalReturnAmount,
            PaidAmount: doc.PayableDeductionAmount,
            RemainingAmount: doc.RefundReceivableAmount);

        var model = new DocumentPdfModel(companyHeader, header, lines, summary);
        return Result<ExportFileResponse>.Success(pdfExport.ExportDocumentPdf(model, isArabic));
    }

    private IQueryable<PurchaseReturn> BuildFilteredQuery(PurchaseReturnFilterRequest request)
    {
        var query = db.PurchaseReturns.AsNoTracking();

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowed = currentUser.AllowedWarehouseIds;
            query = query.Where(r => allowed.Contains(r.WarehouseId));
        }

        if (request.SupplierId.HasValue)
            query = query.Where(r => r.SupplierId == request.SupplierId.Value);

        if (request.PurchaseInvoiceId.HasValue)
            query = query.Where(r => r.PurchaseInvoiceId == request.PurchaseInvoiceId.Value);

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
                r.PurchaseInvoice.InvoiceNumber.Contains(term) ||
                r.Supplier.NameAr.Contains(term) ||
                r.Supplier.NameEn.Contains(term));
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
            if (await db.PurchaseReturns.AnyAsync(r => r.ReturnNumber == trimmed, ct))
                return Result<string>.Failure("Purchasing.DuplicateReturnNumber", $"Purchase return number '{trimmed}' already exists.", ErrorType.Conflict);
            return Result<string>.Success(trimmed);
        }

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var count = await db.PurchaseReturns.CountAsync(ct);

        for (var attempt = 1; attempt <= 25; attempt++)
        {
            var candidate = SettingsFormattingHelper.FormatDocumentNumber(
                runtime.PurchaseReturnPrefix,
                year,
                runtime.IncludeYearInDocumentNumber,
                count + attempt,
                runtime.DocumentSequenceDigits);

            if (!await db.PurchaseReturns.AnyAsync(r => r.ReturnNumber == candidate, ct))
                return Result<string>.Success(candidate);
        }

        return Result<string>.Failure("Purchasing.NumberGenerationFailed", "Unable to generate a unique purchase return number.", ErrorType.Conflict);
    }

    private static IReadOnlyList<ExportColumn<PurchaseReturnDto>> BuildExportColumns(bool isArabic) =>
    [
        new(isArabic ? "رقم المرتجع" : "Return #", x => x.ReturnNumber),
        new(isArabic ? "التاريخ" : "Date", x => x.ReturnDate.ToString("yyyy-MM-dd")),
        new(isArabic ? "الحالة" : "Status", x => x.Status.ToString()),
        new(isArabic ? "رقم الفاتورة" : "Invoice #", x => x.OriginalInvoiceNumber),
        new(isArabic ? "المورد" : "Supplier", x => isArabic ? x.SupplierNameAr : x.SupplierNameEn),
        new(isArabic ? "الإجمالي" : "Total Return", x => x.TotalReturnAmount),
        new(isArabic ? "خصم المستحق" : "Payable Deducted", x => x.PayableDeductionAmount),
        new(isArabic ? "مسترد مطلوب" : "Refund Receivable", x => x.RefundReceivableAmount),
        new(isArabic ? "السبب" : "Reason", x => x.Reason)
    ];

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}
