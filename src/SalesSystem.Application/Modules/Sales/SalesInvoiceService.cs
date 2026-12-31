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
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Application.Modules.Sales;

public interface ISalesInvoiceService
{
    Task<Result<SalesInvoiceDefaultsDto>> GetDefaultsAsync(int? salesRepresentativeId, CancellationToken ct = default);
    Task<Result<InvoiceFinancialSummaryDto>> CalculateSummaryAsync(CalculateSalesInvoiceSummaryRequest request, CancellationToken ct = default);
    Task<Result<PagedResult<SalesInvoiceDto>>> GetPagedAsync(SalesInvoiceFilterRequest request, CancellationToken ct = default);
    Task<Result<SalesInvoiceDetailDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<SalesInvoiceDetailDto>> CreateAsync(CreateSalesInvoiceRequest request, CancellationToken ct = default);
    Task<Result<SalesInvoiceDetailDto>> UpdateAsync(int id, UpdateSalesInvoiceRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<SalesInvoiceDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default);
    Task<Result<SalesInvoiceDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(SalesInvoiceFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(SalesInvoiceFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportDocumentPdfAsync(int id, bool isArabic, CancellationToken ct = default);
}

public sealed class SalesInvoiceService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsAccessor settingsAccessor,
    IStockMovementService stockMovementService,
    ICustomerLedgerService customerLedgerService,
    IFinancialPostingService financialPostingService,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<SalesInvoiceFilterRequest> filterValidator,
    IValidator<CreateSalesInvoiceRequest> createValidator,
    IValidator<UpdateSalesInvoiceRequest> updateValidator) : ISalesInvoiceService
{
    private const int MaxExportRows = 5000;

    public async Task<Result<SalesInvoiceDefaultsDto>> GetDefaultsAsync(int? salesRepresentativeId, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesInvoiceDefaultsDto>(Permissions.Sales.View) is { } authError)
            return authError;

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);

        var activeWarehouses = await db.Warehouses
            .AsNoTracking()
            .Where(w => w.IsActive)
            .Select(w => new { w.Id, w.NameAr, w.NameEn, w.Type, w.SalesRepresentativeId })
            .ToListAsync(ct);

        var permitted = activeWarehouses
            .Where(w => currentUser.CanAccessWarehouse(w.Id))
            .ToList();

        var chosen = salesRepresentativeId.HasValue
            ? permitted.FirstOrDefault(w => w.SalesRepresentativeId == salesRepresentativeId.Value)
            : null;

        chosen ??= permitted.FirstOrDefault(w => w.Type == WarehouseType.Main) ?? permitted.FirstOrDefault();

        return Result<SalesInvoiceDefaultsDto>.Success(new SalesInvoiceDefaultsDto(
            chosen?.Id,
            chosen?.NameAr,
            chosen?.NameEn,
            runtime.EffectiveTaxRate,
            runtime.IsTaxEnabled));
    }

    public async Task<Result<InvoiceFinancialSummaryDto>> CalculateSummaryAsync(CalculateSalesInvoiceSummaryRequest request, CancellationToken ct = default)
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
                decimal discount;
                if (l.DiscountType == DiscountType.Percentage)
                {
                    var pct = Math.Clamp(l.DiscountValue, 0m, 100m);
                    discount = decimal.Round(gross * (pct / 100m), 4, MidpointRounding.AwayFromZero);
                }
                else
                {
                    discount = Math.Min(gross, Math.Max(0m, decimal.Round(l.DiscountValue, 4, MidpointRounding.AwayFromZero)));
                }

                lineDiscounts += discount;
                goodsSubtotal += decimal.Round(gross - discount, 4, MidpointRounding.AwayFromZero);
            }
        }

        goodsSubtotal = decimal.Round(goodsSubtotal, 4, MidpointRounding.AwayFromZero);
        lineDiscounts = decimal.Round(lineDiscounts, 4, MidpointRounding.AwayFromZero);

        decimal headerDiscountAmount;
        if (request.HeaderDiscountType == DiscountType.Percentage)
        {
            var hpct = Math.Clamp(request.HeaderDiscountValue, 0m, 100m);
            headerDiscountAmount = decimal.Round(goodsSubtotal * (hpct / 100m), 4, MidpointRounding.AwayFromZero);
        }
        else
        {
            headerDiscountAmount = Math.Min(goodsSubtotal, Math.Max(0m, decimal.Round(request.HeaderDiscountValue, 4, MidpointRounding.AwayFromZero)));
        }

        var totalDiscount = decimal.Round(lineDiscounts + headerDiscountAmount, 4, MidpointRounding.AwayFromZero);
        var netGoodsTotal = decimal.Round(goodsSubtotal - headerDiscountAmount, 4, MidpointRounding.AwayFromZero);

        decimal totalExpenses = 0m;
        if (request.Expenses is not null)
        {
            foreach (var e in request.Expenses)
            {
                if (e.Amount > 0m)
                    totalExpenses += decimal.Round(e.Amount, 4, MidpointRounding.AwayFromZero);
            }
        }
        totalExpenses = decimal.Round(totalExpenses, 4, MidpointRounding.AwayFromZero);

        var taxAmount = decimal.Round(netGoodsTotal * (effectiveTaxRate / 100m), 4, MidpointRounding.AwayFromZero);
        var grandTotal = decimal.Round(netGoodsTotal + taxAmount, 4, MidpointRounding.AwayFromZero);

        decimal paidAmount;
        decimal remainingAmount;
        switch (request.PaymentType)
        {
            case SalesPaymentType.Cash:
                paidAmount = grandTotal;
                remainingAmount = 0m;
                break;
            case SalesPaymentType.Credit:
                paidAmount = 0m;
                remainingAmount = grandTotal;
                break;
            case SalesPaymentType.Partial:
                paidAmount = Math.Clamp(decimal.Round(request.PaidAmount, 4, MidpointRounding.AwayFromZero), 0m, grandTotal);
                remainingAmount = decimal.Round(grandTotal - paidAmount, 4, MidpointRounding.AwayFromZero);
                break;
            default:
                paidAmount = 0m;
                remainingAmount = grandTotal;
                break;
        }

        return Result<InvoiceFinancialSummaryDto>.Success(new InvoiceFinancialSummaryDto(
            goodsSubtotal,
            lineDiscounts,
            headerDiscountAmount,
            totalDiscount,
            netGoodsTotal,
            totalExpenses,
            effectiveTaxRate,
            taxAmount,
            grandTotal,
            paidAmount,
            remainingAmount));
    }

    public Task<Result<PagedResult<SalesInvoiceDto>>> GetPagedAsync(SalesInvoiceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<SalesInvoiceDto>>(Permissions.Sales.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
                return currentUser.WarehouseForbidden<PagedResult<SalesInvoiceDto>>(request.WarehouseId.Value);

            var projected = BuildFilteredQuery(request).Select(i => new SalesInvoiceDto(
                i.Id,
                i.InvoiceNumber,
                i.InvoiceDate,
                i.Status,
                i.CustomerId,
                i.Customer.Code,
                i.Customer.NameAr,
                i.Customer.NameEn,
                i.SalesRepresentativeId,
                i.SalesRepresentative != null ? i.SalesRepresentative.NameAr : null,
                i.SalesRepresentative != null ? i.SalesRepresentative.NameEn : null,
                i.WarehouseId,
                i.Warehouse.NameAr,
                i.Warehouse.NameEn,
                i.PaymentType,
                i.GoodsSubtotal,
                i.HeaderDiscountAmount,
                i.NetGoodsTotal,
                i.TotalSellingExpenses,
                i.TaxRate,
                i.TaxAmount,
                i.GrandTotal,
                i.PaidAmount,
                i.RemainingAmount,
                i.TotalCostOfGoodsSold,
                i.ReturnedSubtotalAmount,
                i.ReturnedTotalAmount,
                i.ReturnedCostOfGoodsSold,
                i.NetHistoricalProfit,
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
            return Result<PagedResult<SalesInvoiceDto>>.Success(page);
        }, ct);
    }

    public async Task<Result<SalesInvoiceDetailDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesInvoiceDetailDto>(Permissions.Sales.View) is { } authError)
            return authError;

        var dto = await db.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Id == id)
            .Select(i => new SalesInvoiceDetailDto(
                i.Id,
                i.InvoiceNumber,
                i.InvoiceDate,
                i.Status,
                i.CustomerId,
                i.Customer.Code,
                i.Customer.NameAr,
                i.Customer.NameEn,
                i.SalesRepresentativeId,
                i.SalesRepresentative != null ? i.SalesRepresentative.NameAr : null,
                i.SalesRepresentative != null ? i.SalesRepresentative.NameEn : null,
                i.WarehouseId,
                i.Warehouse.NameAr,
                i.Warehouse.NameEn,
                i.PaymentType,
                i.GoodsSubtotal,
                i.HeaderDiscountType,
                i.HeaderDiscountValue,
                i.HeaderDiscountAmount,
                i.NetGoodsTotal,
                i.TotalSellingExpenses,
                i.TaxRate,
                i.TaxAmount,
                i.GrandTotal,
                i.PaidAmount,
                i.RemainingAmount,
                i.TotalCostOfGoodsSold,
                i.ReturnedSubtotalAmount,
                i.ReturnedTaxAmount,
                i.ReturnedTotalAmount,
                i.ReturnedCostOfGoodsSold,
                i.NetHistoricalProfit,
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
                i.Lines.OrderBy(l => l.Id).Select(l => new SalesInvoiceLineDto(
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
                    l.DiscountType,
                    l.DiscountValue,
                    l.DiscountAmount,
                    l.LineNetAmount,
                    l.UnitCostAtSale,
                    l.TotalCostAtSale,
                    l.LineProfitAtSale,
                    l.Notes)).ToList(),
                i.Expenses.OrderBy(e => e.Id).Select(e => new SalesInvoiceExpenseDto(
                    e.Id,
                    e.ExpenseType,
                    e.Description,
                    e.Amount)).ToList(),
                i.BankAccountId))
            .FirstOrDefaultAsync(ct);

        if (dto is null)
            return Result<SalesInvoiceDetailDto>.Failure("Sales.InvoiceNotFound", "Sales invoice not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(dto.WarehouseId))
            return currentUser.WarehouseForbidden<SalesInvoiceDetailDto>(dto.WarehouseId);

        return Result<SalesInvoiceDetailDto>.Success(dto);
    }

    public Task<Result<SalesInvoiceDetailDto>> CreateAsync(CreateSalesInvoiceRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesInvoiceDetailDto>(Permissions.Sales.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (!currentUser.CanAccessWarehouse(request.WarehouseId))
                return currentUser.WarehouseForbidden<SalesInvoiceDetailDto>(request.WarehouseId);

            var headerCheck = await ValidateHeaderAsync(request.CustomerId, request.SalesRepresentativeId, request.WarehouseId, ct);
            if (headerCheck.IsFailure)
                return Result<SalesInvoiceDetailDto>.Failure(headerCheck.Error!);

            var numberResult = await ResolveInvoiceNumberAsync(request.InvoiceNumber, request.InvoiceDate.Year, ct);
            if (numberResult.IsFailure)
                return Result<SalesInvoiceDetailDto>.Failure(numberResult.Error!);

            var preparedLines = await PrepareLinesAsync(request.Lines, ct);
            if (preparedLines.IsFailure)
                return Result<SalesInvoiceDetailDto>.Failure(preparedLines.Error!);

            var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
            var taxRate = request.TaxRateOverride ?? runtime.EffectiveTaxRate;

            var invoice = new SalesInvoice
            {
                InvoiceNumber = numberResult.Value!,
                InvoiceDate = request.InvoiceDate,
                Status = DocumentStatus.Draft,
                CustomerId = request.CustomerId,
                SalesRepresentativeId = request.SalesRepresentativeId,
                WarehouseId = request.WarehouseId,
                HeaderDiscountType = request.HeaderDiscountType,
                HeaderDiscountValue = decimal.Round(request.HeaderDiscountValue, 4, MidpointRounding.AwayFromZero),
                TaxRate = decimal.Round(taxRate, 2, MidpointRounding.AwayFromZero),
                PaymentType = request.PaymentType,
                PaidAmount = decimal.Round(request.PaidAmount, 4, MidpointRounding.AwayFromZero),
                PaymentMethod = request.PaymentType == SalesPaymentType.Credit ? null : request.PaymentMethod,
                PaymentAccountType = request.PaymentType == SalesPaymentType.Credit ? null : request.PaymentAccountType,
                BankAccountId = request.PaymentType == SalesPaymentType.Credit || request.PaymentAccountType != PaymentAccountType.BankAccount
                    ? null
                    : request.BankAccountId,
                BankAccountName = request.PaymentType == SalesPaymentType.Credit || request.PaymentAccountType != PaymentAccountType.BankAccount
                    ? null
                    : request.BankAccountName?.Trim(),
                PaymentReference = request.PaymentType == SalesPaymentType.Credit || string.IsNullOrWhiteSpace(request.PaymentReference)
                    ? null
                    : request.PaymentReference.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                Lines = preparedLines.Value!,
                Expenses = request.Expenses.Select(e => new SalesInvoiceExpense
                {
                    ExpenseType = e.ExpenseType,
                    Description = e.Description.Trim(),
                    Amount = decimal.Round(e.Amount, 4, MidpointRounding.AwayFromZero)
                }).ToList()
            };

            try
            {
                invoice.RecalculateTotals();
            }
            catch (DomainException ex)
            {
                return Result<SalesInvoiceDetailDto>.Failure("Sales.CalculationError", ex.Message, ErrorType.Validation);
            }

            var creditCheck = await customerLedgerService.ValidateCreditLimitAsync(invoice.CustomerId, invoice.RemainingAmount, ct);
            if (creditCheck.IsFailure)
                return Result<SalesInvoiceDetailDto>.Failure(creditCheck.Error!);

            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                db.SalesInvoices.Add(invoice);
                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Create",
                    nameof(SalesInvoice),
                    invoice.Id.ToString(),
                    null,
                    new { invoice.InvoiceNumber, invoice.CustomerId, invoice.SalesRepresentativeId, invoice.WarehouseId, invoice.GrandTotal, invoice.PaymentType },
                    innerCt);
            }, ct);

            return await GetByIdAsync(invoice.Id, ct);
        }, ct);
    }

    public Task<Result<SalesInvoiceDetailDto>> UpdateAsync(int id, UpdateSalesInvoiceRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesInvoiceDetailDto>(Permissions.Sales.Update) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (!currentUser.CanAccessWarehouse(request.WarehouseId))
                return currentUser.WarehouseForbidden<SalesInvoiceDetailDto>(request.WarehouseId);

            var invoice = await db.SalesInvoices
                .Include(i => i.Lines)
                .Include(i => i.Expenses)
                .FirstOrDefaultAsync(i => i.Id == id, ct);

            if (invoice is null)
                return Result<SalesInvoiceDetailDto>.Failure("Sales.InvoiceNotFound", "Sales invoice not found.", ErrorType.NotFound);

            if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
                return currentUser.WarehouseForbidden<SalesInvoiceDetailDto>(invoice.WarehouseId);

            if (invoice.Status != DocumentStatus.Draft)
            {
                return Result<SalesInvoiceDetailDto>.Failure(
                    "Sales.InvoiceImmutable",
                    $"Sales invoice '{invoice.InvoiceNumber}' is {invoice.Status} and cannot be modified.",
                    ErrorType.Validation);
            }

            var headerCheck = await ValidateHeaderAsync(request.CustomerId, request.SalesRepresentativeId, request.WarehouseId, ct);
            if (headerCheck.IsFailure)
                return Result<SalesInvoiceDetailDto>.Failure(headerCheck.Error!);

            var preparedLines = await PrepareLinesAsync(request.Lines, ct);
            if (preparedLines.IsFailure)
                return Result<SalesInvoiceDetailDto>.Failure(preparedLines.Error!);

            var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
            var taxRate = request.TaxRateOverride ?? runtime.EffectiveTaxRate;

            db.SetOriginalRowVersion(invoice, request.RowVersion);
            db.SalesInvoiceLines.RemoveRange(invoice.Lines);
            db.SalesInvoiceExpenses.RemoveRange(invoice.Expenses);

            invoice.CustomerId = request.CustomerId;
            invoice.SalesRepresentativeId = request.SalesRepresentativeId;
            invoice.InvoiceDate = request.InvoiceDate;
            invoice.WarehouseId = request.WarehouseId;
            invoice.HeaderDiscountType = request.HeaderDiscountType;
            invoice.HeaderDiscountValue = decimal.Round(request.HeaderDiscountValue, 4, MidpointRounding.AwayFromZero);
            invoice.TaxRate = decimal.Round(taxRate, 2, MidpointRounding.AwayFromZero);
            invoice.PaymentType = request.PaymentType;
            invoice.PaidAmount = decimal.Round(request.PaidAmount, 4, MidpointRounding.AwayFromZero);
            invoice.PaymentMethod = request.PaymentType == SalesPaymentType.Credit ? null : request.PaymentMethod;
            invoice.PaymentAccountType = request.PaymentType == SalesPaymentType.Credit ? null : request.PaymentAccountType;
            invoice.BankAccountId = request.PaymentType == SalesPaymentType.Credit || request.PaymentAccountType != PaymentAccountType.BankAccount
                ? null
                : request.BankAccountId;
            invoice.BankAccountName = request.PaymentType == SalesPaymentType.Credit || request.PaymentAccountType != PaymentAccountType.BankAccount
                ? null
                : request.BankAccountName?.Trim();
            invoice.PaymentReference = request.PaymentType == SalesPaymentType.Credit || string.IsNullOrWhiteSpace(request.PaymentReference)
                ? null
                : request.PaymentReference.Trim();
            invoice.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
            invoice.Lines = preparedLines.Value!;
            invoice.Expenses = request.Expenses.Select(e => new SalesInvoiceExpense
            {
                ExpenseType = e.ExpenseType,
                Description = e.Description.Trim(),
                Amount = decimal.Round(e.Amount, 4, MidpointRounding.AwayFromZero)
            }).ToList();

            try
            {
                invoice.RecalculateTotals();
            }
            catch (DomainException ex)
            {
                return Result<SalesInvoiceDetailDto>.Failure("Sales.CalculationError", ex.Message, ErrorType.Validation);
            }

            var creditCheck = await customerLedgerService.ValidateCreditLimitAsync(invoice.CustomerId, invoice.RemainingAmount, ct);
            if (creditCheck.IsFailure)
                return Result<SalesInvoiceDetailDto>.Failure(creditCheck.Error!);

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    await db.SaveChangesAsync(innerCt);
                    await auditLogger.LogAsync(
                        "Update",
                        nameof(SalesInvoice),
                        invoice.Id.ToString(),
                        null,
                        new { invoice.InvoiceNumber, invoice.GrandTotal, invoice.PaymentType },
                        innerCt);
                }, ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<SalesInvoiceDetailDto>.Failure(
                    "Concurrency.Conflict",
                    "This sales invoice was modified by another user. Please reload and try again.",
                    ErrorType.Conflict);
            }

            return await GetByIdAsync(invoice.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Sales.Delete) is { } authError)
            return authError;

        var invoice = await db.SalesInvoices
            .Include(i => i.Customer)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (invoice is null)
            return Result.Failure("Sales.InvoiceNotFound", "Sales invoice not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
            return Result.Failure("Auth.WarehouseForbidden", $"Access to warehouse {invoice.WarehouseId} is forbidden.", ErrorType.Forbidden);

        if (invoice.Status != DocumentStatus.Draft)
        {
            return Result.Failure(
                "Sales.InvoiceImmutable",
                $"Sales invoice '{invoice.InvoiceNumber}' is {invoice.Status} and cannot be deleted. Cancel via reversal instead.",
                ErrorType.Validation);
        }

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.SalesInvoices.Remove(invoice);
            await db.SaveChangesAsync(innerCt);
            await auditLogger.LogAsync("Delete", nameof(SalesInvoice), id.ToString(), new { invoice.InvoiceNumber }, null, innerCt);
        }, ct);

        return Result.Success();
    }

    public async Task<Result<SalesInvoiceDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesInvoiceDetailDto>(Permissions.Sales.Approve) is { } authError)
            return authError;

        var invoice = await db.SalesInvoices
            .Include(i => i.Customer)
            .Include(i => i.Lines)
            .Include(i => i.Expenses)
            .FirstOrDefaultAsync(i => i.Id == id, ct);

        if (invoice is null)
            return Result<SalesInvoiceDetailDto>.Failure("Sales.InvoiceNotFound", "Sales invoice not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
            return currentUser.WarehouseForbidden<SalesInvoiceDetailDto>(invoice.WarehouseId);

        if (invoice.Status != DocumentStatus.Draft)
        {
            return Result<SalesInvoiceDetailDto>.Failure(
                "Sales.InvalidStatusTransition",
                $"Sales invoice '{invoice.InvoiceNumber}' is {invoice.Status} and cannot be approved.",
                ErrorType.Validation);
        }

        var headerCheck = await ValidateHeaderAsync(invoice.CustomerId, invoice.SalesRepresentativeId, invoice.WarehouseId, ct);
        if (headerCheck.IsFailure)
            return Result<SalesInvoiceDetailDto>.Failure(headerCheck.Error!);

        try
        {
            invoice.RecalculateTotals();
        }
        catch (DomainException ex)
        {
            return Result<SalesInvoiceDetailDto>.Failure("Sales.InvalidState", ex.Message, ErrorType.Validation);
        }

        var creditCheck = await customerLedgerService.ValidateCreditLimitAsync(invoice.CustomerId, invoice.RemainingAmount, ct);
        if (creditCheck.IsFailure)
            return Result<SalesInvoiceDetailDto>.Failure(creditCheck.Error!);

        db.SetOriginalRowVersion(invoice, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                await db.SaveChangesAsync(innerCt);

                foreach (var line in invoice.Lines)
                {
                    var outboundResult = await stockMovementService.PostOutboundAsync(new StockMovementPostingRequest(
                        invoice.WarehouseId,
                        line.ProductId,
                        line.ProductBatchId,
                        line.UnitId,
                        line.Quantity,
                        line.BaseQuantity,
                        0m,
                        StockStatus.Available,
                        StockReferenceType.SalesInvoice,
                        invoice.Id,
                        line.Id,
                        invoice.InvoiceNumber,
                        line.Notes),
                        enforceExpiryPolicy: true,
                        innerCt);

                    if (outboundResult.IsFailure)
                        throw new TransactionAbortException(outboundResult.Error!);

                    line.RecordHistoricalCost(outboundResult.Value!.UnitCost);
                }

                invoice.MarkApproved(now, actor);

                // Customer Balance:
                // Increase customer receivable by unpaid amount only (RemainingAmount = GrandTotal - PaidAmount).
                // Fully paid invoice (RemainingAmount == 0) creates 0 balance delta.
                var receivableDelta = invoice.RemainingAmount;

                var receivableResult = await customerLedgerService.PostLedgerEntryAsync(
                    invoice.CustomerId,
                    CustomerTransactionType.SalesInvoice,
                    invoice.GrandTotal,
                    receivableDelta: receivableDelta,
                    refundPayableDelta: 0m,
                    invoice.Id,
                    invoice.InvoiceNumber,
                    isReversal: false,
                    invoice.RemainingAmount > 0m
                        ? $"Approved sales invoice {invoice.InvoiceNumber} (Total: {invoice.GrandTotal:N2}, Paid: {invoice.PaidAmount:N2}, Remaining: {invoice.RemainingAmount:N2})"
                        : $"Approved sales invoice {invoice.InvoiceNumber} (Fully Paid: {invoice.GrandTotal:N2})",
                    innerCt);

                if (receivableResult.IsFailure)
                    throw new TransactionAbortException(receivableResult.Error!);

                // Treasury / Bank:
                // Record collected amount in selected Cash Treasury or Bank Account.
                // Do not create a financial receipt when paid amount is zero.
                // Link financial transaction directly to original Sales Invoice.
                if (invoice.PaidAmount > 0m)
                {
                    var finResult = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                        invoice.InvoiceDate,
                        FinancialTransactionType.SalesReceipt,
                        FinancialTransactionDirection.Inflow,
                        invoice.PaymentAccountType ?? PaymentAccountType.MainCashTreasury,
                        invoice.BankAccountId,
                        invoice.BankAccountName,
                        invoice.PaymentMethod ?? Contracts.Enums.PaymentMethod.Cash,
                        invoice.PaidAmount,
                        "Customer",
                        invoice.CustomerId,
                        invoice.Customer.NameAr,
                        invoice.Customer.NameEn,
                        nameof(SalesInvoice),
                        invoice.Id,
                        invoice.InvoiceNumber,
                        IsReversal: false,
                        $"Collected on sales invoice {invoice.InvoiceNumber}"), innerCt);

                    if (finResult.IsFailure)
                        throw new TransactionAbortException(finResult.Error!);
                }

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Approve",
                    nameof(SalesInvoice),
                    invoice.Id.ToString(),
                    new { Status = DocumentStatus.Draft },
                    new
                    {
                        Status = invoice.Status,
                        invoice.InvoiceNumber,
                        invoice.GrandTotal,
                        invoice.PaidAmount,
                        invoice.TotalCostOfGoodsSold,
                        invoice.NetHistoricalProfit
                    },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<SalesInvoiceDetailDto>.Failure(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<SalesInvoiceDetailDto>.Failure(
                "Concurrency.Conflict",
                "This sales invoice or customer balance was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }

        return await GetByIdAsync(invoice.Id, ct);
    }

    public async Task<Result<SalesInvoiceDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesInvoiceDetailDto>(Permissions.Sales.Cancel) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<SalesInvoiceDetailDto>.Failure("Sales.CancellationReasonRequired", "Cancellation reason is required.", ErrorType.Validation);

        var invoice = await db.SalesInvoices
            .Include(i => i.Customer)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (invoice is null)
            return Result<SalesInvoiceDetailDto>.Failure("Sales.InvoiceNotFound", "Sales invoice not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(invoice.WarehouseId))
            return currentUser.WarehouseForbidden<SalesInvoiceDetailDto>(invoice.WarehouseId);

        if (invoice.Status != DocumentStatus.Approved)
        {
            return Result<SalesInvoiceDetailDto>.Failure(
                "Sales.InvalidStatusTransition",
                $"Only Approved sales invoices can be cancelled via reversal. Current status is {invoice.Status}.",
                ErrorType.Validation);
        }

        var hasActiveReturns = await db.SalesReturns.AnyAsync(r =>
            r.SalesInvoiceId == invoice.Id && r.Status != DocumentStatus.Cancelled, ct);

        if (hasActiveReturns)
        {
            return Result<SalesInvoiceDetailDto>.Failure(
                "Sales.HasActiveReturns",
                "Cannot cancel a sales invoice that has existing sales returns. Cancel or delete those returns first.",
                ErrorType.Validation);
        }

        var hasActiveCollections = await db.FinancialVouchers.AnyAsync(v =>
            v.SalesInvoiceId == invoice.Id && v.Status != DocumentStatus.Cancelled, ct);

        if (hasActiveCollections)
        {
            return Result<SalesInvoiceDetailDto>.Failure(
                "Sales.HasLinkedCollections",
                "Cannot cancel a sales invoice that has active collection vouchers. Cancel or delete those collection vouchers first.",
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
            return Result<SalesInvoiceDetailDto>.Failure("Sales.InvalidState", ex.Message, ErrorType.Validation);
        }

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                var stockReverseResult = await stockMovementService.ReverseReferenceDocumentAsync(
                    StockReferenceType.SalesInvoice,
                    invoice.Id,
                    request.Reason,
                    innerCt);

                if (stockReverseResult.IsFailure)
                    throw new TransactionAbortException(stockReverseResult.Error!);

                // Reversal of Customer Balance:
                // Reduce customer receivable by the exact unpaid amount that was added on approval (RemainingAmount).
                var reverseReceivableDelta = -invoice.RemainingAmount;

                var invoiceReverseResult = await customerLedgerService.PostLedgerEntryAsync(
                    invoice.CustomerId,
                    CustomerTransactionType.InvoiceReversal,
                    invoice.GrandTotal,
                    receivableDelta: reverseReceivableDelta,
                    refundPayableDelta: 0m,
                    invoice.Id,
                    invoice.InvoiceNumber,
                    isReversal: true,
                    $"Cancellation of sales invoice {invoice.InvoiceNumber}: {request.Reason.Trim()}",
                    innerCt);

                if (invoiceReverseResult.IsFailure)
                    throw new TransactionAbortException(invoiceReverseResult.Error!);

                // Reversal of Treasury / Bank:
                // Reverse collected receipt if payment was collected on invoice approval.
                if (invoice.PaidAmount > 0m)
                {
                    var finReverseResult = await financialPostingService.PostAccountMovementAsync(new FinancialMovementRequest(
                        DateOnly.FromDateTime(now.UtcDateTime),
                        FinancialTransactionType.SalesReceipt,
                        FinancialTransactionDirection.Outflow,
                        invoice.PaymentAccountType ?? PaymentAccountType.MainCashTreasury,
                        invoice.BankAccountId,
                        invoice.BankAccountName,
                        invoice.PaymentMethod ?? Contracts.Enums.PaymentMethod.Cash,
                        invoice.PaidAmount,
                        "Customer",
                        invoice.CustomerId,
                        invoice.Customer.NameAr,
                        invoice.Customer.NameEn,
                        nameof(SalesInvoice),
                        invoice.Id,
                        invoice.InvoiceNumber,
                        IsReversal: true,
                        $"Collection reversal for cancelled invoice {invoice.InvoiceNumber}: {request.Reason.Trim()}"), innerCt);

                    if (finReverseResult.IsFailure)
                        throw new TransactionAbortException(finReverseResult.Error!);
                }

                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Cancel",
                    nameof(SalesInvoice),
                    invoice.Id.ToString(),
                    new { Status = DocumentStatus.Approved },
                    new { Status = invoice.Status, invoice.CancellationReason },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<SalesInvoiceDetailDto>.Failure(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<SalesInvoiceDetailDto>.Failure(
                "Concurrency.Conflict",
                "This sales invoice or customer balance was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }

        return await GetByIdAsync(invoice.Id, ct);
    }

    public Task<Result<ExportFileResponse>> ExportExcelAsync(SalesInvoiceFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
                return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

            var rows = await BuildFilteredQuery(request)
                .Take(MaxExportRows)
                .Select(i => new SalesInvoiceDto(
                    i.Id, i.InvoiceNumber, i.InvoiceDate, i.Status, i.CustomerId,
                    i.Customer.Code, i.Customer.NameAr, i.Customer.NameEn,
                    i.SalesRepresentativeId,
                    i.SalesRepresentative != null ? i.SalesRepresentative.NameAr : null,
                    i.SalesRepresentative != null ? i.SalesRepresentative.NameEn : null,
                    i.WarehouseId, i.Warehouse.NameAr, i.Warehouse.NameEn,
                    i.PaymentType, i.GoodsSubtotal, i.HeaderDiscountAmount, i.NetGoodsTotal,
                    i.TotalSellingExpenses, i.TaxRate, i.TaxAmount, i.GrandTotal,
                    i.PaidAmount, i.RemainingAmount, i.TotalCostOfGoodsSold,
                    i.ReturnedSubtotalAmount, i.ReturnedTotalAmount, i.ReturnedCostOfGoodsSold,
                    i.NetHistoricalProfit, i.Lines.Count,
                    i.CreatedAtUtc, i.CreatedBy, i.ApprovedAtUtc, i.ApprovedBy,
                    i.CancelledAtUtc, i.CancelledBy, i.CancellationReason, i.RowVersion))
                .ToListAsync(ct);

            return Result<ExportFileResponse>.Success(excelExport.Export(
                isArabic ? "فواتير المبيعات" : "SalesInvoices",
                "SalesInvoices",
                rows,
                BuildExportColumns(isArabic)));
        }, ct);
    }

    public Task<Result<ExportFileResponse>> ExportPdfAsync(SalesInvoiceFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
                return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

            var rows = await BuildFilteredQuery(request)
                .Take(MaxExportRows)
                .Select(i => new SalesInvoiceDto(
                    i.Id, i.InvoiceNumber, i.InvoiceDate, i.Status, i.CustomerId,
                    i.Customer.Code, i.Customer.NameAr, i.Customer.NameEn,
                    i.SalesRepresentativeId,
                    i.SalesRepresentative != null ? i.SalesRepresentative.NameAr : null,
                    i.SalesRepresentative != null ? i.SalesRepresentative.NameEn : null,
                    i.WarehouseId, i.Warehouse.NameAr, i.Warehouse.NameEn,
                    i.PaymentType, i.GoodsSubtotal, i.HeaderDiscountAmount, i.NetGoodsTotal,
                    i.TotalSellingExpenses, i.TaxRate, i.TaxAmount, i.GrandTotal,
                    i.PaidAmount, i.RemainingAmount, i.TotalCostOfGoodsSold,
                    i.ReturnedSubtotalAmount, i.ReturnedTotalAmount, i.ReturnedCostOfGoodsSold,
                    i.NetHistoricalProfit, i.Lines.Count,
                    i.CreatedAtUtc, i.CreatedBy, i.ApprovedAtUtc, i.ApprovedBy,
                    i.CancelledAtUtc, i.CancelledBy, i.CancellationReason, i.RowVersion))
                .ToListAsync(ct);

            return Result<ExportFileResponse>.Success(pdfExport.ExportTable(
                isArabic ? "تقرير فواتير المبيعات والأرباح" : "Sales Invoices & Profit Report",
                "SalesInvoices",
                isArabic,
                rows,
                BuildExportColumns(isArabic)));
        }, ct);
    }

    public async Task<Result<ExportFileResponse>> ExportDocumentPdfAsync(int id, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is { } authError)
            return authError;

        var invoiceResult = await GetByIdAsync(id, ct);
        if (invoiceResult.IsFailure)
            return Result<ExportFileResponse>.Failure(invoiceResult.Error!);

        var doc = invoiceResult.Value!;
        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);

        var companyHeader = new ReportExportHeader(
            Title: isArabic ? "فاتورة مبيعات ضريبية" : "Tax Sales Invoice",
            Subtitle: isArabic ? "نسخة معتمدة من نظام إدارة المبيعات" : "Official System Sales Invoice",
            CompanyName: isArabic ? runtime.CompanyNameAr : runtime.CompanyNameEn,
            CompanyLogo: !string.IsNullOrEmpty(runtime.LogoBase64) ? Convert.FromBase64String(runtime.LogoBase64) : null);

        var header = new DocumentHeaderInfo(
            DocumentTitle: isArabic ? "فاتورة مبيعات ضريبية" : "Tax Sales Invoice",
            DocumentNumber: doc.InvoiceNumber,
            DocumentDate: doc.InvoiceDate,
            StatusText: doc.Status.ToString(),
            WarehouseName: isArabic ? doc.WarehouseNameAr : doc.WarehouseNameEn,
            CounterpartyType: isArabic ? "بيانات العميل" : "Customer Information",
            CounterpartyName: isArabic ? doc.CustomerNameAr : doc.CustomerNameEn,
            CounterpartyCode: doc.CustomerCode,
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
            ExpensesTotal: doc.TotalSellingExpenses,
            GrandTotal: doc.GrandTotal,
            PaidAmount: doc.PaidAmount,
            RemainingAmount: doc.RemainingAmount);

        var model = new DocumentPdfModel(companyHeader, header, lines, summary);
        return Result<ExportFileResponse>.Success(pdfExport.ExportDocumentPdf(model, isArabic));
    }

    private IQueryable<SalesInvoice> BuildFilteredQuery(SalesInvoiceFilterRequest request)
    {
        var query = db.SalesInvoices.AsNoTracking();

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowed = currentUser.AllowedWarehouseIds;
            query = query.Where(i => allowed.Contains(i.WarehouseId));
        }

        if (request.CustomerId.HasValue)
            query = query.Where(i => i.CustomerId == request.CustomerId.Value);

        if (request.SalesRepresentativeId.HasValue)
            query = query.Where(i => i.SalesRepresentativeId == request.SalesRepresentativeId.Value);

        if (request.WarehouseId.HasValue)
            query = query.Where(i => i.WarehouseId == request.WarehouseId.Value);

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
                i.Customer.Code.Contains(term) ||
                i.Customer.NameAr.Contains(term) ||
                i.Customer.NameEn.Contains(term));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("grandtotal", true) => query.OrderByDescending(i => i.GrandTotal).ThenByDescending(i => i.Id),
            ("grandtotal", false) => query.OrderBy(i => i.GrandTotal).ThenBy(i => i.Id),
            ("profit", true) => query.OrderByDescending(i => i.NetHistoricalProfit).ThenByDescending(i => i.Id),
            ("profit", false) => query.OrderBy(i => i.NetHistoricalProfit).ThenBy(i => i.Id),
            ("date", false) => query.OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id),
            _ => query.OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id)
        };
    }

    private async Task<Result> ValidateHeaderAsync(int customerId, int? salesRepId, int warehouseId, CancellationToken ct)
    {
        var customerExists = await db.Customers.AnyAsync(c => c.Id == customerId && c.IsActive, ct);
        if (!customerExists)
            return Result.Failure("Sales.InvalidCustomer", $"Customer {customerId} was not found or is inactive.", ErrorType.Validation);

        if (!salesRepId.HasValue || salesRepId.Value <= 0)
            return Result.Failure("Sales.RepresentativeRequired", "Sales representative is required for every sales invoice.", ErrorType.Validation);

        var repExists = await db.SalesRepresentatives.AnyAsync(r => r.Id == salesRepId.Value && r.IsActive, ct);
        if (!repExists)
            return Result.Failure("Sales.InvalidRepresentative", $"Sales representative {salesRepId.Value} was not found or is inactive.", ErrorType.Validation);

        var warehouseExists = await db.Warehouses.AnyAsync(w => w.Id == warehouseId && w.IsActive, ct);
        if (!warehouseExists)
            return Result.Failure("Sales.InvalidWarehouse", $"Warehouse {warehouseId} was not found or is inactive.", ErrorType.Validation);

        return Result.Success();
    }

    private async Task<Result<List<SalesInvoiceLine>>> PrepareLinesAsync(
        IReadOnlyList<SalesInvoiceLineRequest> lineRequests,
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

        var prepared = new List<SalesInvoiceLine>(lineRequests.Count);
        foreach (var req in lineRequests)
        {
            if (!products.TryGetValue(req.ProductId, out var product) || !product.IsActive)
                return Result<List<SalesInvoiceLine>>.Failure("Sales.InvalidProduct", $"Product {req.ProductId} was not found or is inactive.", ErrorType.Validation);

            if (req.ProductBatchId.HasValue)
            {
                if (!batches.TryGetValue(req.ProductBatchId.Value, out var batch) || !batch.IsActive || batch.ProductId != req.ProductId)
                {
                    return Result<List<SalesInvoiceLine>>.Failure(
                        "Sales.InvalidBatch",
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
                return Result<List<SalesInvoiceLine>>.Failure("Sales.InvalidUnit", ex.Message, ErrorType.Validation);
            }

            prepared.Add(new SalesInvoiceLine
            {
                ProductId = req.ProductId,
                ProductBatchId = req.ProductBatchId,
                UnitId = req.UnitId,
                Quantity = decimal.Round(req.Quantity, 4, MidpointRounding.AwayFromZero),
                BaseQuantity = decimal.Round(baseQty, 4, MidpointRounding.AwayFromZero),
                UnitPrice = decimal.Round(req.UnitPrice, 4, MidpointRounding.AwayFromZero),
                DiscountType = req.DiscountType,
                DiscountValue = decimal.Round(req.DiscountValue, 4, MidpointRounding.AwayFromZero),
                Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim()
            });
        }

        return Result<List<SalesInvoiceLine>>.Success(prepared);
    }

    private async Task<Result<string>> ResolveInvoiceNumberAsync(string? requestedNumber, int year, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(requestedNumber))
        {
            var trimmed = requestedNumber.Trim();
            if (await db.SalesInvoices.AnyAsync(i => i.InvoiceNumber == trimmed, ct))
                return Result<string>.Failure("Sales.DuplicateInvoiceNumber", $"Sales invoice number '{trimmed}' already exists.", ErrorType.Conflict);
            return Result<string>.Success(trimmed);
        }

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var count = await db.SalesInvoices.CountAsync(ct);

        for (var attempt = 1; attempt <= 25; attempt++)
        {
            var candidate = SettingsFormattingHelper.FormatDocumentNumber(
                runtime.SalesInvoicePrefix,
                year,
                runtime.IncludeYearInDocumentNumber,
                count + attempt,
                runtime.DocumentSequenceDigits);

            if (!await db.SalesInvoices.AnyAsync(i => i.InvoiceNumber == candidate, ct))
                return Result<string>.Success(candidate);
        }

        return Result<string>.Failure("Sales.NumberGenerationFailed", "Unable to generate a unique sales invoice number.", ErrorType.Conflict);
    }

    private static IReadOnlyList<ExportColumn<SalesInvoiceDto>> BuildExportColumns(bool isArabic) =>
    [
        new(isArabic ? "رقم الفاتورة" : "Invoice #", x => x.InvoiceNumber),
        new(isArabic ? "التاريخ" : "Date", x => x.InvoiceDate.ToString("yyyy-MM-dd")),
        new(isArabic ? "الحالة" : "Status", x => x.Status.ToString()),
        new(isArabic ? "العميل" : "Customer", x => isArabic ? x.CustomerNameAr : x.CustomerNameEn),
        new(isArabic ? "المخزن" : "Warehouse", x => isArabic ? x.WarehouseNameAr : x.WarehouseNameEn),
        new(isArabic ? "الدفع" : "Payment", x => x.PaymentType.ToString()),
        new(isArabic ? "الإجمالي" : "Grand Total", x => x.GrandTotal),
        new(isArabic ? "المدفوع" : "Paid", x => x.PaidAmount),
        new(isArabic ? "المتبقي" : "Remaining", x => x.RemainingAmount),
        new(isArabic ? "التكلفة" : "COGS", x => x.TotalCostOfGoodsSold),
        new(isArabic ? "صافي الربح التاريخي" : "Net Profit", x => x.NetHistoricalProfit)
    ];

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}
