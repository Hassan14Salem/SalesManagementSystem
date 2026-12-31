using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Purchasing;
using SalesSystem.Application.Modules.Sales;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Financial;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Application.Modules.Financial;

public interface IFinancialVoucherService
{
    Task<Result<PagedResult<FinancialVoucherDto>>> GetPagedAsync(FinancialVoucherFilterRequest request, CancellationToken ct = default);
    Task<Result<FinancialVoucherDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<FinancialVoucherDto>> CreateAsync(CreateFinancialVoucherRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<FinancialVoucherDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default);
    Task<Result<FinancialVoucherDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(FinancialVoucherFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(FinancialVoucherFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<FinancialVoucherSummaryDto>> GetVouchersSummaryAsync(FinancialVoucherFilterRequest request, CancellationToken ct = default);
}

public sealed class FinancialVoucherService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsAccessor settingsAccessor,
    IFinancialPostingService financialPostingService,
    ICustomerLedgerService customerLedgerService,
    ISupplierLedgerService supplierLedgerService,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<FinancialVoucherFilterRequest> filterValidator,
    IValidator<CreateFinancialVoucherRequest> createValidator) : IFinancialVoucherService
{
    private const int MaxExportRows = 5000;

    public Task<Result<PagedResult<FinancialVoucherDto>>> GetPagedAsync(FinancialVoucherFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<FinancialVoucherDto>>(Permissions.Treasury.View) is not null &&
            currentUser.CheckPermission<PagedResult<FinancialVoucherDto>>(Permissions.Sales.View) is not null)
        {
            return Task.FromResult(Result<PagedResult<FinancialVoucherDto>>.Failure("Auth.Forbidden", "Permission 'Treasury.View' or 'Sales.View' is required.", ErrorType.Forbidden));
        }

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.VoucherType == FinancialVoucherType.CustomerCollection)
            {
                var sources = BuildCustomerPaymentsSources(request);

                if (sources.Vouchers is not null && sources.Invoices is null)
                {
                    var ordered = OrderCustomerVouchers(sources.Vouchers, request.SortBy, request.SortDescending);
                    var page = await ProjectCustomerVouchers(ordered).ToPagedResultAsync(request, ct);
                    return Result<PagedResult<FinancialVoucherDto>>.Success(page);
                }

                if (sources.Vouchers is null && sources.Invoices is not null)
                {
                    var ordered = OrderInvoicePayments(sources.Invoices, request.SortBy, request.SortDescending);
                    var page = await ProjectInvoicePayments(ordered).ToPagedResultAsync(request, ct);
                    return Result<PagedResult<FinancialVoucherDto>>.Success(page);
                }

                if (sources.Vouchers is null && sources.Invoices is null)
                {
                    return Result<PagedResult<FinancialVoucherDto>>.Success(new PagedResult<FinancialVoucherDto>([], 0, request.PageNumber, request.PageSize));
                }

                var count1 = sources.Vouchers is not null ? await sources.Vouchers.CountAsync(ct) : 0;
                var count2 = sources.Invoices is not null ? await sources.Invoices.CountAsync(ct) : 0;
                var totalCount = count1 + count2;

                var isDesc = string.IsNullOrWhiteSpace(request.SortBy) || request.SortDescending;
                var fetchLimit = Math.Min(5000, request.PageNumber * request.PageSize);
                List<FinancialVoucherDto> items1 = [];
                if (sources.Vouchers is not null)
                {
                    var ordered1 = OrderCustomerVouchers(sources.Vouchers, request.SortBy, isDesc);
                    items1 = await ProjectCustomerVouchers(ordered1).Take(fetchLimit).ToListAsync(ct);
                }

                List<FinancialVoucherDto> items2 = [];
                if (sources.Invoices is not null)
                {
                    var ordered2 = OrderInvoicePayments(sources.Invoices, request.SortBy, isDesc);
                    items2 = await ProjectInvoicePayments(ordered2).Take(fetchLimit).ToListAsync(ct);
                }

                var merged = items1.Concat(items2);
                var sorted = SortMemoryVouchers(merged, request.SortBy, isDesc);
                var pageItems = sorted
                    .Skip((request.PageNumber - 1) * request.PageSize)
                    .Take(request.PageSize)
                    .ToList();

                return Result<PagedResult<FinancialVoucherDto>>.Success(
                    new PagedResult<FinancialVoucherDto>(pageItems, totalCount, request.PageNumber, request.PageSize));
            }

            var query = BuildVouchersQuery(request);
            var pageStandard = await ProjectVouchers(query).ToPagedResultAsync(request, ct);
            return Result<PagedResult<FinancialVoucherDto>>.Success(pageStandard);
        }, ct);
    }

    public Task<Result<FinancialVoucherSummaryDto>> GetVouchersSummaryAsync(FinancialVoucherFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<FinancialVoucherSummaryDto>(Permissions.Treasury.View) is not null &&
            currentUser.CheckPermission<FinancialVoucherSummaryDto>(Permissions.Sales.View) is not null)
        {
            return Task.FromResult(Result<FinancialVoucherSummaryDto>.Failure("Auth.Forbidden", "Permission 'Treasury.View' or 'Sales.View' is required.", ErrorType.Forbidden));
        }

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.VoucherType == FinancialVoucherType.CustomerCollection)
            {
                var sources = BuildCustomerPaymentsSources(request);
                int count = 0;
                decimal totalAmount = 0m;

                if (sources.Vouchers is not null)
                {
                    count += await sources.Vouchers.CountAsync(ct);
                    totalAmount += await sources.Vouchers.SumAsync(v => (decimal?)v.Amount, ct) ?? 0m;
                }

                if (sources.Invoices is not null)
                {
                    count += await sources.Invoices.CountAsync(ct);
                    totalAmount += await sources.Invoices.SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
                }

                return Result<FinancialVoucherSummaryDto>.Success(new FinancialVoucherSummaryDto(count, totalAmount));
            }

            var query = BuildVouchersQuery(request);
            var countStandard = await query.CountAsync(ct);
            var totalAmountStandard = await query.SumAsync(v => (decimal?)v.Amount, ct) ?? 0m;
            return Result<FinancialVoucherSummaryDto>.Success(new FinancialVoucherSummaryDto(countStandard, totalAmountStandard));
        }, ct);
    }

    public async Task<Result<FinancialVoucherDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<FinancialVoucherDto>(Permissions.Treasury.View) is { } authError)
            return authError;

        var dto = await ProjectVouchers(db.FinancialVouchers.AsNoTracking().Where(v => v.Id == id))
            .FirstOrDefaultAsync(ct);

        return dto is null
            ? Result<FinancialVoucherDto>.Failure("Financial.VoucherNotFound", "Financial voucher not found.", ErrorType.NotFound)
            : Result<FinancialVoucherDto>.Success(dto);
    }

    public Task<Result<FinancialVoucherDto>> CreateAsync(CreateFinancialVoucherRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<FinancialVoucherDto>(Permissions.Treasury.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var refCheck = await ValidateReferencesAsync(request, ct);
            if (refCheck.IsFailure)
                return Result<FinancialVoucherDto>.Failure(refCheck.Error!);

            var numberResult = await ResolveVoucherNumberAsync(request.VoucherNumber, request.VoucherType, request.VoucherDate.Year, ct);
            if (numberResult.IsFailure)
                return Result<FinancialVoucherDto>.Failure(numberResult.Error!);

            var voucher = new FinancialVoucher
            {
                VoucherNumber = numberResult.Value!,
                VoucherDate = request.VoucherDate,
                VoucherType = request.VoucherType,
                Status = DocumentStatus.Draft,
                Amount = decimal.Round(request.Amount, 4, MidpointRounding.AwayFromZero),
                PaymentMethod = request.PaymentMethod,
                AccountType = request.AccountType,
                BankAccountId = request.AccountType == PaymentAccountType.BankAccount ? request.BankAccountId : null,
                DestinationAccountType = request.VoucherType == FinancialVoucherType.AccountTransfer ? request.DestinationAccountType : null,
                DestinationBankAccountId = request.VoucherType == FinancialVoucherType.AccountTransfer && request.DestinationAccountType == PaymentAccountType.BankAccount
                    ? request.DestinationBankAccountId
                    : null,
                AdjustmentDirection = request.VoucherType == FinancialVoucherType.Adjustment ? request.AdjustmentDirection : null,
                ExpenseCategory = request.VoucherType == FinancialVoucherType.ExpensePayment ? request.ExpenseCategory : null,
                CustomerId = request.VoucherType is FinancialVoucherType.CustomerCollection or FinancialVoucherType.CustomerRefund or FinancialVoucherType.CustomerOpeningBalance
                    ? request.CustomerId
                    : null,
                SalesInvoiceId = request.VoucherType == FinancialVoucherType.CustomerCollection ? request.SalesInvoiceId : null,
                SupplierId = request.VoucherType is FinancialVoucherType.SupplierRefund or FinancialVoucherType.SupplierOpeningBalance
                    ? request.SupplierId
                    : null,
                SalesRepresentativeId = request.VoucherType == FinancialVoucherType.ExpensePayment &&
                                        request.ExpenseCategory is FinancialExpenseCategory.Salaries or FinancialExpenseCategory.Incentives
                    ? request.SalesRepresentativeId
                    : null,
                EmployeeId = request.VoucherType == FinancialVoucherType.ExpensePayment &&
                             request.ExpenseCategory is FinancialExpenseCategory.Salaries or FinancialExpenseCategory.Incentives
                    ? request.EmployeeId
                    : null,
                ReferenceNumber = string.IsNullOrWhiteSpace(request.ReferenceNumber) ? null : request.ReferenceNumber.Trim(),
                Description = request.Description.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
            };

            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                db.FinancialVouchers.Add(voucher);
                await db.SaveChangesAsync(innerCt);
                await auditLogger.LogAsync(
                    "Create",
                    nameof(FinancialVoucher),
                    voucher.Id.ToString(),
                    null,
                    new { voucher.VoucherNumber, voucher.VoucherType, voucher.Amount, voucher.CustomerId, voucher.SupplierId },
                    innerCt);
            }, ct);

            return await GetByIdAsync(voucher.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Treasury.Delete) is { } authError)
            return authError;

        var voucher = await db.FinancialVouchers.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (voucher is null)
            return Result.Failure("Financial.VoucherNotFound", "Financial voucher not found.", ErrorType.NotFound);

        if (voucher.Status != DocumentStatus.Draft)
        {
            return Result.Failure(
                "Financial.VoucherImmutable",
                $"Financial voucher '{voucher.VoucherNumber}' is {voucher.Status} and cannot be deleted. Cancel via reversal instead.",
                ErrorType.Validation);
        }

        db.FinancialVouchers.Remove(voucher);
        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("Delete", nameof(FinancialVoucher), id.ToString(), new { voucher.VoucherNumber }, null, ct);

        return Result.Success();
    }

    public async Task<Result<FinancialVoucherDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<FinancialVoucherDto>(Permissions.Treasury.Approve) is { } authError)
            return authError;

        var voucher = await db.FinancialVouchers
            .Include(v => v.Customer)
            .Include(v => v.Supplier)
            .Include(v => v.SalesRepresentative)
            .Include(v => v.Employee)
            .FirstOrDefaultAsync(v => v.Id == id, ct);

        if (voucher is null)
            return Result<FinancialVoucherDto>.Failure("Financial.VoucherNotFound", "Financial voucher not found.", ErrorType.NotFound);

        if (voucher.Status != DocumentStatus.Draft)
        {
            return Result<FinancialVoucherDto>.Failure(
                "Financial.InvalidStatusTransition",
                $"Financial voucher '{voucher.VoucherNumber}' is {voucher.Status} and cannot be approved.",
                ErrorType.Validation);
        }

        db.SetOriginalRowVersion(voucher, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                voucher.MarkApproved(now, actor);
                await db.SaveChangesAsync(innerCt);

                await PostVoucherEffectsAsync(voucher, isReversal: false, innerCt);
                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Approve",
                    nameof(FinancialVoucher),
                    voucher.Id.ToString(),
                    new { Status = DocumentStatus.Draft },
                    new { Status = voucher.Status, voucher.VoucherNumber, voucher.VoucherType, voucher.Amount },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<FinancialVoucherDto>.Failure(ex.Error);
        }
        catch (DomainException ex)
        {
            return Result<FinancialVoucherDto>.Failure("Financial.DomainError", ex.Message, ErrorType.Validation);
        }

        return await GetByIdAsync(voucher.Id, ct);
    }

    public async Task<Result<FinancialVoucherDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<FinancialVoucherDto>(Permissions.Treasury.Cancel) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<FinancialVoucherDto>.Failure("Financial.CancelReasonRequired", "Cancellation reason is required.", ErrorType.Validation);

        var voucher = await db.FinancialVouchers
            .Include(v => v.Customer)
            .Include(v => v.Supplier)
            .Include(v => v.SalesRepresentative)
            .Include(v => v.Employee)
            .FirstOrDefaultAsync(v => v.Id == id, ct);

        if (voucher is null)
            return Result<FinancialVoucherDto>.Failure("Financial.VoucherNotFound", "Financial voucher not found.", ErrorType.NotFound);

        if (voucher.Status != DocumentStatus.Approved)
        {
            return Result<FinancialVoucherDto>.Failure(
                "Financial.InvalidStatusTransition",
                $"Only Approved financial vouchers can be cancelled via reversal. Current status is {voucher.Status}.",
                ErrorType.Validation);
        }

        db.SetOriginalRowVersion(voucher, request.RowVersion);
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                voucher.MarkCancelled(now, actor, request.Reason);
                await db.SaveChangesAsync(innerCt);

                await PostVoucherEffectsAsync(voucher, isReversal: true, innerCt);
                await db.SaveChangesAsync(innerCt);

                await auditLogger.LogAsync(
                    "Cancel",
                    nameof(FinancialVoucher),
                    voucher.Id.ToString(),
                    new { Status = DocumentStatus.Approved },
                    new { Status = voucher.Status, voucher.VoucherNumber, voucher.CancellationReason },
                    innerCt);
            }, ct);
        }
        catch (TransactionAbortException ex)
        {
            return Result<FinancialVoucherDto>.Failure(ex.Error);
        }
        catch (DomainException ex)
        {
            return Result<FinancialVoucherDto>.Failure("Financial.DomainError", ex.Message, ErrorType.Validation);
        }

        return await GetByIdAsync(voucher.Id, ct);
    }

    public Task<Result<ExportFileResponse>> ExportExcelAsync(FinancialVoucherFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        ExportCoreAsync(request, isArabic, isPdf: false, ct);

    public Task<Result<ExportFileResponse>> ExportPdfAsync(FinancialVoucherFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        ExportCoreAsync(request, isArabic, isPdf: true, ct);

    private async Task PostVoucherEffectsAsync(FinancialVoucher voucher, bool isReversal, CancellationToken innerCt)
    {
        var reversalPrefix = isReversal ? "Reversal: " : string.Empty;
        var baseNotes = string.IsNullOrWhiteSpace(voucher.Notes) ? voucher.Description : $"{voucher.Description} ({voucher.Notes})";
        var noteText = $"{reversalPrefix}{baseNotes}";

        switch (voucher.VoucherType)
        {
            case FinancialVoucherType.CustomerCollection:
            {
                var customer = voucher.Customer!;
                if (voucher.SalesInvoiceId.HasValue)
                {
                    var invoice = await db.SalesInvoices.FirstOrDefaultAsync(i => i.Id == voucher.SalesInvoiceId.Value, innerCt);
                    if (invoice is null || invoice.Status != DocumentStatus.Approved)
                        throw new TransactionAbortException(new ApiError("Financial.InvalidSalesInvoice", "Linked sales invoice is missing or no longer Approved.", ErrorType.Validation));

                    if (!isReversal)
                        invoice.ApplyPayment(voucher.Amount);
                    else
                        invoice.ReversePayment(voucher.Amount);

                    if (!noteText.Contains(invoice.InvoiceNumber, StringComparison.OrdinalIgnoreCase))
                        noteText = $"{noteText} [Invoice: {invoice.InvoiceNumber}]";
                }

                var custRes = await customerLedgerService.PostLedgerEntryAsync(
                    customer.Id,
                    CustomerTransactionType.CustomerCollection,
                    voucher.Amount,
                    receivableDelta: isReversal ? voucher.Amount : -voucher.Amount,
                    refundPayableDelta: 0m,
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    innerCt);
                if (custRes.IsFailure)
                    throw new TransactionAbortException(custRes.Error!);

                await PostAccountOrAbortAsync(new FinancialMovementRequest(
                    voucher.VoucherDate,
                    FinancialTransactionType.CustomerCollection,
                    isReversal ? FinancialTransactionDirection.Outflow : FinancialTransactionDirection.Inflow,
                    voucher.AccountType!.Value,
                    voucher.BankAccountId,
                    null,
                    voucher.PaymentMethod,
                    voucher.Amount,
                    "Customer",
                    customer.Id,
                    customer.NameAr,
                    customer.NameEn,
                    nameof(FinancialVoucher),
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    AccountLeg: 1,
                    RequireRegisteredActiveBank: true), innerCt);
                break;
            }

            case FinancialVoucherType.CustomerRefund:
            {
                var customer = voucher.Customer!;
                var custRes = await customerLedgerService.PostLedgerEntryAsync(
                    customer.Id,
                    CustomerTransactionType.CustomerRefund,
                    voucher.Amount,
                    receivableDelta: 0m,
                    refundPayableDelta: isReversal ? voucher.Amount : -voucher.Amount,
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    innerCt);
                if (custRes.IsFailure)
                    throw new TransactionAbortException(custRes.Error!);

                await PostAccountOrAbortAsync(new FinancialMovementRequest(
                    voucher.VoucherDate,
                    FinancialTransactionType.CustomerRefund,
                    isReversal ? FinancialTransactionDirection.Inflow : FinancialTransactionDirection.Outflow,
                    voucher.AccountType!.Value,
                    voucher.BankAccountId,
                    null,
                    voucher.PaymentMethod,
                    voucher.Amount,
                    "Customer",
                    customer.Id,
                    customer.NameAr,
                    customer.NameEn,
                    nameof(FinancialVoucher),
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    AccountLeg: 1,
                    RequireRegisteredActiveBank: true), innerCt);
                break;
            }

            case FinancialVoucherType.SupplierRefund:
            {
                var supplier = voucher.Supplier!;
                var suppRes = await supplierLedgerService.PostLedgerEntryAsync(
                    supplier.Id,
                    SupplierTransactionType.SupplierRefund,
                    voucher.Amount,
                    payableDelta: 0m,
                    refundReceivableDelta: isReversal ? voucher.Amount : -voucher.Amount,
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    innerCt);
                if (suppRes.IsFailure)
                    throw new TransactionAbortException(suppRes.Error!);

                await PostAccountOrAbortAsync(new FinancialMovementRequest(
                    voucher.VoucherDate,
                    FinancialTransactionType.SupplierRefund,
                    isReversal ? FinancialTransactionDirection.Outflow : FinancialTransactionDirection.Inflow,
                    voucher.AccountType!.Value,
                    voucher.BankAccountId,
                    null,
                    voucher.PaymentMethod,
                    voucher.Amount,
                    "Supplier",
                    supplier.Id,
                    supplier.NameAr,
                    supplier.NameEn,
                    nameof(FinancialVoucher),
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    AccountLeg: 1,
                    RequireRegisteredActiveBank: true), innerCt);
                break;
            }

            case FinancialVoucherType.ExpensePayment:
            case FinancialVoucherType.TreasuryOpeningBalance:
            case FinancialVoucherType.Adjustment:
            {
                var txType = voucher.VoucherType switch
                {
                    FinancialVoucherType.ExpensePayment => FinancialTransactionType.ExpensePayment,
                    FinancialVoucherType.TreasuryOpeningBalance => FinancialTransactionType.OpeningBalance,
                    _ => voucher.AdjustmentDirection == FinancialTransactionDirection.Inflow
                        ? FinancialTransactionType.AdjustmentIn
                        : FinancialTransactionType.AdjustmentOut
                };

                var normalDir = voucher.VoucherType switch
                {
                    FinancialVoucherType.ExpensePayment => FinancialTransactionDirection.Outflow,
                    FinancialVoucherType.TreasuryOpeningBalance => FinancialTransactionDirection.Inflow,
                    _ => voucher.AdjustmentDirection!.Value
                };

                var effectiveDir = isReversal
                    ? (normalDir == FinancialTransactionDirection.Inflow ? FinancialTransactionDirection.Outflow : FinancialTransactionDirection.Inflow)
                    : normalDir;

                string? relatedPartyType = null;
                int? relatedPartyId = null;
                string? relatedPartyNameAr = null;
                string? relatedPartyNameEn = null;

                if (voucher.VoucherType == FinancialVoucherType.ExpensePayment)
                {
                    if (voucher.SalesRepresentative is not null)
                    {
                        relatedPartyType = "SalesRepresentative";
                        relatedPartyId = voucher.SalesRepresentative.Id;
                        relatedPartyNameAr = voucher.SalesRepresentative.NameAr;
                        relatedPartyNameEn = voucher.SalesRepresentative.NameEn;
                    }
                    else if (voucher.Employee is not null)
                    {
                        relatedPartyType = "Employee";
                        relatedPartyId = voucher.Employee.Id;
                        relatedPartyNameAr = voucher.Employee.NameAr;
                        relatedPartyNameEn = voucher.Employee.NameEn;
                    }
                }

                await PostAccountOrAbortAsync(new FinancialMovementRequest(
                    voucher.VoucherDate,
                    txType,
                    effectiveDir,
                    voucher.AccountType!.Value,
                    voucher.BankAccountId,
                    null,
                    voucher.PaymentMethod,
                    voucher.Amount,
                    relatedPartyType,
                    relatedPartyId,
                    relatedPartyNameAr,
                    relatedPartyNameEn,
                    nameof(FinancialVoucher),
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    AccountLeg: 1,
                    RequireRegisteredActiveBank: true), innerCt);
                break;
            }

            case FinancialVoucherType.CustomerOpeningBalance:
            {
                var customer = voucher.Customer!;
                var custRes = await customerLedgerService.PostLedgerEntryAsync(
                    customer.Id,
                    CustomerTransactionType.OpeningBalance,
                    voucher.Amount,
                    receivableDelta: isReversal ? -voucher.Amount : voucher.Amount,
                    refundPayableDelta: 0m,
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    innerCt);
                if (custRes.IsFailure)
                    throw new TransactionAbortException(custRes.Error!);
                break;
            }

            case FinancialVoucherType.SupplierOpeningBalance:
            {
                var supplier = voucher.Supplier!;
                var suppRes = await supplierLedgerService.PostLedgerEntryAsync(
                    supplier.Id,
                    SupplierTransactionType.OpeningBalance,
                    voucher.Amount,
                    payableDelta: isReversal ? -voucher.Amount : voucher.Amount,
                    refundReceivableDelta: 0m,
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    innerCt);
                if (suppRes.IsFailure)
                    throw new TransactionAbortException(suppRes.Error!);
                break;
            }

            case FinancialVoucherType.AccountTransfer:
            {
                await PostAccountOrAbortAsync(new FinancialMovementRequest(
                    voucher.VoucherDate,
                    FinancialTransactionType.AccountTransfer,
                    isReversal ? FinancialTransactionDirection.Inflow : FinancialTransactionDirection.Outflow,
                    voucher.AccountType!.Value,
                    voucher.BankAccountId,
                    null,
                    voucher.PaymentMethod,
                    voucher.Amount,
                    null,
                    null,
                    null,
                    null,
                    nameof(FinancialVoucher),
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    AccountLeg: 1,
                    RequireRegisteredActiveBank: true), innerCt);

                await PostAccountOrAbortAsync(new FinancialMovementRequest(
                    voucher.VoucherDate,
                    FinancialTransactionType.AccountTransfer,
                    isReversal ? FinancialTransactionDirection.Outflow : FinancialTransactionDirection.Inflow,
                    voucher.DestinationAccountType!.Value,
                    voucher.DestinationBankAccountId,
                    null,
                    voucher.PaymentMethod,
                    voucher.Amount,
                    null,
                    null,
                    null,
                    null,
                    nameof(FinancialVoucher),
                    voucher.Id,
                    voucher.VoucherNumber,
                    isReversal,
                    noteText,
                    AccountLeg: 2,
                    RequireRegisteredActiveBank: true), innerCt);
                break;
            }
        }
    }

    private async Task PostAccountOrAbortAsync(FinancialMovementRequest movement, CancellationToken ct)
    {
        var result = await financialPostingService.PostAccountMovementAsync(movement, ct);
        if (result.IsFailure)
            throw new TransactionAbortException(result.Error!);
    }

    private async Task<Result> ValidateReferencesAsync(CreateFinancialVoucherRequest request, CancellationToken ct)
    {
        if (request.AccountType == PaymentAccountType.BankAccount && request.BankAccountId.HasValue)
        {
            var bankExists = await db.BankAccounts.AnyAsync(b => b.Id == request.BankAccountId.Value && b.IsActive, ct);
            if (!bankExists)
                return Result.Failure("Financial.InvalidBankAccount", "Selected bank account was not found or is inactive.", ErrorType.Validation);
        }

        if (request.VoucherType == FinancialVoucherType.AccountTransfer &&
            request.DestinationAccountType == PaymentAccountType.BankAccount &&
            request.DestinationBankAccountId.HasValue)
        {
            var destExists = await db.BankAccounts.AnyAsync(b => b.Id == request.DestinationBankAccountId.Value && b.IsActive, ct);
            if (!destExists)
                return Result.Failure("Financial.InvalidDestinationBank", "Destination bank account was not found or is inactive.", ErrorType.Validation);
        }

        if (request.CustomerId.HasValue &&
            request.VoucherType is FinancialVoucherType.CustomerCollection or FinancialVoucherType.CustomerRefund or FinancialVoucherType.CustomerOpeningBalance)
        {
            var custExists = await db.Customers.AnyAsync(c => c.Id == request.CustomerId.Value, ct);
            if (!custExists)
                return Result.Failure("Financial.InvalidCustomer", "Selected customer was not found.", ErrorType.Validation);

            if (request.VoucherType == FinancialVoucherType.CustomerCollection)
            {
                var bal = await db.CustomerBalances.AsNoTracking()
                    .Where(b => b.CustomerId == request.CustomerId.Value)
                    .Select(b => new { b.ReceivableBalance })
                    .FirstOrDefaultAsync(ct);

                var receivable = bal?.ReceivableBalance ?? 0m;
                if (request.Amount > receivable)
                {
                    return Result.Failure(
                        "Financial.CollectionExceedsReceivable",
                        $"Collection amount ({request.Amount:N4}) exceeds customer receivable balance ({receivable:N4}).",
                        ErrorType.Validation);
                }

                if (request.SalesInvoiceId.HasValue)
                {
                    var inv = await db.SalesInvoices.AsNoTracking()
                        .Where(i => i.Id == request.SalesInvoiceId.Value)
                        .Select(i => new { i.CustomerId, i.Status, i.RemainingAmount, i.InvoiceNumber })
                        .FirstOrDefaultAsync(ct);

                    if (inv is null || inv.Status != DocumentStatus.Approved || inv.CustomerId != request.CustomerId.Value)
                        return Result.Failure("Financial.InvalidSalesInvoice", "Linked sales invoice is invalid or does not belong to the selected customer.", ErrorType.Validation);

                    if (request.Amount > inv.RemainingAmount)
                    {
                        return Result.Failure(
                            "Financial.CollectionExceedsInvoiceRemaining",
                            $"Collection amount ({request.Amount:N4}) exceeds remaining balance ({inv.RemainingAmount:N4}) on invoice '{inv.InvoiceNumber}'.",
                            ErrorType.Validation);
                    }
                }
            }
            else if (request.VoucherType == FinancialVoucherType.CustomerRefund)
            {
                var refundPayable = await db.CustomerBalances.AsNoTracking()
                    .Where(b => b.CustomerId == request.CustomerId.Value)
                    .Select(b => b.RefundPayableBalance)
                    .FirstOrDefaultAsync(ct);

                if (request.Amount > refundPayable)
                {
                    return Result.Failure(
                        "Financial.RefundExceedsCustomerPayable",
                        $"Refund amount ({request.Amount:N4}) exceeds customer refundable balance ({refundPayable:N4}).",
                        ErrorType.Validation);
                }
            }
        }

        if (request.SupplierId.HasValue &&
            request.VoucherType is FinancialVoucherType.SupplierRefund or FinancialVoucherType.SupplierOpeningBalance)
        {
            var suppExists = await db.Suppliers.AnyAsync(s => s.Id == request.SupplierId.Value, ct);
            if (!suppExists)
                return Result.Failure("Financial.InvalidSupplier", "Selected supplier was not found.", ErrorType.Validation);

            if (request.VoucherType == FinancialVoucherType.SupplierRefund)
            {
                var refundReceivable = await db.SupplierBalances.AsNoTracking()
                    .Where(b => b.SupplierId == request.SupplierId.Value)
                    .Select(b => b.RefundReceivableBalance)
                    .FirstOrDefaultAsync(ct);

                if (request.Amount > refundReceivable)
                {
                    return Result.Failure(
                        "Financial.RefundExceedsSupplierReceivable",
                        $"Supplier refund ({request.Amount:N4}) exceeds supplier refund receivable ({refundReceivable:N4}).",
                        ErrorType.Validation);
                }
            }
        }

        if (request.VoucherType == FinancialVoucherType.ExpensePayment &&
            request.ExpenseCategory is FinancialExpenseCategory.Salaries or FinancialExpenseCategory.Incentives)
        {
            if (request.SalesRepresentativeId.HasValue)
            {
                var repActive = await db.SalesRepresentatives.AnyAsync(r => r.Id == request.SalesRepresentativeId.Value && r.IsActive, ct);
                if (!repActive)
                    return Result.Failure("Financial.InvalidSalesRepresentative", "Selected sales representative was not found or is inactive.", ErrorType.Validation);
            }

            if (request.EmployeeId.HasValue)
            {
                var empActive = await db.Employees.AnyAsync(e => e.Id == request.EmployeeId.Value && e.IsActive, ct);
                if (!empActive)
                    return Result.Failure("Financial.InvalidEmployee", "Selected employee was not found or is inactive.", ErrorType.Validation);
            }
        }

        return Result.Success();
    }

    private async Task<Result<string>> ResolveVoucherNumberAsync(string? requestedNumber, FinancialVoucherType type, int year, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(requestedNumber))
        {
            var trimmed = requestedNumber.Trim();
            if (await db.FinancialVouchers.AnyAsync(v => v.VoucherNumber == trimmed, ct))
                return Result<string>.Failure("Financial.DuplicateVoucherNumber", $"Voucher number '{trimmed}' already exists.", ErrorType.Conflict);
            return Result<string>.Success(trimmed);
        }

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var rawPrefix = type is FinancialVoucherType.CustomerCollection or FinancialVoucherType.SupplierRefund or FinancialVoucherType.TreasuryOpeningBalance
            ? runtime.ReceiptPrefix
            : type is FinancialVoucherType.ExpensePayment or FinancialVoucherType.CustomerRefund
                ? runtime.PaymentPrefix
                : "FIN-";

        var prefix = runtime.IncludeYearInDocumentNumber ? $"{rawPrefix}{year}-" : rawPrefix;
        var count = await db.FinancialVouchers.CountAsync(v => v.VoucherNumber.StartsWith(prefix), ct);
        for (var attempt = 1; attempt <= 20; attempt++)
        {
            var candidate = $"{prefix}{(count + attempt).ToString($"D{runtime.DocumentSequenceDigits}")}";
            if (!await db.FinancialVouchers.AnyAsync(v => v.VoucherNumber == candidate, ct))
                return Result<string>.Success(candidate);
        }

        return Result<string>.Success($"{prefix}{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}");
    }

    private IQueryable<FinancialVoucher> BuildVouchersQuery(FinancialVoucherFilterRequest request)
    {
        var query = db.FinancialVouchers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(v =>
                v.VoucherNumber.Contains(term) ||
                v.Description.Contains(term) ||
                (v.Customer != null && (v.Customer.NameAr.Contains(term) || v.Customer.NameEn.Contains(term))) ||
                (v.Supplier != null && (v.Supplier.NameAr.Contains(term) || v.Supplier.NameEn.Contains(term))) ||
                (v.SalesRepresentative != null && (v.SalesRepresentative.NameAr.Contains(term) || v.SalesRepresentative.NameEn.Contains(term))) ||
                (v.Employee != null && (v.Employee.NameAr.Contains(term) || v.Employee.NameEn.Contains(term))));
        }

        if (request.VoucherType.HasValue)
            query = query.Where(v => v.VoucherType == request.VoucherType.Value);
        if (request.Status.HasValue)
            query = query.Where(v => v.Status == request.Status.Value);
        if (request.AccountType.HasValue)
            query = query.Where(v => v.AccountType == request.AccountType.Value);
        if (request.BankAccountId.HasValue)
            query = query.Where(v => v.BankAccountId == request.BankAccountId.Value || v.DestinationBankAccountId == request.BankAccountId.Value);
        if (request.CustomerId.HasValue)
            query = query.Where(v => v.CustomerId == request.CustomerId.Value);
        if (request.SupplierId.HasValue)
            query = query.Where(v => v.SupplierId == request.SupplierId.Value);
        if (request.SalesRepresentativeId.HasValue)
            query = query.Where(v => v.SalesRepresentativeId == request.SalesRepresentativeId.Value);
        if (request.EmployeeId.HasValue)
            query = query.Where(v => v.EmployeeId == request.EmployeeId.Value);
        if (request.FromDate.HasValue)
            query = query.Where(v => v.VoucherDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            query = query.Where(v => v.VoucherDate <= request.ToDate.Value);
        if (request.PaymentMethod.HasValue)
            query = query.Where(v => v.PaymentMethod == request.PaymentMethod.Value);
        if (!string.IsNullOrWhiteSpace(request.ReferenceNumber))
        {
            var refTerm = request.ReferenceNumber.Trim();
            query = query.Where(v => v.ReferenceNumber != null && v.ReferenceNumber.Contains(refTerm));
        }

        var desc = string.IsNullOrWhiteSpace(request.SortBy) || request.SortDescending;
        return (request.SortBy ?? string.Empty).ToLowerInvariant() switch
        {
            "amount" => desc ? query.OrderByDescending(v => v.Amount).ThenByDescending(v => v.Id) : query.OrderBy(v => v.Amount).ThenBy(v => v.Id),
            "number" => desc ? query.OrderByDescending(v => v.VoucherNumber).ThenByDescending(v => v.Id) : query.OrderBy(v => v.VoucherNumber).ThenBy(v => v.Id),
            _ => desc ? query.OrderByDescending(v => v.VoucherDate).ThenByDescending(v => v.Id) : query.OrderBy(v => v.VoucherDate).ThenBy(v => v.Id)
        };
    }

    private sealed class InvoicePaymentRow
    {
        public int FtId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateOnly TransactionDate { get; set; }
        public DateTimeOffset TransactionDateUtc { get; set; }
        public DocumentStatus Status { get; set; }
        public decimal Amount { get; set; }
        public PaymentMethod PaymentMethod { get; set; }
        public PaymentAccountType AccountType { get; set; }
        public int? BankAccountId { get; set; }
        public string? AccountNameAr { get; set; }
        public string? AccountNameEn { get; set; }
        public int CustomerId { get; set; }
        public string? CustomerNameAr { get; set; }
        public string? CustomerNameEn { get; set; }
        public int InvoiceId { get; set; }
        public string? Notes { get; set; }
        public string? Username { get; set; }
        public DateTimeOffset? ApprovedAtUtc { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTimeOffset? CancelledAtUtc { get; set; }
        public string? CancelledBy { get; set; }
        public string? CancellationReason { get; set; }
        public byte[]? RowVersion { get; set; }
        public SalesPaymentType PaymentType { get; set; }
        public decimal GrandTotal { get; set; }
        public decimal RemainingAmount { get; set; }
    }

    private sealed record CustomerPaymentSources(IQueryable<FinancialVoucher>? Vouchers, IQueryable<InvoicePaymentRow>? Invoices);

    private CustomerPaymentSources BuildCustomerPaymentsSources(FinancialVoucherFilterRequest request)
    {
        var pst = !string.IsNullOrWhiteSpace(request.PaymentSourceType)
            ? request.PaymentSourceType.Trim().ToUpperInvariant()
            : null;

        IQueryable<FinancialVoucher>? vouchersQuery = null;
        if (pst is null or "ALL" or "COLLECTION_VOUCHER" or "1")
        {
            var q = db.FinancialVouchers.AsNoTracking()
                .Include(v => v.BankAccount)
                .Include(v => v.Customer)
                .Include(v => v.SalesInvoice)
                .Where(v => v.VoucherType == FinancialVoucherType.CustomerCollection);

            if (request.Status.HasValue)
                q = q.Where(v => v.Status == request.Status.Value);
            else
                q = q.Where(v => v.Status != DocumentStatus.Cancelled);

            if (request.CustomerId.HasValue)
                q = q.Where(v => v.CustomerId == request.CustomerId.Value);

            if (request.FromDate.HasValue)
                q = q.Where(v => v.VoucherDate >= request.FromDate.Value);

            if (request.ToDate.HasValue)
                q = q.Where(v => v.VoucherDate <= request.ToDate.Value);

            if (request.PaymentMethod.HasValue)
                q = q.Where(v => v.PaymentMethod == request.PaymentMethod.Value);

            if (request.AccountType.HasValue)
                q = q.Where(v => v.AccountType == request.AccountType.Value);

            if (request.BankAccountId.HasValue)
                q = q.Where(v => v.BankAccountId == request.BankAccountId.Value || v.DestinationBankAccountId == request.BankAccountId.Value);

            if (!string.IsNullOrWhiteSpace(request.ReferenceNumber))
            {
                var refTerm = request.ReferenceNumber.Trim();
                q = q.Where(v => (v.ReferenceNumber != null && v.ReferenceNumber.Contains(refTerm)) ||
                                 (v.SalesInvoice != null && v.SalesInvoice.InvoiceNumber.Contains(refTerm)));
            }

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                q = q.Where(v =>
                    v.VoucherNumber.Contains(term) ||
                    v.Description.Contains(term) ||
                    (v.Customer != null && (v.Customer.NameAr.Contains(term) || v.Customer.NameEn.Contains(term))) ||
                    (v.SalesInvoice != null && v.SalesInvoice.InvoiceNumber.Contains(term)));
            }

            vouchersQuery = q;
        }

        IQueryable<InvoicePaymentRow>? invoicesJoinQuery = null;
        if (pst is null or "ALL" or "CASH_INVOICE" or "PARTIAL_INVOICE" or "2" or "3")
        {
            var txQuery = db.FinancialTransactions.AsNoTracking()
                .Where(ft => ft.ReferenceType == "SalesInvoice" &&
                             ft.TransactionType == FinancialTransactionType.SalesReceipt &&
                             !ft.IsReversal);

            IQueryable<SalesInvoice> invoiceQuery = db.SalesInvoices.AsNoTracking().Include(i => i.Customer);

            if (!currentUser.CanAccessAllWarehouses)
            {
                var allowed = currentUser.AllowedWarehouseIds;
                invoiceQuery = invoiceQuery.Where(i => allowed.Contains(i.WarehouseId));
            }

            if (request.Status.HasValue)
                invoiceQuery = invoiceQuery.Where(i => i.Status == request.Status.Value);
            else
                invoiceQuery = invoiceQuery.Where(i => i.Status == DocumentStatus.Approved);

            if (pst is "CASH_INVOICE" or "2")
                invoiceQuery = invoiceQuery.Where(i => i.PaymentType == SalesPaymentType.Cash);
            else if (pst is "PARTIAL_INVOICE" or "3")
                invoiceQuery = invoiceQuery.Where(i => i.PaymentType == SalesPaymentType.Partial);

            if (request.CustomerId.HasValue)
                invoiceQuery = invoiceQuery.Where(i => i.CustomerId == request.CustomerId.Value);

            if (request.FromDate.HasValue)
                txQuery = txQuery.Where(ft => ft.TransactionDate >= request.FromDate.Value);

            if (request.ToDate.HasValue)
                txQuery = txQuery.Where(ft => ft.TransactionDate <= request.ToDate.Value);

            if (request.PaymentMethod.HasValue)
                txQuery = txQuery.Where(ft => ft.PaymentMethod == request.PaymentMethod.Value);

            if (request.AccountType.HasValue)
                txQuery = txQuery.Where(ft => ft.AccountType == request.AccountType.Value);

            if (request.BankAccountId.HasValue)
                txQuery = txQuery.Where(ft => ft.BankAccountId == request.BankAccountId.Value);

            if (!string.IsNullOrWhiteSpace(request.ReferenceNumber))
            {
                var refTerm = request.ReferenceNumber.Trim();
                invoiceQuery = invoiceQuery.Where(i => i.InvoiceNumber.Contains(refTerm) || (i.PaymentReference != null && i.PaymentReference.Contains(refTerm)));
            }

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                invoiceQuery = invoiceQuery.Where(i =>
                    i.InvoiceNumber.Contains(term) ||
                    (i.Customer != null && (i.Customer.NameAr.Contains(term) || i.Customer.NameEn.Contains(term))));
            }

            invoicesJoinQuery = txQuery.Join(
                invoiceQuery,
                ft => ft.ReferenceId,
                si => si.Id,
                (ft, si) => new InvoicePaymentRow
                {
                    FtId = ft.Id,
                    InvoiceNumber = si.InvoiceNumber,
                    TransactionDate = ft.TransactionDate,
                    TransactionDateUtc = ft.TransactionDateUtc,
                    Status = si.Status,
                    Amount = ft.Amount,
                    PaymentMethod = ft.PaymentMethod,
                    AccountType = ft.AccountType,
                    BankAccountId = ft.BankAccountId,
                    AccountNameAr = ft.AccountNameAr,
                    AccountNameEn = ft.AccountNameEn,
                    CustomerId = si.CustomerId,
                    CustomerNameAr = si.Customer != null ? si.Customer.NameAr : ft.RelatedPartyNameAr,
                    CustomerNameEn = si.Customer != null ? si.Customer.NameEn : ft.RelatedPartyNameEn,
                    InvoiceId = si.Id,
                    Notes = ft.Notes,
                    Username = ft.Username,
                    ApprovedAtUtc = si.ApprovedAtUtc,
                    ApprovedBy = si.ApprovedBy,
                    CancelledAtUtc = si.CancelledAtUtc,
                    CancelledBy = si.CancelledBy,
                    CancellationReason = si.CancellationReason,
                    RowVersion = si.RowVersion,
                    PaymentType = si.PaymentType,
                    GrandTotal = si.GrandTotal,
                    RemainingAmount = si.RemainingAmount
                });
        }

        return new CustomerPaymentSources(vouchersQuery, invoicesJoinQuery);
    }

    private static IQueryable<FinancialVoucher> OrderCustomerVouchers(IQueryable<FinancialVoucher> query, string? sortBy, bool sortDescending)
    {
        var desc = string.IsNullOrWhiteSpace(sortBy) || sortDescending;
        return (sortBy ?? string.Empty).ToLowerInvariant() switch
        {
            "amount" => desc ? query.OrderByDescending(v => v.Amount).ThenByDescending(v => v.Id) : query.OrderBy(v => v.Amount).ThenBy(v => v.Id),
            "number" or "vouchernumber" => desc ? query.OrderByDescending(v => v.VoucherNumber).ThenByDescending(v => v.Id) : query.OrderBy(v => v.VoucherNumber).ThenBy(v => v.Id),
            "customer" => desc ? query.OrderByDescending(v => v.Customer != null ? v.Customer.NameAr : string.Empty).ThenByDescending(v => v.Id) : query.OrderBy(v => v.Customer != null ? v.Customer.NameAr : string.Empty).ThenBy(v => v.Id),
            _ => desc ? query.OrderByDescending(v => v.VoucherDate).ThenByDescending(v => v.Id) : query.OrderBy(v => v.VoucherDate).ThenBy(v => v.Id)
        };
    }

    private static IQueryable<InvoicePaymentRow> OrderInvoicePayments(IQueryable<InvoicePaymentRow> query, string? sortBy, bool sortDescending)
    {
        var desc = string.IsNullOrWhiteSpace(sortBy) || sortDescending;
        return (sortBy ?? string.Empty).ToLowerInvariant() switch
        {
            "amount" => desc ? query.OrderByDescending(x => x.Amount).ThenByDescending(x => x.FtId) : query.OrderBy(x => x.Amount).ThenBy(x => x.FtId),
            "number" or "vouchernumber" => desc ? query.OrderByDescending(x => x.InvoiceNumber).ThenByDescending(x => x.FtId) : query.OrderBy(x => x.InvoiceNumber).ThenBy(x => x.FtId),
            "customer" => desc ? query.OrderByDescending(x => x.CustomerNameAr).ThenByDescending(x => x.FtId) : query.OrderBy(x => x.CustomerNameAr).ThenBy(x => x.FtId),
            _ => desc ? query.OrderByDescending(x => x.TransactionDate).ThenByDescending(x => x.FtId) : query.OrderBy(x => x.TransactionDate).ThenBy(x => x.FtId)
        };
    }

    private static IQueryable<FinancialVoucherDto> ProjectCustomerVouchers(IQueryable<FinancialVoucher> query) =>
        query.Select(v => new FinancialVoucherDto(
            v.Id,
            v.VoucherNumber,
            v.VoucherDate,
            v.VoucherType,
            v.Status,
            v.Amount,
            v.PaymentMethod,
            v.AccountType,
            v.BankAccountId,
            v.BankAccount != null ? v.BankAccount.BankNameAr : null,
            v.BankAccount != null ? v.BankAccount.BankNameEn : null,
            v.DestinationAccountType,
            v.DestinationBankAccountId,
            v.DestinationBankAccount != null ? v.DestinationBankAccount.BankNameAr : null,
            v.DestinationBankAccount != null ? v.DestinationBankAccount.BankNameEn : null,
            v.AdjustmentDirection,
            v.ExpenseCategory,
            v.CustomerId,
            v.Customer != null ? v.Customer.NameAr : null,
            v.Customer != null ? v.Customer.NameEn : null,
            v.SalesInvoiceId,
            v.SalesInvoice != null ? v.SalesInvoice.InvoiceNumber : null,
            v.SupplierId,
            v.Supplier != null ? v.Supplier.NameAr : null,
            v.Supplier != null ? v.Supplier.NameEn : null,
            v.ReferenceNumber,
            v.Description,
            v.Notes,
            v.CreatedAtUtc,
            v.CreatedBy,
            v.ApprovedAtUtc,
            v.ApprovedBy,
            v.CancelledAtUtc,
            v.CancelledBy,
            v.CancellationReason,
            v.RowVersion,
            "COLLECTION_VOUCHER",
            "سند تحصيل",
            "Collection Voucher",
            v.SalesInvoice != null ? (decimal?)v.SalesInvoice.GrandTotal : null,
            v.SalesInvoice != null ? (decimal?)v.SalesInvoice.RemainingAmount : null,
            v.SalesRepresentativeId,
            v.SalesRepresentative != null ? v.SalesRepresentative.NameAr : null,
            v.SalesRepresentative != null ? v.SalesRepresentative.NameEn : null,
            v.EmployeeId,
            v.Employee != null ? v.Employee.NameAr : null,
            v.Employee != null ? v.Employee.NameEn : null));

    private static IQueryable<FinancialVoucherDto> ProjectInvoicePayments(IQueryable<InvoicePaymentRow> query) =>
        query.Select(x => new FinancialVoucherDto(
            -x.FtId,
            x.InvoiceNumber,
            x.TransactionDate,
            FinancialVoucherType.CustomerCollection,
            x.Status,
            x.Amount,
            x.PaymentMethod,
            x.AccountType,
            x.BankAccountId,
            x.AccountNameAr,
            x.AccountNameEn,
            null,
            null,
            null,
            null,
            null,
            null,
            x.CustomerId,
            x.CustomerNameAr,
            x.CustomerNameEn,
            x.InvoiceId,
            x.InvoiceNumber,
            null,
            null,
            null,
            x.InvoiceNumber,
            x.PaymentType == SalesPaymentType.Cash ? "سداد فاتورة كاش " + x.InvoiceNumber : "سداد دفعة لفاتورة جزئية " + x.InvoiceNumber,
            x.Notes,
            x.TransactionDateUtc,
            x.Username,
            x.ApprovedAtUtc,
            x.ApprovedBy,
            x.CancelledAtUtc,
            x.CancelledBy,
            x.CancellationReason,
            x.RowVersion ?? Array.Empty<byte>(),
            x.PaymentType == SalesPaymentType.Cash ? "CASH_INVOICE" : "PARTIAL_INVOICE",
            x.PaymentType == SalesPaymentType.Cash ? "فاتورة كاش" : "دفعة فاتورة جزئية",
            x.PaymentType == SalesPaymentType.Cash ? "Cash Invoice" : "Partial Invoice",
            x.GrandTotal,
            x.RemainingAmount,
            null,
            null,
            null,
            null,
            null,
            null));

    private static IEnumerable<FinancialVoucherDto> SortMemoryVouchers(IEnumerable<FinancialVoucherDto> items, string? sortBy, bool desc)
    {
        return (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "amount" or "paidamount" => desc ? items.OrderByDescending(v => v.Amount).ThenByDescending(v => v.VoucherDate).ThenByDescending(v => Math.Abs(v.Id)) : items.OrderBy(v => v.Amount).ThenBy(v => v.VoucherDate).ThenBy(v => Math.Abs(v.Id)),
            "vouchernumber" or "num" or "number" => desc ? items.OrderByDescending(v => v.VoucherNumber).ThenByDescending(v => Math.Abs(v.Id)) : items.OrderBy(v => v.VoucherNumber).ThenBy(v => Math.Abs(v.Id)),
            "customer" or "cust" => desc ? items.OrderByDescending(v => v.CustomerNameAr ?? v.CustomerNameEn).ThenByDescending(v => Math.Abs(v.Id)) : items.OrderBy(v => v.CustomerNameAr ?? v.CustomerNameEn).ThenBy(v => Math.Abs(v.Id)),
            _ => desc ? items.OrderByDescending(v => v.VoucherDate).ThenByDescending(v => Math.Abs(v.Id)) : items.OrderBy(v => v.VoucherDate).ThenBy(v => Math.Abs(v.Id))
        };
    }

    private static IQueryable<FinancialVoucherDto> ProjectVouchers(IQueryable<FinancialVoucher> query) =>
        query.Select(v => new FinancialVoucherDto(
            v.Id,
            v.VoucherNumber,
            v.VoucherDate,
            v.VoucherType,
            v.Status,
            v.Amount,
            v.PaymentMethod,
            v.AccountType,
            v.BankAccountId,
            v.BankAccount != null ? v.BankAccount.BankNameAr : null,
            v.BankAccount != null ? v.BankAccount.BankNameEn : null,
            v.DestinationAccountType,
            v.DestinationBankAccountId,
            v.DestinationBankAccount != null ? v.DestinationBankAccount.BankNameAr : null,
            v.DestinationBankAccount != null ? v.DestinationBankAccount.BankNameEn : null,
            v.AdjustmentDirection,
            v.ExpenseCategory,
            v.CustomerId,
            v.Customer != null ? v.Customer.NameAr : null,
            v.Customer != null ? v.Customer.NameEn : null,
            v.SalesInvoiceId,
            v.SalesInvoice != null ? v.SalesInvoice.InvoiceNumber : null,
            v.SupplierId,
            v.Supplier != null ? v.Supplier.NameAr : null,
            v.Supplier != null ? v.Supplier.NameEn : null,
            v.ReferenceNumber,
            v.Description,
            v.Notes,
            v.CreatedAtUtc,
            v.CreatedBy,
            v.ApprovedAtUtc,
            v.ApprovedBy,
            v.CancelledAtUtc,
            v.CancelledBy,
            v.CancellationReason,
            v.RowVersion,
            v.VoucherType == FinancialVoucherType.CustomerCollection ? "COLLECTION_VOUCHER" : null,
            v.VoucherType == FinancialVoucherType.CustomerCollection ? "سند تحصيل" : null,
            v.VoucherType == FinancialVoucherType.CustomerCollection ? "Collection Voucher" : null,
            v.SalesInvoice != null ? (decimal?)v.SalesInvoice.GrandTotal : null,
            v.SalesInvoice != null ? (decimal?)v.SalesInvoice.RemainingAmount : null,
            v.SalesRepresentativeId,
            v.SalesRepresentative != null ? v.SalesRepresentative.NameAr : null,
            v.SalesRepresentative != null ? v.SalesRepresentative.NameEn : null,
            v.EmployeeId,
            v.Employee != null ? v.Employee.NameAr : null,
            v.Employee != null ? v.Employee.NameEn : null));

    private async Task<Result<ExportFileResponse>> ExportCoreAsync(FinancialVoucherFilterRequest request, bool isArabic, bool isPdf, CancellationToken ct)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Treasury.Export) is not null &&
            currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is not null)
        {
            return Result<ExportFileResponse>.Failure("Auth.Forbidden", "Permission 'Treasury.Export' or 'Sales.Export' is required.", ErrorType.Forbidden);
        }

        List<FinancialVoucherDto> rows;
        bool isCustCollection = request.VoucherType == FinancialVoucherType.CustomerCollection;
        if (isCustCollection)
        {
            var isDesc = string.IsNullOrWhiteSpace(request.SortBy) || request.SortDescending;
            var (s1, s2) = BuildCustomerPaymentsSources(request);
            List<FinancialVoucherDto> allRows = [];
            if (s1 is not null)
            {
                var ordered1 = OrderCustomerVouchers(s1, request.SortBy, isDesc);
                var r1 = await ProjectCustomerVouchers(ordered1).Take(MaxExportRows).ToListAsync(ct);
                allRows.AddRange(r1);
            }
            if (s2 is not null)
            {
                var ordered2 = OrderInvoicePayments(s2, request.SortBy, isDesc);
                var r2 = await ProjectInvoicePayments(ordered2).Take(MaxExportRows).ToListAsync(ct);
                allRows.AddRange(r2);
            }
            rows = SortMemoryVouchers(allRows, request.SortBy, isDesc).Take(MaxExportRows).ToList();
        }
        else
        {
            rows = await ProjectVouchers(BuildVouchersQuery(request)).Take(MaxExportRows).ToListAsync(ct);
        }

        var title = isCustCollection
            ? (isArabic ? "مدفوعات العملاء" : "Customer Payments")
            : (isArabic ? "السندات المالية" : "Financial Vouchers");

        var columns = isArabic
            ? new List<ExportColumn<FinancialVoucherDto>>
            {
                new("رقم السند/المرجع", x => x.VoucherNumber),
                new("التاريخ", x => x.VoucherDate.ToString("yyyy-MM-dd")),
                new("العميل", x => x.CustomerNameAr ?? "-"),
                new("نوع التحصيل", x => x.PaymentSourceTypeAr ?? x.PaymentSourceType ?? x.VoucherType.ToString()),
                new("طريقة الدفع", x => x.PaymentMethod.ToString()),
                new("حساب الدفع", x => x.BankAccountNameAr ?? (x.AccountType == PaymentAccountType.MainCashTreasury ? "الخزينة النقدية الرئيسية" : "-")),
                new("رقم الفاتورة", x => x.SalesInvoiceNumber ?? "-"),
                new("المبلغ المدفوع", x => x.Amount.ToString("N2")),
                new("إجمالي الفاتورة", x => x.TotalInvoiceAmount.HasValue ? x.TotalInvoiceAmount.Value.ToString("N2") : "-"),
                new("المتبقي من الفاتورة", x => x.RemainingInvoiceAmount.HasValue ? x.RemainingInvoiceAmount.Value.ToString("N2") : "-"),
                new("الحالة", x => x.Status.ToString()),
                new("البيان", x => x.Description)
            }
            : new List<ExportColumn<FinancialVoucherDto>>
            {
                new("Voucher / Ref #", x => x.VoucherNumber),
                new("Date", x => x.VoucherDate.ToString("yyyy-MM-dd")),
                new("Customer", x => x.CustomerNameEn ?? "-"),
                new("Collection Type", x => x.PaymentSourceTypeEn ?? x.PaymentSourceType ?? x.VoucherType.ToString()),
                new("Payment Method", x => x.PaymentMethod.ToString()),
                new("Account", x => x.BankAccountNameEn ?? (x.AccountType == PaymentAccountType.MainCashTreasury ? "Main Cash Treasury" : "-")),
                new("Invoice #", x => x.SalesInvoiceNumber ?? "-"),
                new("Paid Amount", x => x.Amount.ToString("N2")),
                new("Invoice Total", x => x.TotalInvoiceAmount.HasValue ? x.TotalInvoiceAmount.Value.ToString("N2") : "-"),
                new("Invoice Remaining", x => x.RemainingInvoiceAmount.HasValue ? x.RemainingInvoiceAmount.Value.ToString("N2") : "-"),
                new("Status", x => x.Status.ToString()),
                new("Description", x => x.Description)
            };

        return isPdf
            ? Result<ExportFileResponse>.Success(pdfExport.ExportTable(title, isCustCollection ? "CustomerPayments" : "FinancialVouchers", isArabic, rows, columns))
            : Result<ExportFileResponse>.Success(excelExport.Export(title, isCustCollection ? "CustomerPayments" : "FinancialVouchers", rows, columns));
    }

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}
