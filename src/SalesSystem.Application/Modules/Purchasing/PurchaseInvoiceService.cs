using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Inventory;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Purchasing;

namespace SalesSystem.Application.Modules.Purchasing;

public interface IPurchaseInvoiceService
{
    Task<Result<PurchaseInvoiceFinancialSummaryDto>> CalculateSummaryAsync(CalculatePurchaseInvoiceSummaryRequest request, CancellationToken ct = default);
    Task<Result<PagedResult<PurchaseInvoiceDto>>> GetPagedAsync(PurchaseInvoiceFilterRequest request, CancellationToken ct = default);
    Task<Result<PurchaseInvoiceDetailDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<PurchaseInvoiceDetailDto>> CreateAsync(CreatePurchaseInvoiceRequest request, CancellationToken ct = default);
    Task<Result<PurchaseInvoiceDetailDto>> UpdateAsync(int id, UpdatePurchaseInvoiceRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<PurchaseInvoiceDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default);
    Task<Result<PurchaseInvoiceDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(PurchaseInvoiceFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(PurchaseInvoiceFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportDocumentPdfAsync(int id, bool isArabic, CancellationToken ct = default);
}

public sealed class PurchaseInvoiceService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsAccessor settingsAccessor,
    IStockMovementService stockMovementService,
    ISupplierLedgerService supplierLedgerService,
    IFinancialPostingService financialPostingService,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<PurchaseInvoiceFilterRequest> filterValidator,
    IValidator<CreatePurchaseInvoiceRequest> createValidator,
    IValidator<UpdatePurchaseInvoiceRequest> updateValidator) : IPurchaseInvoiceService
{
    private const int MaxExportRows = 5000;

    public async Task<Result<PurchaseInvoiceFinancialSummaryDto>> CalculateSummaryAsync(CalculatePurchaseInvoiceSummaryRequest request, CancellationToken ct = default)
    {
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var effectiveTaxRate = decimal.Round(request.TaxRateOverride ?? runtime.EffectiveTaxRate, 2, MidpointRounding.AwayFromZero);

        decimal goodsSubtotal = 0m;
        decimal lineDiscounts = 0m;

        if (request.Lines is not null)
        {
            foreach (var l in request.Lines)
            {
                if (l.Quantity <= 0m || l.UnitPrice < 0m) continue;
                var gross = decimal.Round(l.Quantity * l.UnitPrice, 4, MidpointRounding.AwayFromZero);
                var discount = Math.Min(gross, Math.Max(0m, decimal.Round(l.DiscountAmount, 4, MidpointRounding.AwayFromZero)));

                lineDiscounts += discount;
                goodsSubtotal += decimal.Round(gross - discount, 4, MidpointRounding.AwayFromZero);
            }
        }

        goodsSubtotal = decimal.Round(goodsSubtotal, 4, MidpointRounding.AwayFromZero);
        lineDiscounts = decimal.Round(lineDiscounts, 4, MidpointRounding.AwayFromZero);

        var headerDiscountAmount = Math.Min(goodsSubtotal, Math.Max(0m, decimal.Round(request.HeaderDiscountAmount, 4, MidpointRounding.AwayFromZero)));
        var totalDiscount = decimal.Round(lineDiscounts + headerDiscountAmount, 4, MidpointRounding.AwayFromZero);
        var netGoodsTotal = decimal.Round(goodsSubtotal - headerDiscountAmount, 4, MidpointRounding.AwayFromZero);

        decimal totalExpenses = 0m;
        decimal eligibleInventoryExpenses = 0m;
        if (request.Expenses is not null)
        {
            foreach (var e in request.Expenses)
            {
                if (e.Amount > 0m)
                {
                    var amt = decimal.Round(e.Amount, 4, MidpointRounding.AwayFromZero);
                    totalExpenses += amt;
                    if (e.IncludeInInventoryCost)
                        eligibleInventoryExpenses += amt;
                }
            }
        }
        totalExpenses = decimal.Round(totalExpenses, 4, MidpointRounding.AwayFromZero);
        eligibleInventoryExpenses = decimal.Round(eligibleInventoryExpenses, 4, MidpointRounding.AwayFromZero);

        var taxAmount = decimal.Round(netGoodsTotal * (effectiveTaxRate / 100m), 4, MidpointRounding.AwayFromZero);
        var grandTotal = decimal.Round(netGoodsTotal + taxAmount, 4, MidpointRounding.AwayFromZero);

        decimal paidAmount;
        decimal remainingAmount;
        switch (request.PaymentType)
        {
            case PurchasePaymentType.Cash:
                paidAmount = grandTotal;
                remainingAmount = 0m;
                break;
            case PurchasePaymentType.Credit:
                paidAmount = 0m;
                remainingAmount = grandTotal;
                break;
            case PurchasePaymentType.Partial:
                paidAmount = Math.Clamp(decimal.Round(request.PaidAmount, 4, MidpointRounding.AwayFromZero), 0m, grandTotal);
                remainingAmount = decimal.Round(grandTotal - paidAmount, 4, MidpointRounding.AwayFromZero);
                break;
            default:
                paidAmount = 0m;
                remainingAmount = grandTotal;
                break;
        }

        return Result<PurchaseInvoiceFinancialSummaryDto>.Success(new PurchaseInvoiceFinancialSummaryDto(
            goodsSubtotal,
            lineDiscounts,
            headerDiscountAmount,
            totalDiscount,
            netGoodsTotal,
            totalExpenses,
            eligibleInventoryExpenses,
            effectiveTaxRate,
            taxAmount,
            grandTotal,
            paidAmount,
            remainingAmount));
    }

    public Task<Result<PagedResult<PurchaseInvoiceDto>>> GetPagedAsync(PurchaseInvoiceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<PurchaseInvoiceDto>>(Permissions.Purchasing.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = BuildFilteredQuery(request);
            var projected = query.Select(i => new PurchaseInvoiceDto(
                i.Id,
                i.InvoiceNumber,
                i.InvoiceDate,
                i.Status,
                i.SupplierId,
                i.Supplier.Code,
                i.Supplier.NameAr,
                i.Supplier.NameEn,
                i.WarehouseId,
                i.Warehouse.NameAr,
                i.Warehouse.NameEn,
                i.PaymentType,
                i.GoodsSubtotal,
                i.HeaderDiscountAmount,
                i.NetGoodsTotal,
                i.TotalExpenses,
                i.EligibleInventoryExpenses,
                i.TaxRate,
                i.TaxAmount,
                i.GrandTotal,
                i.PaidAmount,
                i.RemainingAmount,
                i.Lines.Count,
                i.CreatedAtUtc,
                i.CreatedBy,
                i.ApprovedAtUtc,
                i.ApprovedBy,
                i.CancelledAtUtc,
                i.CancelledBy,
                i.CancellationReason,
                i.RowVersion));

            var page = await projected.ToPagedResultAsync(request, ct);
            return Result<PagedResult<PurchaseInvoiceDto>>.Success(page);
        }, ct);
    }

    public async Task<Result<PurchaseInvoiceDetailDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseInvoiceDetailDto>(Permissions.Purchasing.View) is { } authError)
            return authError;

        var dto = await db.PurchaseInvoices
            .AsNoTracking()
            .Where(i => i.Id == id)
            .Select(i => new PurchaseInvoiceDetailDto(
                i.Id,
                i.InvoiceNumber,
                i.InvoiceDate,
                i.Status,
                i.SupplierId,
                i.Supplier.Code,
                i.Supplier.NameAr,
                i.Supplier.NameEn,
                i.WarehouseId,
                i.Warehouse.NameAr,
                i.Warehouse.NameEn,
                i.PaymentType,
                i.GoodsSubtotal,
                i.HeaderDiscountAmount,
                i.NetGoodsTotal,
                i.TotalExpenses,
                i.EligibleInventoryExpenses,
                i.TaxRate,
                i.TaxAmount,
                i.GrandTotal,
                i.PaidAmount,
                i.RemainingAmount,
                i.PaymentMethod,
                i.PaymentAccountType,
                i.BankAccountName,
                i.PaymentReference,
                i.Notes,
                i.CreatedAtUtc,
                i.CreatedBy,
                i.ApprovedAtUtc,
                i.ApprovedBy,
                i.CancelledAtUtc,
                i.CancelledBy,
                i.CancellationReason,
                i.RowVersion,
                i.Lines.OrderBy(l => l.Id).Select(l => new PurchaseInvoiceLineDto(
                    l.Id,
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
                    l.ReturnedBaseQuantity,
                    l.BaseQuantity - l.ReturnedBaseQuantity,
                    l.UnitPrice,
                    l.DiscountAmount,
                    l.LineNetAmount,
                    l.AllocatedExpenseAmount,
                    l.LandedBaseUnitCost,
                    l.Notes)).ToList(),
                i.Expenses.OrderBy(e => e.Id).Select(e => new PurchaseInvoiceExpenseDto(
                    e.Id,
                    e.ExpenseType,
                    e.Description,
                    e.Amount,
                    e.IncludeInInventoryCost)).ToList(),
                i.BankAccountId))
            .FirstOrDefaultAsync(ct);

        if (dto is null)
            return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.InvoiceNotFound", "Purchase invoice not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(dto.WarehouseId))
            return currentUser.WarehouseForbidden<PurchaseInvoiceDetailDto>(dto.WarehouseId);

        return Result<PurchaseInvoiceDetailDto>.Success(dto);
    }

    public Task<Result<PurchaseInvoiceDetailDto>> CreateAsync(CreatePurchaseInvoiceRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseInvoiceDetailDto>(Permissions.Purchasing.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (!currentUser.CanAccessWarehouse(request.WarehouseId))
                return currentUser.WarehouseForbidden<PurchaseInvoiceDetailDto>(request.WarehouseId);

            var headerCheck = await ValidateHeaderAsync(request.SupplierId, request.WarehouseId, ct);
            if (headerCheck.IsFailure)
                return Result<PurchaseInvoiceDetailDto>.Failure(headerCheck.Error!);

            var numberResult = await ResolveInvoiceNumberAsync(request.InvoiceNumber, request.InvoiceDate.Year, ct);
            if (numberResult.IsFailure)
                return Result<PurchaseInvoiceDetailDto>.Failure(numberResult.Error!);

            var preparedLines = await PrepareLinesAsync(request.Lines, ct);
            if (preparedLines.IsFailure)
                return Result<PurchaseInvoiceDetailDto>.Failure(preparedLines.Error!);

            var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
            var taxRate = request.TaxRateOverride ?? runtime.EffectiveTaxRate;

            var invoice = new PurchaseInvoice
            {
                InvoiceNumber = numberResult.Value!,
                InvoiceDate = request.InvoiceDate,
                Status = DocumentStatus.Draft,
                SupplierId = request.SupplierId,
                WarehouseId = request.WarehouseId,
                HeaderDiscountAmount = decimal.Round(request.HeaderDiscountAmount, 4, MidpointRounding.AwayFromZero),
                TaxRate = decimal.Round(taxRate, 2, MidpointRounding.AwayFromZero),
                PaymentType = request.PaymentType,
                PaidAmount = decimal.Round(request.PaidAmount, 4, MidpointRounding.AwayFromZero),
                PaymentMethod = request.PaymentType == PurchasePaymentType.Credit ? null : request.PaymentMethod,
                PaymentAccountType = request.PaymentType == PurchasePaymentType.Credit ? null : request.PaymentAccountType,
                BankAccountId = request.PaymentType == PurchasePaymentType.Credit || request.PaymentAccountType != PaymentAccountType.BankAccount
                    ? null
                    : request.BankAccountId,
                BankAccountName = request.PaymentType == PurchasePaymentType.Credit || request.PaymentAccountType != PaymentAccountType.BankAccount
                    ? null
                    : request.BankAccountName?.Trim(),
                PaymentReference = request.PaymentType == PurchasePaymentType.Credit || string.IsNullOrWhiteSpace(request.PaymentReference)
                    ? null
                    : request.PaymentReference.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                Lines = preparedLines.Value!,
                Expenses = request.Expenses.Select(e => new PurchaseInvoiceExpense
                {
                    ExpenseType = e.ExpenseType,
                    Description = e.Description.Trim(),
                    Amount = decimal.Round(e.Amount, 4, MidpointRounding.AwayFromZero),
                    IncludeInInventoryCost = e.IncludeInInventoryCost
                }).ToList()
            };

            try
            {
                invoice.RecalculateTotals();
            }
            catch (DomainException ex)
            {
                return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.CalculationError", ex.Message, ErrorType.Validation);
            }

            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                db.PurchaseInvoices.Add(invoice);
                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Create",
                    nameof(PurchaseInvoice),
                    invoice.Id.ToString(),
                    null,
                    new { invoice.InvoiceNumber, invoice.SupplierId, invoice.WarehouseId, invoice.GrandTotal, invoice.PaymentType },
                    innerCt);
            }, ct);

            return await GetByIdAsync(invoice.Id, ct);
        }, ct);
    }

    public Task<Result<PurchaseInvoiceDetailDto>> UpdateAsync(int id, UpdatePurchaseInvoiceRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseInvoiceDetailDto>(Permissions.Purchasing.Update) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (!currentUser.CanAccessWarehouse(request.WarehouseId))
                return currentUser.WarehouseForbidden<PurchaseInvoiceDetailDto>(request.WarehouseId);

            var invoice = await db.PurchaseInvoices
                .Include(i => i.Lines)
                .Include(i => i.Expenses)
                .FirstOrDefaultAsync(i => i.Id == id, ct);

            if (invoice is null)
                return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.InvoiceNotFound", "Purchase invoice not found.", ErrorType.NotFound);

            if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
                return currentUser.WarehouseForbidden<PurchaseInvoiceDetailDto>(invoice.WarehouseId);

            if (invoice.Status != DocumentStatus.Draft)
            {
                return Result<PurchaseInvoiceDetailDto>.Failure(
                    "Purchasing.InvoiceImmutable",
                    $"Purchase invoice '{invoice.InvoiceNumber}' is {invoice.Status} and cannot be modified.",
                    ErrorType.Validation);
            }

            var headerCheck = await ValidateHeaderAsync(request.SupplierId, request.WarehouseId, ct);
            if (headerCheck.IsFailure)
                return Result<PurchaseInvoiceDetailDto>.Failure(headerCheck.Error!);

            var preparedLines = await PrepareLinesAsync(request.Lines, ct);
            if (preparedLines.IsFailure)
                return Result<PurchaseInvoiceDetailDto>.Failure(preparedLines.Error!);

            var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
            var taxRate = request.TaxRateOverride ?? runtime.EffectiveTaxRate;

            db.SetOriginalRowVersion(invoice, request.RowVersion);
            db.PurchaseInvoiceLines.RemoveRange(invoice.Lines);
            db.PurchaseInvoiceExpenses.RemoveRange(invoice.Expenses);

            invoice.SupplierId = request.SupplierId;
            invoice.InvoiceDate = request.InvoiceDate;
            invoice.WarehouseId = request.WarehouseId;
            invoice.HeaderDiscountAmount = decimal.Round(request.HeaderDiscountAmount, 4, MidpointRounding.AwayFromZero);
            invoice.TaxRate = decimal.Round(taxRate, 2, MidpointRounding.AwayFromZero);
            invoice.PaymentType = request.PaymentType;
            invoice.PaidAmount = decimal.Round(request.PaidAmount, 4, MidpointRounding.AwayFromZero);
            invoice.PaymentMethod = request.PaymentType == PurchasePaymentType.Credit ? null : request.PaymentMethod;
            invoice.PaymentAccountType = request.PaymentType == PurchasePaymentType.Credit ? null : request.PaymentAccountType;
            invoice.BankAccountId = request.PaymentType == PurchasePaymentType.Credit || request.PaymentAccountType != PaymentAccountType.BankAccount
                ? null
                : request.BankAccountId;
            invoice.BankAccountName = request.PaymentType == PurchasePaymentType.Credit || request.PaymentAccountType != PaymentAccountType.BankAccount
                ? null
                : request.BankAccountName?.Trim();
            invoice.PaymentReference = request.PaymentType == PurchasePaymentType.Credit || string.IsNullOrWhiteSpace(request.PaymentReference)
                ? null
                : request.PaymentReference.Trim();
            invoice.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
            invoice.Lines = preparedLines.Value!;
            invoice.Expenses = request.Expenses.Select(e => new PurchaseInvoiceExpense
            {
                ExpenseType = e.ExpenseType,
                Description = e.Description.Trim(),
                Amount = decimal.Round(e.Amount, 4, MidpointRounding.AwayFromZero),
                IncludeInInventoryCost = e.IncludeInInventoryCost
            }).ToList();

            try
            {
                invoice.RecalculateTotals();
            }
            catch (DomainException ex)
            {
                return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.CalculationError", ex.Message, ErrorType.Validation);
            }

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    await db.SaveChangesAsync(innerCt);
                    await auditLogger.LogAsync(
                        "Update",
                        nameof(PurchaseInvoice),
                        invoice.Id.ToString(),
                        null,
                        new { invoice.InvoiceNumber, invoice.GrandTotal, invoice.PaymentType },
                        innerCt);
                }, ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<PurchaseInvoiceDetailDto>.Failure(
                    "Concurrency.Conflict",
                    "This purchase invoice was modified by another user. Please reload and try again.",
                    ErrorType.Conflict);
            }

            return await GetByIdAsync(invoice.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Purchasing.Delete) is { } authError)
            return authError;

        var invoice = await db.PurchaseInvoices.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (invoice is null)
            return Result.Failure("Purchasing.InvoiceNotFound", "Purchase invoice not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
            return Result.Failure("Auth.WarehouseForbidden", $"Access to warehouse {invoice.WarehouseId} is forbidden.", ErrorType.Forbidden);

        if (invoice.Status != DocumentStatus.Draft)
        {
            return Result.Failure(
                "Purchasing.InvoiceImmutable",
                $"Purchase invoice '{invoice.InvoiceNumber}' is {invoice.Status} and cannot be deleted. Cancel via reversal instead.",
                ErrorType.Validation);
        }

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.PurchaseInvoices.Remove(invoice);
            await db.SaveChangesAsync(innerCt);
            await auditLogger.LogAsync("Delete", nameof(PurchaseInvoice), id.ToString(), new { invoice.InvoiceNumber }, null, innerCt);
        }, ct);

        return Result.Success();
    }

    public async Task<Result<PurchaseInvoiceDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseInvoiceDetailDto>(Permissions.Purchasing.Approve) is { } authError)
            return authError;

        var invoice = await db.PurchaseInvoices
            .Include(i => i.Supplier)
            .Include(i => i.Lines)
            .Include(i => i.Expenses)
            .FirstOrDefaultAsync(i => i.Id == id, ct);

        if (invoice is null)
            return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.InvoiceNotFound", "Purchase invoice not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
            return currentUser.WarehouseForbidden<PurchaseInvoiceDetailDto>(invoice.WarehouseId);

        if (invoice.Status != DocumentStatus.Draft)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure(
                "Purchasing.InvalidStatusTransition",
                $"Purchase invoice '{invoice.InvoiceNumber}' is {invoice.Status} and cannot be approved.",
                ErrorType.Validation);
        }

        var headerCheck = await ValidateHeaderAsync(invoice.SupplierId, invoice.WarehouseId, ct);
        if (headerCheck.IsFailure)
            return Result<PurchaseInvoiceDetailDto>.Failure(headerCheck.Error!);

        db.SetOriginalRowVersion(invoice, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        try
        {
            invoice.RecalculateTotals();
            invoice.MarkApproved(now, actor);
        }
        catch (DomainException ex)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.InvalidState", ex.Message, ErrorType.Validation);
        }

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                await db.SaveChangesAsync(innerCt);

                foreach (var line in invoice.Lines)
                {
                    var inboundResult = await stockMovementService.PostInboundAsync(new StockMovementPostingRequest(
                        invoice.WarehouseId,
                        line.ProductId,
                        line.ProductBatchId,
                        line.UnitId,
                        line.Quantity,
                        line.BaseQuantity,
                        line.LandedBaseUnitCost,
                        StockStatus.Available,
                        StockReferenceType.PurchaseInvoice,
                        invoice.Id,
                        line.Id,
                        invoice.InvoiceNumber,
                        line.Notes), innerCt);

                    if (inboundResult.IsFailure)
                        throw new TransactionAbortException(inboundResult.Error!);
                }

                // Supplier Balance:
                // Increase supplier payable by unpaid amount only (RemainingAmount = GrandTotal - PaidAmount).
                // Fully paid purchase (RemainingAmount == 0) creates 0 balance delta.
                var payableDelta = invoice.RemainingAmount;

                var payableResult = await supplierLedgerService.PostLedgerEntryAsync(
                    invoice.SupplierId,
                    SupplierTransactionType.PurchaseInvoice,
                    invoice.GrandTotal,
                    payableDelta: payableDelta,
                    refundReceivableDelta: 0m,
                    invoice.Id,
                    invoice.InvoiceNumber,
                    isReversal: false,
                    invoice.RemainingAmount > 0m
                        ? $"Approved purchase invoice {invoice.InvoiceNumber} (Total: {invoice.GrandTotal:N2}, Paid: {invoice.PaidAmount:N2}, Remaining: {invoice.RemainingAmount:N2})"
                        : $"Approved purchase invoice {invoice.InvoiceNumber} (Fully Paid: {invoice.GrandTotal:N2})",
                    innerCt);

                if (payableResult.IsFailure)
                    throw new TransactionAbortException(payableResult.Error!);

                // Treasury / Bank:
                // Record paid amount as an outgoing supplier payment from selected Cash Treasury or Bank Account.
                // Do not create financial transaction when paid amount is zero.
                // Link financial transaction directly to original Purchase Invoice.
                if (invoice.PaidAmount > 0m)
                {
                    var autoPaymentNumber = await GenerateAutoPaymentNumberAsync(runtime, invoice.InvoiceDate.Year, innerCt);
                    var autoPayment = new SupplierPayment
                    {
                        PaymentNumber = autoPaymentNumber,
                        PaymentDate = invoice.InvoiceDate,
                        Status = DocumentStatus.Approved,
                        SupplierId = invoice.SupplierId,
                        PurchaseInvoiceId = invoice.Id,
                        Amount = invoice.PaidAmount,
                        PaymentMethod = invoice.PaymentMethod ?? Contracts.Enums.PaymentMethod.Cash,
                        AccountType = invoice.PaymentAccountType ?? PaymentAccountType.MainCashTreasury,
                        BankAccountId = invoice.BankAccountId,
                        BankAccountName = invoice.BankAccountName,
                        ReferenceNumber = invoice.PaymentReference ?? invoice.InvoiceNumber,
                        Notes = $"Auto-generated from purchase invoice {invoice.InvoiceNumber}",
                        IsAutoGeneratedFromInvoice = true,
                        ApprovedAtUtc = now,
                        ApprovedBy = actor
                    };

                    db.SupplierPayments.Add(autoPayment);
                    await db.SaveChangesAsync(innerCt);

                    var financialResult = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                        invoice.InvoiceDate,
                        FinancialTransactionType.SupplierPayment,
                        FinancialTransactionDirection.Outflow,
                        invoice.PaymentAccountType ?? PaymentAccountType.MainCashTreasury,
                        invoice.BankAccountId,
                        invoice.BankAccountName,
                        invoice.PaymentMethod ?? Contracts.Enums.PaymentMethod.Cash,
                        invoice.PaidAmount,
                        "Supplier",
                        invoice.SupplierId,
                        invoice.Supplier.NameAr,
                        invoice.Supplier.NameEn,
                        nameof(PurchaseInvoice),
                        invoice.Id,
                        invoice.InvoiceNumber,
                        IsReversal: false,
                        $"Paid on purchase invoice {invoice.InvoiceNumber}"), innerCt);

                    if (financialResult.IsFailure)
                        throw new TransactionAbortException(financialResult.Error!);
                }

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Approve",
                    nameof(PurchaseInvoice),
                    invoice.Id.ToString(),
                    new { Status = DocumentStatus.Draft },
                    new { Status = invoice.Status, invoice.InvoiceNumber, invoice.GrandTotal, invoice.PaidAmount },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure(
                "Concurrency.Conflict",
                "This purchase invoice or supplier balance was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }

        return await GetByIdAsync(invoice.Id, ct);
    }

    public async Task<Result<PurchaseInvoiceDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchaseInvoiceDetailDto>(Permissions.Purchasing.Cancel) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.CancellationReasonRequired", "Cancellation reason is required.", ErrorType.Validation);

        var invoice = await db.PurchaseInvoices
            .Include(i => i.Supplier)
            .FirstOrDefaultAsync(i => i.Id == id, ct);

        if (invoice is null)
            return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.InvoiceNotFound", "Purchase invoice not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
            return currentUser.WarehouseForbidden<PurchaseInvoiceDetailDto>(invoice.WarehouseId);

        if (invoice.Status != DocumentStatus.Approved)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure(
                "Purchasing.InvalidStatusTransition",
                $"Only Approved purchase invoices can be cancelled via reversal. Current status is {invoice.Status}.",
                ErrorType.Validation);
        }

        var hasActiveReturns = await db.PurchaseReturns.AnyAsync(r =>
            r.PurchaseInvoiceId == invoice.Id && r.Status != DocumentStatus.Cancelled, ct);

        if (hasActiveReturns)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure(
                "Purchasing.HasActiveReturns",
                "Cannot cancel a purchase invoice that has existing purchase returns. Cancel or delete those returns first.",
                ErrorType.Validation);
        }

        var hasStandalonePayments = await db.SupplierPayments.AnyAsync(p =>
            p.PurchaseInvoiceId == invoice.Id &&
            !p.IsAutoGeneratedFromInvoice &&
            p.Status != DocumentStatus.Cancelled, ct);

        if (hasStandalonePayments)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure(
                "Purchasing.HasLinkedPayments",
                "Cannot cancel a purchase invoice that has active standalone supplier payments. Cancel or delete those payments first.",
                ErrorType.Validation);
        }

        db.SetOriginalRowVersion(invoice, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        try
        {
            invoice.MarkCancelled(now, actor, request.Reason);
        }
        catch (DomainException ex)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure("Purchasing.InvalidState", ex.Message, ErrorType.Validation);
        }

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                var stockReverseResult = await stockMovementService.ReverseReferenceDocumentAsync(
                    StockReferenceType.PurchaseInvoice,
                    invoice.Id,
                    request.Reason,
                    innerCt);

                if (stockReverseResult.IsFailure)
                    throw new TransactionAbortException(stockReverseResult.Error!);

                // Reversal of Supplier Balance:
                // Reduce supplier payable by the exact unpaid amount that was added on approval (RemainingAmount).
                var reversePayableDelta = -invoice.RemainingAmount;

                var invoiceReverseResult = await supplierLedgerService.PostLedgerEntryAsync(
                    invoice.SupplierId,
                    SupplierTransactionType.InvoiceReversal,
                    invoice.GrandTotal,
                    payableDelta: reversePayableDelta,
                    refundReceivableDelta: 0m,
                    invoice.Id,
                    invoice.InvoiceNumber,
                    isReversal: true,
                    $"Cancellation of purchase invoice {invoice.InvoiceNumber}: {request.Reason.Trim()}",
                    innerCt);

                if (invoiceReverseResult.IsFailure)
                    throw new TransactionAbortException(invoiceReverseResult.Error!);

                // Reversal of AutoPayment & Treasury / Bank:
                if (invoice.PaidAmount > 0m)
                {
                    var autoPayment = await db.SupplierPayments.FirstOrDefaultAsync(p =>
                        p.PurchaseInvoiceId == invoice.Id &&
                        p.IsAutoGeneratedFromInvoice &&
                        p.Status == DocumentStatus.Approved, innerCt);

                    if (autoPayment is not null)
                    {
                        autoPayment.MarkCancelled(now, actor, $"Reversed via cancellation of invoice {invoice.InvoiceNumber}: {request.Reason.Trim()}");
                    }

                    var finReverseResult = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                        DateOnly.FromDateTime(now.UtcDateTime),
                        FinancialTransactionType.SupplierPayment,
                        FinancialTransactionDirection.Inflow,
                        invoice.PaymentAccountType ?? PaymentAccountType.MainCashTreasury,
                        invoice.BankAccountId,
                        invoice.BankAccountName,
                        invoice.PaymentMethod ?? Contracts.Enums.PaymentMethod.Cash,
                        invoice.PaidAmount,
                        "Supplier",
                        invoice.SupplierId,
                        invoice.Supplier.NameAr,
                        invoice.Supplier.NameEn,
                        nameof(PurchaseInvoice),
                        invoice.Id,
                        invoice.InvoiceNumber,
                        IsReversal: true,
                        $"Payment reversal for cancelled purchase invoice {invoice.InvoiceNumber}: {request.Reason.Trim()}"), innerCt);

                    if (finReverseResult.IsFailure)
                        throw new TransactionAbortException(finReverseResult.Error!);
                }

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Cancel",
                    nameof(PurchaseInvoice),
                    invoice.Id.ToString(),
                    new { Status = DocumentStatus.Approved },
                    new { Status = invoice.Status, invoice.CancellationReason },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<PurchaseInvoiceDetailDto>.Failure(
                "Concurrency.Conflict",
                "This purchase invoice or supplier balance was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }

        return await GetByIdAsync(invoice.Id, ct);
    }

    public Task<Result<ExportFileResponse>> ExportExcelAsync(PurchaseInvoiceFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Purchasing.Export) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var rows = await BuildFilteredQuery(request)
                .Take(MaxExportRows)
                .Select(i => new PurchaseInvoiceDto(
                    i.Id, i.InvoiceNumber, i.InvoiceDate, i.Status, i.SupplierId,
                    i.Supplier.Code, i.Supplier.NameAr, i.Supplier.NameEn,
                    i.WarehouseId, i.Warehouse.NameAr, i.Warehouse.NameEn,
                    i.PaymentType, i.GoodsSubtotal, i.HeaderDiscountAmount, i.NetGoodsTotal,
                    i.TotalExpenses, i.EligibleInventoryExpenses, i.TaxRate, i.TaxAmount,
                    i.GrandTotal, i.PaidAmount, i.RemainingAmount, i.Lines.Count,
                    i.CreatedAtUtc, i.CreatedBy, i.ApprovedAtUtc, i.ApprovedBy,
                    i.CancelledAtUtc, i.CancelledBy, i.CancellationReason, i.RowVersion))
                .ToListAsync(ct);

            var columns = BuildExportColumns(isArabic);
            return Result<ExportFileResponse>.Success(excelExport.Export(
                isArabic ? "فواتير المشتريات" : "PurchaseInvoices",
                "PurchaseInvoices",
                rows,
                columns));
        }, ct);
    }

    public Task<Result<ExportFileResponse>> ExportPdfAsync(PurchaseInvoiceFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Purchasing.Export) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var rows = await BuildFilteredQuery(request)
                .Take(MaxExportRows)
                .Select(i => new PurchaseInvoiceDto(
                    i.Id, i.InvoiceNumber, i.InvoiceDate, i.Status, i.SupplierId,
                    i.Supplier.Code, i.Supplier.NameAr, i.Supplier.NameEn,
                    i.WarehouseId, i.Warehouse.NameAr, i.Warehouse.NameEn,
                    i.PaymentType, i.GoodsSubtotal, i.HeaderDiscountAmount, i.NetGoodsTotal,
                    i.TotalExpenses, i.EligibleInventoryExpenses, i.TaxRate, i.TaxAmount,
                    i.GrandTotal, i.PaidAmount, i.RemainingAmount, i.Lines.Count,
                    i.CreatedAtUtc, i.CreatedBy, i.ApprovedAtUtc, i.ApprovedBy,
                    i.CancelledAtUtc, i.CancelledBy, i.CancellationReason, i.RowVersion))
                .ToListAsync(ct);

            var columns = BuildExportColumns(isArabic);
            return Result<ExportFileResponse>.Success(pdfExport.ExportTable(
                isArabic ? "تقرير فواتير المشتريات" : "Purchase Invoices Report",
                "PurchaseInvoices",
                isArabic,
                rows,
                columns));
        }, ct);
    }

    public async Task<Result<ExportFileResponse>> ExportDocumentPdfAsync(int id, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Purchasing.Export) is { } authError)
            return authError;

        var invoiceResult = await GetByIdAsync(id, ct);
        if (invoiceResult.IsFailure)
            return Result<ExportFileResponse>.Failure(invoiceResult.Error!);

        var doc = invoiceResult.Value!;
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);

        var companyHeader = new ReportExportHeader(
            Title: isArabic ? "فاتورة مشتريات" : "Purchase Invoice",
            Subtitle: isArabic ? "نسخة معتمدة من نظام إدارة المشتريات" : "Official System Purchase Invoice",
            CompanyName: isArabic ? runtime.CompanyNameAr : runtime.CompanyNameEn,
            CompanyLogo: !string.IsNullOrEmpty(runtime.LogoBase64) ? Convert.FromBase64String(runtime.LogoBase64) : null);

        var header = new DocumentHeaderInfo(
            DocumentTitle: isArabic ? "فاتورة مشتريات" : "Purchase Invoice",
            DocumentNumber: doc.InvoiceNumber,
            DocumentDate: doc.InvoiceDate,
            StatusText: doc.Status.ToString(),
            WarehouseName: isArabic ? doc.WarehouseNameAr : doc.WarehouseNameEn,
            CounterpartyType: isArabic ? "بيانات المورد" : "Supplier Information",
            CounterpartyName: isArabic ? doc.SupplierNameAr : doc.SupplierNameEn,
            CounterpartyCode: doc.SupplierCode,
            PaymentType: doc.PaymentType.ToString(),
            PaymentReference: doc.PaymentReference,
            Notes: doc.Notes);

        var lines = doc.Lines.Select((l, idx) => new DocumentLineItem(
            LineNumber: idx + 1,
            ItemCode: l.ProductCode,
            ItemName: isArabic ? l.ProductNameAr : l.ProductNameEn,
            UnitName: isArabic ? l.UnitNameAr : l.UnitNameEn,
            Quantity: l.Quantity,
            UnitPrice: l.UnitPrice,
            DiscountAmount: l.DiscountAmount,
            TotalAmount: l.LineNetAmount,
            BatchNumber: l.BatchNumber)).ToList();

        var summary = new DocumentFinancialSummary(
            Subtotal: doc.GoodsSubtotal,
            DiscountTotal: doc.HeaderDiscountAmount + doc.Lines.Sum(l => l.DiscountAmount),
            NetTotal: doc.NetGoodsTotal,
            TaxRate: doc.TaxRate,
            TaxAmount: doc.TaxAmount,
            ExpensesTotal: doc.TotalExpenses,
            GrandTotal: doc.GrandTotal,
            PaidAmount: doc.PaidAmount,
            RemainingAmount: doc.RemainingAmount);

        var model = new DocumentPdfModel(companyHeader, header, lines, summary);
        return Result<ExportFileResponse>.Success(pdfExport.ExportDocumentPdf(model, isArabic));
    }

    private IQueryable<PurchaseInvoice> BuildFilteredQuery(PurchaseInvoiceFilterRequest request)
    {
        var query = db.PurchaseInvoices.AsNoTracking();

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowed = currentUser.AllowedWarehouseIds;
            query = query.Where(i => allowed.Contains(i.WarehouseId));
        }

        if (request.SupplierId.HasValue)
            query = query.Where(i => i.SupplierId == request.SupplierId.Value);

        if (request.Status.HasValue)
            query = query.Where(i => i.Status == request.Status.Value);

        if (request.PaymentType.HasValue)
            query = query.Where(i => i.PaymentType == request.PaymentType.Value);

        if (request.OpenRemainingOnly)
            query = query.Where(i => i.Status == DocumentStatus.Approved && i.RemainingAmount > 0m);

        if (request.FromDate.HasValue)
            query = query.Where(i => i.InvoiceDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(i => i.InvoiceDate <= request.ToDate.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(i =>
                i.InvoiceNumber.Contains(term) ||
                i.Supplier.Code.Contains(term) ||
                i.Supplier.NameAr.Contains(term) ||
                i.Supplier.NameEn.Contains(term));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("grandtotal", true) => query.OrderByDescending(i => i.GrandTotal).ThenByDescending(i => i.Id),
            ("grandtotal", false) => query.OrderBy(i => i.GrandTotal).ThenBy(i => i.Id),
            ("date", false) => query.OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id),
            _ => query.OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id)
        };
    }

    private async Task<Result> ValidateHeaderAsync(int supplierId, int warehouseId, CancellationToken ct)
    {
        var supplierExists = await db.Suppliers.AnyAsync(s => s.Id == supplierId && s.IsActive, ct);
        if (!supplierExists)
            return Result.Failure("Purchasing.InvalidSupplier", $"Supplier {supplierId} was not found or is inactive.", ErrorType.Validation);

        var warehouse = await db.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == warehouseId && w.IsActive)
            .Select(w => new { w.Id, w.Type, w.NameEn })
            .FirstOrDefaultAsync(ct);

        if (warehouse is null)
            return Result.Failure("Purchasing.InvalidWarehouse", $"Warehouse {warehouseId} was not found or is inactive.", ErrorType.Validation);

        if (warehouse.Type != WarehouseType.Main)
        {
            return Result.Failure(
                "Purchasing.MainWarehouseOnly",
                $"Purchase invoices must receive into the Main Warehouse. Warehouse '{warehouse.NameEn}' is a {warehouse.Type}.",
                ErrorType.Validation);
        }

        return Result.Success();
    }

    private async Task<Result<List<PurchaseInvoiceLine>>> PrepareLinesAsync(
        IReadOnlyList<PurchaseInvoiceLineRequest> lineRequests,
        CancellationToken ct)
    {
        var productIds = lineRequests.Select(l => l.ProductId).Distinct().ToArray();
        var products = await db.Products
            .AsNoTracking()
            .Include(p => p.ProductUnits)
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        var batchIds = lineRequests.Where(l => l.ProductBatchId.HasValue).Select(l => l.ProductBatchId!.Value).Distinct().ToArray();
        var batches = batchIds.Length == 0
            ? new Dictionary<int, (int ProductId, bool IsActive)>()
            : await db.ProductBatches
                .AsNoTracking()
                .Where(b => batchIds.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id, b => (b.ProductId, b.IsActive), ct);

        var prepared = new List<PurchaseInvoiceLine>(lineRequests.Count);
        foreach (var req in lineRequests)
        {
            if (!products.TryGetValue(req.ProductId, out var product) || !product.IsActive)
                return Result<List<PurchaseInvoiceLine>>.Failure("Purchasing.InvalidProduct", $"Product {req.ProductId} was not found or is inactive.", ErrorType.Validation);

            if (req.ProductBatchId.HasValue)
            {
                if (!batches.TryGetValue(req.ProductBatchId.Value, out var batch) || !batch.IsActive || batch.ProductId != req.ProductId)
                {
                    return Result<List<PurchaseInvoiceLine>>.Failure(
                        "Purchasing.InvalidBatch",
                        $"Batch {req.ProductBatchId.Value} is invalid, inactive, or does not belong to product {product.Code}.",
                        ErrorType.Validation);
                }
            }

            decimal baseQty;
            try
            {
                baseQty = product.NormalizeToBaseUnit(req.Quantity, req.UnitId);
            }
            catch (DomainException ex)
            {
                return Result<List<PurchaseInvoiceLine>>.Failure("Purchasing.InvalidUnit", ex.Message, ErrorType.Validation);
            }

            prepared.Add(new PurchaseInvoiceLine
            {
                ProductId = req.ProductId,
                ProductBatchId = req.ProductBatchId,
                UnitId = req.UnitId,
                Quantity = decimal.Round(req.Quantity, 4, MidpointRounding.AwayFromZero),
                BaseQuantity = decimal.Round(baseQty, 4, MidpointRounding.AwayFromZero),
                UnitPrice = decimal.Round(req.UnitPrice, 4, MidpointRounding.AwayFromZero),
                DiscountAmount = decimal.Round(req.DiscountAmount, 4, MidpointRounding.AwayFromZero),
                Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim()
            });
        }

        return Result<List<PurchaseInvoiceLine>>.Success(prepared);
    }

    private async Task<Result<string>> ResolveInvoiceNumberAsync(string? requestedNumber, int year, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(requestedNumber))
        {
            var trimmed = requestedNumber.Trim();
            if (await db.PurchaseInvoices.AnyAsync(i => i.InvoiceNumber == trimmed, ct))
                return Result<string>.Failure("Purchasing.DuplicateInvoiceNumber", $"Purchase invoice number '{trimmed}' already exists.", ErrorType.Conflict);
            return Result<string>.Success(trimmed);
        }

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var count = await db.PurchaseInvoices.CountAsync(ct);

        for (var attempt = 1; attempt <= 25; attempt++)
        {
            var candidate = SettingsFormattingHelper.FormatDocumentNumber(
                runtime.PurchaseInvoicePrefix,
                year,
                runtime.IncludeYearInDocumentNumber,
                count + attempt,
                runtime.DocumentSequenceDigits);

            if (!await db.PurchaseInvoices.AnyAsync(i => i.InvoiceNumber == candidate, ct))
                return Result<string>.Success(candidate);
        }

        return Result<string>.Failure("Purchasing.NumberGenerationFailed", "Unable to generate a unique purchase invoice number.", ErrorType.Conflict);
    }

    private async Task<string> GenerateAutoPaymentNumberAsync(Contracts.Settings.RuntimeSettingsDto runtime, int year, CancellationToken ct)
    {
        var count = await db.SupplierPayments.CountAsync(ct);
        for (var attempt = 1; attempt <= 50; attempt++)
        {
            var candidate = SettingsFormattingHelper.FormatDocumentNumber(
                runtime.PaymentPrefix,
                year,
                runtime.IncludeYearInDocumentNumber,
                count + attempt,
                runtime.DocumentSequenceDigits);

            if (!await db.SupplierPayments.AnyAsync(p => p.PaymentNumber == candidate, ct))
                return candidate;
        }

        return $"{runtime.PaymentPrefix}{Guid.NewGuid():N}"[..18];
    }

    private static IReadOnlyList<ExportColumn<PurchaseInvoiceDto>> BuildExportColumns(bool isArabic) =>
    [
        new(isArabic ? "رقم الفاتورة" : "Invoice #", x => x.InvoiceNumber),
        new(isArabic ? "التاريخ" : "Date", x => x.InvoiceDate.ToString("yyyy-MM-dd")),
        new(isArabic ? "الحالة" : "Status", x => x.Status.ToString()),
        new(isArabic ? "المورد" : "Supplier", x => isArabic ? x.SupplierNameAr : x.SupplierNameEn),
        new(isArabic ? "المخزن" : "Warehouse", x => isArabic ? x.WarehouseNameAr : x.WarehouseNameEn),
        new(isArabic ? "الدفع" : "Payment", x => x.PaymentType.ToString()),
        new(isArabic ? "صافي البضاعة" : "Net Goods", x => x.NetGoodsTotal),
        new(isArabic ? "مصاريف الشراء" : "Expenses", x => x.TotalExpenses),
        new(isArabic ? "الضريبة" : "Tax", x => x.TaxAmount),
        new(isArabic ? "الإجمالي" : "Grand Total", x => x.GrandTotal),
        new(isArabic ? "المدفوع" : "Paid", x => x.PaidAmount),
        new(isArabic ? "المتبقي" : "Remaining", x => x.RemainingAmount)
    ];

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}
