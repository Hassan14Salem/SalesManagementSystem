using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Application.Modules.Sales;

public interface ICustomerLedgerService
{
    Task<CustomerBalance> GetOrCreateBalanceAsync(int customerId, CancellationToken ct = default);
    Task<Result<CustomerCreditStatusDto>> GetCustomerCreditStatusAsync(int customerId, CancellationToken ct = default);
    Task<Result> ValidateCreditLimitAsync(int customerId, decimal additionalCreditExposure, CancellationToken ct = default);

    Task<Result<CustomerBalance>> PostLedgerEntryAsync(
        int customerId,
        CustomerTransactionType transactionType,
        decimal amount,
        decimal receivableDelta,
        decimal refundPayableDelta,
        int referenceId,
        string referenceNumber,
        bool isReversal,
        string? notes,
        CancellationToken ct = default);

    Task<Result<PagedResult<CustomerBalanceDto>>> GetCustomerBalancesAsync(CustomerBalanceFilterRequest request, CancellationToken ct = default);
    Task<Result<PagedResult<CustomerTransactionDto>>> GetCustomerLedgerAsync(CustomerTransactionFilterRequest request, CancellationToken ct = default);
    Task<Result<CustomerFlatStatementDto>> GetCustomerFlatStatementAsync(CustomerTransactionFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCustomerLedgerExcelAsync(CustomerTransactionFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCustomerLedgerPdfAsync(CustomerTransactionFilterRequest request, bool isArabic, CancellationToken ct = default);
}

public sealed class CustomerLedgerService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    ISystemSettingsAccessor settingsAccessor,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<CustomerBalanceFilterRequest> balanceValidator,
    IValidator<CustomerTransactionFilterRequest> ledgerValidator) : ICustomerLedgerService
{
    private const int MaxExportRows = 5000;

    public async Task<CustomerBalance> GetOrCreateBalanceAsync(int customerId, CancellationToken ct = default)
    {
        var local = db.CustomerBalances.Local.FirstOrDefault(b => b.CustomerId == customerId);
        if (local is not null)
            return local;

        var balance = await db.CustomerBalances.FirstOrDefaultAsync(b => b.CustomerId == customerId, ct);
        if (balance is not null)
            return balance;

        balance = new CustomerBalance
        {
            CustomerId = customerId,
            ReceivableBalance = 0m,
            RefundPayableBalance = 0m
        };
        db.CustomerBalances.Add(balance);
        return balance;
    }

    public async Task<Result<CustomerCreditStatusDto>> GetCustomerCreditStatusAsync(int customerId, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<CustomerCreditStatusDto>(Permissions.Sales.View) is { } authError)
            return authError;

        var customer = await db.Customers
            .AsNoTracking()
            .Where(c => c.Id == customerId)
            .Select(c => new
            {
                c.Id,
                c.Code,
                c.NameAr,
                c.NameEn,
                c.CreditLimit,
                c.HasUnlimitedCredit
            })
            .FirstOrDefaultAsync(ct);

        if (customer is null)
            return Result<CustomerCreditStatusDto>.Failure("Sales.CustomerNotFound", "Customer not found.", ErrorType.NotFound);

        var bal = await db.CustomerBalances
            .AsNoTracking()
            .Where(b => b.CustomerId == customerId)
            .Select(b => new { b.ReceivableBalance, b.RefundPayableBalance })
            .FirstOrDefaultAsync(ct);

        var receivable = bal?.ReceivableBalance ?? 0m;
        var refundPayable = bal?.RefundPayableBalance ?? 0m;
        decimal? remainingCredit = customer.HasUnlimitedCredit
            ? null
            : Math.Max(0m, decimal.Round(customer.CreditLimit - receivable, 4, MidpointRounding.AwayFromZero));

        return Result<CustomerCreditStatusDto>.Success(new CustomerCreditStatusDto(
            customer.Id,
            customer.Code,
            customer.NameAr,
            customer.NameEn,
            customer.CreditLimit,
            customer.HasUnlimitedCredit,
            receivable,
            refundPayable,
            remainingCredit));
    }

    public async Task<Result> ValidateCreditLimitAsync(int customerId, decimal additionalCreditExposure, CancellationToken ct = default)
    {
        if (additionalCreditExposure <= 0m)
            return Result.Success();

        var customer = await db.Customers
            .AsNoTracking()
            .Where(c => c.Id == customerId && c.IsActive)
            .Select(c => new { c.Id, c.NameEn, c.CreditLimit, c.HasUnlimitedCredit })
            .FirstOrDefaultAsync(ct);

        if (customer is null)
            return Result.Failure("Sales.InvalidCustomer", $"Customer {customerId} was not found or is inactive.", ErrorType.Validation);

        if (customer.HasUnlimitedCredit)
            return Result.Success();

        var currentReceivable = await db.CustomerBalances
            .AsNoTracking()
            .Where(b => b.CustomerId == customerId)
            .Select(b => b.ReceivableBalance)
            .FirstOrDefaultAsync(ct);

        var remainingCredit = Math.Max(0m, decimal.Round(customer.CreditLimit - currentReceivable, 4, MidpointRounding.AwayFromZero));
        if (additionalCreditExposure > remainingCredit)
        {
            return Result.Failure(
                "Sales.CreditLimitExceeded",
                $"Credit amount ({additionalCreditExposure:N4}) exceeds remaining available credit ({remainingCredit:N4}) for customer '{customer.NameEn}' (Limit: {customer.CreditLimit:N4}, Current Balance: {currentReceivable:N4}).",
                ErrorType.Validation);
        }

        return Result.Success();
    }

    public async Task<Result<CustomerBalance>> PostLedgerEntryAsync(
        int customerId,
        CustomerTransactionType transactionType,
        decimal amount,
        decimal receivableDelta,
        decimal refundPayableDelta,
        int referenceId,
        string referenceNumber,
        bool isReversal,
        string? notes,
        CancellationToken ct = default)
    {
        var duplicateExists = await db.CustomerTransactions.AnyAsync(t =>
            t.TransactionType == transactionType &&
            t.ReferenceId == referenceId &&
            t.IsReversal == isReversal, ct);

        if (duplicateExists)
        {
            return Result<CustomerBalance>.Failure(
                "Sales.DuplicateCustomerLedgerPosting",
                $"Duplicate customer ledger posting detected for {referenceNumber} ({transactionType}).",
                ErrorType.Conflict);
        }

        var balance = await GetOrCreateBalanceAsync(customerId, ct);

        var nextReceivable = decimal.Round(balance.ReceivableBalance + receivableDelta, 4, MidpointRounding.AwayFromZero);
        var nextRefund = decimal.Round(balance.RefundPayableBalance + refundPayableDelta, 4, MidpointRounding.AwayFromZero);

        if (nextReceivable < 0m)
        {
            return Result<CustomerBalance>.Failure(
                "Sales.NegativeReceivableNotAllowed",
                $"Operation would reduce customer receivable below zero (current: {balance.ReceivableBalance:N4}, delta: {receivableDelta:N4}).",
                ErrorType.Validation);
        }

        if (nextRefund < 0m)
        {
            return Result<CustomerBalance>.Failure(
                "Sales.NegativeRefundPayableNotAllowed",
                $"Operation would reduce customer refund payable below zero (current: {balance.RefundPayableBalance:N4}, delta: {refundPayableDelta:N4}).",
                ErrorType.Validation);
        }

        balance.ReceivableBalance = nextReceivable;
        balance.RefundPayableBalance = nextRefund;

        db.CustomerTransactions.Add(new CustomerTransaction
        {
            CustomerId = customerId,
            TransactionType = transactionType,
            Amount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero),
            ReceivableDelta = decimal.Round(receivableDelta, 4, MidpointRounding.AwayFromZero),
            ReceivableBalanceAfter = nextReceivable,
            RefundPayableDelta = decimal.Round(refundPayableDelta, 4, MidpointRounding.AwayFromZero),
            RefundPayableBalanceAfter = nextRefund,
            ReferenceId = referenceId,
            ReferenceNumber = referenceNumber,
            IsReversal = isReversal,
            TransactionDateUtc = dateTime.UtcNow,
            UserId = currentUser.UserId,
            Username = currentUser.Username,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        });

        return Result<CustomerBalance>.Success(balance);
    }

    public Task<Result<PagedResult<CustomerBalanceDto>>> GetCustomerBalancesAsync(CustomerBalanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<CustomerBalanceDto>>(Permissions.Sales.View) is { } authError)
            return Task.FromResult(authError);

        return balanceValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.Customers.AsNoTracking()
                .GroupJoin(
                    db.CustomerBalances.AsNoTracking(),
                    c => c.Id,
                    b => b.CustomerId,
                    (c, balances) => new { Customer = c, Balance = balances.FirstOrDefault() });

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(x =>
                    x.Customer.Code.Contains(term) ||
                    x.Customer.NameAr.Contains(term) ||
                    x.Customer.NameEn.Contains(term));
            }

            if (request.NonZeroOnly)
            {
                query = query.Where(x =>
                    x.Balance != null &&
                    (x.Balance.ReceivableBalance != 0m || x.Balance.RefundPayableBalance != 0m));
            }

            var ordered = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("receivable", true) => query.OrderByDescending(x => x.Balance != null ? x.Balance.ReceivableBalance : 0m).ThenBy(x => x.Customer.Code),
                ("receivable", false) => query.OrderBy(x => x.Balance != null ? x.Balance.ReceivableBalance : 0m).ThenBy(x => x.Customer.Code),
                _ => query.OrderBy(x => x.Customer.Code)
            };

            var projected = ordered.Select(x => new CustomerBalanceDto(
                x.Customer.Id,
                x.Customer.Code,
                x.Customer.NameAr,
                x.Customer.NameEn,
                x.Customer.CreditLimit,
                x.Customer.HasUnlimitedCredit,
                x.Balance != null ? x.Balance.ReceivableBalance : 0m,
                x.Balance != null ? x.Balance.RefundPayableBalance : 0m,
                x.Customer.HasUnlimitedCredit
                    ? null
                    : (x.Customer.CreditLimit - (x.Balance != null ? x.Balance.ReceivableBalance : 0m)) > 0m
                        ? (x.Customer.CreditLimit - (x.Balance != null ? x.Balance.ReceivableBalance : 0m))
                        : 0m,
                (x.Balance != null ? x.Balance.ReceivableBalance : 0m) - (x.Balance != null ? x.Balance.RefundPayableBalance : 0m)));

            var page = await projected.ToPagedResultAsync(request, ct);
            return Result<PagedResult<CustomerBalanceDto>>.Success(page);
        }, ct);
    }

    public Task<Result<PagedResult<CustomerTransactionDto>>> GetCustomerLedgerAsync(CustomerTransactionFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<CustomerTransactionDto>>(Permissions.Sales.View) is { } authError)
            return Task.FromResult(authError);

        return ledgerValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = BuildLedgerQuery(request);
            var totalCount = await query.CountAsync(ct);
            var rawItems = await query
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(t => new RawCustomerTransactionItem(
                    t.Id,
                    t.CustomerId,
                    t.Customer.NameAr,
                    t.Customer.NameEn,
                    t.TransactionType,
                    t.Amount,
                    t.ReceivableDelta,
                    t.ReceivableBalanceAfter,
                    t.RefundPayableDelta,
                    t.RefundPayableBalanceAfter,
                    t.ReferenceId,
                    t.ReferenceNumber,
                    t.IsReversal,
                    t.TransactionDateUtc,
                    t.Username,
                    t.Notes))
                .ToListAsync(ct);

            var items = await EnrichCustomerTransactionsAsync(rawItems, request.ToDate, ct);
            var page = new PagedResult<CustomerTransactionDto>(items, totalCount, request.PageNumber, request.PageSize);
            return Result<PagedResult<CustomerTransactionDto>>.Success(page);
        }, ct);
    }

    public Task<Result<CustomerFlatStatementDto>> GetCustomerFlatStatementAsync(CustomerTransactionFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<CustomerFlatStatementDto>(Permissions.Sales.View) is { } authError)
            return Task.FromResult(authError);

        return ledgerValidator.ValidateAndExecuteAsync(request, () => BuildCustomerFlatStatementAsync(request, applyPagination: true, ct), ct);
    }

    public Task<Result<ExportFileResponse>> ExportCustomerLedgerExcelAsync(CustomerTransactionFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is { } authError)
            return Task.FromResult(authError);

        return ledgerValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var statementRes = await BuildCustomerFlatStatementAsync(request, applyPagination: false, ct);
            if (statementRes.IsFailure)
                return Result<ExportFileResponse>.Failure(statementRes.Error!);

            var st = statementRes.Value!;
            string customerDisplay;
            if (request.CustomerId.HasValue)
            {
                var customer = await db.Customers.AsNoTracking()
                    .Where(c => c.Id == request.CustomerId.Value)
                    .Select(c => new { c.Code, c.NameAr, c.NameEn })
                    .FirstOrDefaultAsync(ct);
                customerDisplay = customer is null
                    ? $"#{request.CustomerId.Value}"
                    : $"{customer.Code} - {(isArabic ? customer.NameAr : customer.NameEn)}";
            }
            else
            {
                customerDisplay = isArabic ? "جميع العملاء" : "All Customers";
            }

            var periodDisplay = request.FromDate.HasValue || request.ToDate.HasValue
                ? $"{request.FromDate?.ToString("yyyy-MM-dd") ?? "-"} → {request.ToDate?.ToString("yyyy-MM-dd") ?? "-"}"
                : (isArabic ? "الكل" : "All");

            var model = new CustomerFlatStatementExcelModel(
                Title: isArabic ? "كشف حساب العميل" : "Customer Statement of Account",
                CustomerDisplay: customerDisplay,
                PeriodDisplay: periodDisplay,
                OpeningReceivableBalance: st.OpeningReceivableBalance,
                OpeningRefundPayableBalance: st.OpeningRefundPayableBalance,
                ClosingReceivableBalance: st.ClosingReceivableBalance,
                ClosingRefundPayableBalance: st.ClosingRefundPayableBalance,
                Rows: st.Rows,
                FileNamePrefix: "CustomerLedger");

            return Result<ExportFileResponse>.Success(excelExport.ExportCustomerFlatStatementExcel(model, isArabic));
        }, ct);
    }

    public Task<Result<ExportFileResponse>> ExportCustomerLedgerPdfAsync(CustomerTransactionFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Sales.Export) is { } authError)
            return Task.FromResult(authError);

        return ledgerValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var statementRes = await BuildCustomerFlatStatementAsync(request, applyPagination: false, ct);
            if (statementRes.IsFailure)
                return Result<ExportFileResponse>.Failure(statementRes.Error!);

            var st = statementRes.Value!;
            string customerDisplay;
            if (request.CustomerId.HasValue)
            {
                var customer = await db.Customers.AsNoTracking()
                    .Where(c => c.Id == request.CustomerId.Value)
                    .Select(c => new { c.Code, c.NameAr, c.NameEn })
                    .FirstOrDefaultAsync(ct);
                customerDisplay = customer is null
                    ? $"#{request.CustomerId.Value}"
                    : $"{customer.Code} - {(isArabic ? customer.NameAr : customer.NameEn)}";
            }
            else
            {
                customerDisplay = isArabic ? "جميع العملاء" : "All Customers";
            }

            var periodDisplay = request.FromDate.HasValue || request.ToDate.HasValue
                ? $"{request.FromDate?.ToString("yyyy-MM-dd") ?? "-"} → {request.ToDate?.ToString("yyyy-MM-dd") ?? "-"}"
                : (isArabic ? "الكل" : "All");

            var model = new CustomerFlatStatementPdfModel(
                Title: isArabic ? "كشف حساب العميل" : "Customer Statement of Account",
                CustomerDisplay: customerDisplay,
                PeriodDisplay: periodDisplay,
                OpeningReceivableBalance: st.OpeningReceivableBalance,
                OpeningRefundPayableBalance: st.OpeningRefundPayableBalance,
                ClosingReceivableBalance: st.ClosingReceivableBalance,
                ClosingRefundPayableBalance: st.ClosingRefundPayableBalance,
                Rows: st.Rows,
                FileNamePrefix: "CustomerLedger");

            return Result<ExportFileResponse>.Success(pdfExport.ExportCustomerFlatStatementPdf(model, isArabic));
        }, ct);
    }

    private async Task<Result<CustomerFlatStatementDto>> BuildCustomerFlatStatementAsync(
        CustomerTransactionFilterRequest request,
        bool applyPagination,
        CancellationToken ct)
    {
        var (fromUtc, toExclusiveUtc) = await ResolveDateBoundsAsync(request.FromDate, request.ToDate, ct);

        // 1. Opening balances strictly before FromDate (in BusinessTimeZoneId)
        decimal openingRec = 0m;
        decimal openingRef = 0m;
        if (fromUtc.HasValue)
        {
            var priorQuery = db.CustomerTransactions.AsNoTracking();
            if (request.CustomerId.HasValue)
                priorQuery = priorQuery.Where(t => t.CustomerId == request.CustomerId.Value);

            var priorAgg = await priorQuery
                .Where(t => t.TransactionDateUtc < fromUtc.Value)
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Rec = g.Sum(t => (decimal?)t.ReceivableDelta) ?? 0m,
                    Ref = g.Sum(t => (decimal?)t.RefundPayableDelta) ?? 0m
                })
                .FirstOrDefaultAsync(ct);

            openingRec = priorAgg?.Rec ?? 0m;
            openingRef = priorAgg?.Ref ?? 0m;
        }

        // 2. Period transactions sorted chronologically ascending (document-level query)
        var periodQuery = db.CustomerTransactions.AsNoTracking();
        if (request.CustomerId.HasValue)
            periodQuery = periodQuery.Where(t => t.CustomerId == request.CustomerId.Value);
        if (fromUtc.HasValue)
            periodQuery = periodQuery.Where(t => t.TransactionDateUtc >= fromUtc.Value);
        if (toExclusiveUtc.HasValue)
            periodQuery = periodQuery.Where(t => t.TransactionDateUtc < toExclusiveUtc.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            periodQuery = periodQuery.Where(t =>
                t.ReferenceNumber.Contains(term) ||
                t.Customer.NameAr.Contains(term) ||
                t.Customer.NameEn.Contains(term) ||
                (t.Notes != null && t.Notes.Contains(term)));
        }

        var totalDocCount = await periodQuery.CountAsync(ct);

        var periodAgg = await periodQuery
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Rec = g.Sum(t => (decimal?)t.ReceivableDelta) ?? 0m,
                Ref = g.Sum(t => (decimal?)t.RefundPayableDelta) ?? 0m
            })
            .FirstOrDefaultAsync(ct);

        var closingRec = decimal.Round(openingRec + (periodAgg?.Rec ?? 0m), 4, MidpointRounding.AwayFromZero);
        var closingRef = decimal.Round(openingRef + (periodAgg?.Ref ?? 0m), 4, MidpointRounding.AwayFromZero);

        // 3. Document-level pagination BEFORE loading item lines (never splits an invoice)
        var ordered = periodQuery.OrderBy(t => t.TransactionDateUtc).ThenBy(t => t.Id);
        var docQuery = applyPagination
            ? ordered.Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize)
            : ordered.Take(MaxExportRows);

        var docsRaw = await docQuery
            .Select(t => new
            {
                t.Id,
                t.TransactionDateUtc,
                t.TransactionType,
                t.ReferenceId,
                t.ReferenceNumber,
                t.IsReversal,
                t.Amount,
                t.ReceivableDelta,
                t.ReceivableBalanceAfter,
                t.RefundPayableDelta,
                t.RefundPayableBalanceAfter,
                t.Notes
            })
            .ToListAsync(ct);

        // 4. Chunked batched queries for invoice/return headers and item lines (safe past SQL 2,100-param limit)
        var invoiceIds = docsRaw
            .Where(t => t.TransactionType == CustomerTransactionType.SalesInvoice)
            .Select(t => t.ReferenceId)
            .Distinct()
            .ToList();

        var returnIds = docsRaw
            .Where(t => t.TransactionType == CustomerTransactionType.SalesReturn)
            .Select(t => t.ReferenceId)
            .Distinct()
            .ToList();

        Dictionary<int, (decimal GrandTotal, decimal HeaderDiscount, decimal TaxAmount)> invHeaders = [];
        Dictionary<int, List<StatementItemDetailInput>> invLines = [];
        foreach (var chunk in invoiceIds.Chunk(1000))
        {
            var chunkIds = chunk.ToList();
            var hList = await db.SalesInvoices.AsNoTracking()
                .Where(i => chunkIds.Contains(i.Id))
                .Select(i => new { i.Id, i.GrandTotal, i.HeaderDiscountAmount, i.TaxAmount })
                .ToListAsync(ct);
            foreach (var h in hList)
                invHeaders[h.Id] = (h.GrandTotal, h.HeaderDiscountAmount, h.TaxAmount);

            var lList = await db.SalesInvoiceLines.AsNoTracking()
                .Where(l => chunkIds.Contains(l.SalesInvoiceId))
                .OrderBy(l => l.Id)
                .Select(l => new
                {
                    l.SalesInvoiceId,
                    ProductCode = l.Product.Code,
                    ProductNameAr = l.Product.NameAr,
                    ProductNameEn = l.Product.NameEn,
                    UnitNameAr = l.Unit.NameAr,
                    UnitNameEn = l.Unit.NameEn,
                    l.Quantity,
                    l.UnitPrice,
                    l.DiscountAmount,
                    l.LineNetAmount
                })
                .ToListAsync(ct);
            foreach (var grp in lList.GroupBy(x => x.SalesInvoiceId))
            {
                invLines[grp.Key] = grp.Select(x => new StatementItemDetailInput(
                    x.ProductCode, x.ProductNameAr, x.ProductNameEn, x.UnitNameAr, x.UnitNameEn,
                    x.Quantity, x.UnitPrice, x.DiscountAmount, 0m, 0m, x.LineNetAmount)).ToList();
            }
        }

        Dictionary<int, (decimal TotalReturnAmount, decimal TaxAmount)> retHeaders = [];
        Dictionary<int, List<StatementItemDetailInput>> retLines = [];
        foreach (var chunk in returnIds.Chunk(1000))
        {
            var chunkIds = chunk.ToList();
            var hList = await db.SalesReturns.AsNoTracking()
                .Where(r => chunkIds.Contains(r.Id))
                .Select(r => new { r.Id, r.TotalReturnAmount, r.TaxAmount })
                .ToListAsync(ct);
            foreach (var h in hList)
                retHeaders[h.Id] = (h.TotalReturnAmount, h.TaxAmount);

            var lList = await db.SalesReturnLines.AsNoTracking()
                .Where(l => chunkIds.Contains(l.SalesReturnId))
                .OrderBy(l => l.Id)
                .Select(l => new
                {
                    l.SalesReturnId,
                    ProductCode = l.Product.Code,
                    ProductNameAr = l.Product.NameAr,
                    ProductNameEn = l.Product.NameEn,
                    UnitNameAr = l.Unit.NameAr,
                    UnitNameEn = l.Unit.NameEn,
                    l.Quantity,
                    l.UnitPrice,
                    l.TaxRate,
                    l.LineSubtotal,
                    l.LineTotal
                })
                .ToListAsync(ct);
            foreach (var grp in lList.GroupBy(x => x.SalesReturnId))
            {
                retLines[grp.Key] = grp.Select(x => new StatementItemDetailInput(
                    x.ProductCode, x.ProductNameAr, x.ProductNameEn, x.UnitNameAr, x.UnitNameEn,
                    x.Quantity, x.UnitPrice, 0m, x.TaxRate, x.LineTotal - x.LineSubtotal, x.LineTotal)).ToList();
            }
        }

        // 5. Map each document to StatementDocumentInput preserving existing accounting directions
        var docInputs = new List<StatementDocumentInput>(docsRaw.Count);
        foreach (var t in docsRaw)
        {
            var (descAr, descEn) = DescribeCustomerTx(t.TransactionType, t.IsReversal);
            decimal debit = 0m;
            decimal credit = 0m;
            decimal authTotal = t.Amount;
            decimal headerDisc = 0m;
            decimal docTax = 0m;
            IReadOnlyList<StatementItemDetailInput>? items = null;

            if (t.TransactionType == CustomerTransactionType.SalesInvoice && !t.IsReversal)
            {
                debit = t.Amount;
                credit = t.Amount - t.ReceivableDelta;
                if (invHeaders.TryGetValue(t.ReferenceId, out var ih))
                {
                    authTotal = ih.GrandTotal;
                    headerDisc = ih.HeaderDiscount;
                    docTax = ih.TaxAmount;
                }
                if (invLines.TryGetValue(t.ReferenceId, out var il))
                    items = il;
            }
            else if (t.TransactionType == CustomerTransactionType.InvoiceReversal || (t.TransactionType == CustomerTransactionType.SalesInvoice && t.IsReversal))
            {
                debit = -t.Amount;
                credit = -(t.Amount - (-t.ReceivableDelta));
            }
            else if (t.TransactionType == CustomerTransactionType.SalesReturn && !t.IsReversal)
            {
                credit = t.Amount;
                if (retHeaders.TryGetValue(t.ReferenceId, out var rh))
                {
                    authTotal = rh.TotalReturnAmount;
                    docTax = rh.TaxAmount;
                }
                if (retLines.TryGetValue(t.ReferenceId, out var rl))
                    items = rl;
            }
            else if (t.TransactionType == CustomerTransactionType.ReturnReversal || (t.TransactionType == CustomerTransactionType.SalesReturn && t.IsReversal))
            {
                credit = -t.Amount;
            }
            else if (t.TransactionType == CustomerTransactionType.CustomerCollection)
            {
                credit = t.IsReversal ? -t.Amount : t.Amount;
            }
            else if (t.TransactionType == CustomerTransactionType.ReceiptReversal)
            {
                credit = -t.Amount;
            }
            else if (t.TransactionType == CustomerTransactionType.CustomerRefund)
            {
                debit = t.IsReversal ? -t.Amount : t.Amount;
            }
            else if (t.TransactionType == CustomerTransactionType.OpeningBalance)
            {
                debit = t.IsReversal ? -t.Amount : t.Amount;
            }
            else if (t.TransactionType == CustomerTransactionType.OpeningBalanceReversal)
            {
                debit = -t.Amount;
            }
            else
            {
                var net = t.ReceivableDelta - t.RefundPayableDelta;
                debit = net >= 0m ? net : 0m;
                credit = net < 0m ? -net : 0m;
            }

            docInputs.Add(new StatementDocumentInput(
                DocumentId: t.Id,
                TransactionDateUtc: t.TransactionDateUtc,
                DocumentNumber: t.ReferenceNumber,
                TransactionTypeCode: t.TransactionType.ToString(),
                DescriptionAr: descAr,
                DescriptionEn: descEn,
                IsReversal: t.IsReversal,
                AuthoritativeDocumentTotal: authTotal,
                HeaderDiscountAmount: headerDisc,
                DocumentTaxAmount: docTax,
                Debit: debit,
                Credit: credit,
                NormalBalanceAfter: t.ReceivableBalanceAfter,
                RefundBalanceAfter: t.RefundPayableBalanceAfter,
                Notes: t.Notes,
                Items: items));
        }

        var flatRows = StatementFlatRowBuilder.BuildStatement(
            openingRec,
            openingRef,
            closingRec,
            closingRef,
            docInputs,
            fromUtc,
            toExclusiveUtc?.AddTicks(-1));

        return Result<CustomerFlatStatementDto>.Success(new CustomerFlatStatementDto(
            request.CustomerId,
            request.FromDate,
            request.ToDate,
            openingRec,
            openingRef,
            closingRec,
            closingRef,
            flatRows,
            totalDocCount,
            request.PageNumber,
            request.PageSize));
    }

    private async Task<(DateTimeOffset? FromUtc, DateTimeOffset? ToExclusiveUtc)> ResolveDateBoundsAsync(
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct)
    {
        if (!fromDate.HasValue && !toDate.HasValue)
            return (null, null);

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var tz = BusinessTimeZoneResolver.ResolveOrThrow(runtime.BusinessTimeZoneId);

        DateTimeOffset? fromUtc = null;
        if (fromDate.HasValue)
        {
            var localStart = fromDate.Value.ToDateTime(TimeOnly.MinValue);
            fromUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified), tz), TimeSpan.Zero);
        }

        DateTimeOffset? toExclusiveUtc = null;
        if (toDate.HasValue)
        {
            var localEndExclusive = toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue);
            toExclusiveUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localEndExclusive, DateTimeKind.Unspecified), tz), TimeSpan.Zero);
        }

        return (fromUtc, toExclusiveUtc);
    }

    private static (string Ar, string En) DescribeCustomerTx(CustomerTransactionType type, bool isReversal) => type switch
    {
        CustomerTransactionType.SalesInvoice => isReversal ? ("إلغاء فاتورة مبيعات", "Sales Invoice Reversal") : ("فاتورة مبيعات", "Sales Invoice"),
        CustomerTransactionType.SalesReturn => isReversal ? ("إلغاء مرتجع مبيعات", "Sales Return Reversal") : ("مرتجع مبيعات", "Sales Return"),
        CustomerTransactionType.InvoiceReversal => ("إلغاء فاتورة مبيعات", "Sales Invoice Reversal"),
        CustomerTransactionType.ReceiptReversal => ("إلغاء تحصيل", "Receipt Reversal"),
        CustomerTransactionType.ReturnReversal => ("إلغاء مرتجع مبيعات", "Sales Return Reversal"),
        CustomerTransactionType.OpeningBalance => isReversal ? ("إلغاء رصيد افتتاحي", "Opening Balance Reversal") : ("رصيد افتتاحي", "Opening Balance"),
        CustomerTransactionType.OpeningBalanceReversal => ("إلغاء رصيد افتتاحي", "Opening Balance Reversal"),
        CustomerTransactionType.CustomerRefund => isReversal ? ("إلغاء رد للعميل", "Customer Refund Reversal") : ("رد مبلغ للعميل", "Customer Refund"),
        CustomerTransactionType.CustomerCollection or CustomerTransactionType.CustomerReceipt => isReversal ? ("إلغاء تحصيل عميل", "Collection Reversal") : ("تحصيل عميل", "Customer Collection"),
        _ => (type.ToString(), type.ToString())
    };

    private static IReadOnlyList<ExportColumn<StatementFlatRowDto>> BuildFlatLedgerExportColumns(bool isArabic) =>
    [
        new(isArabic ? "نوع السطر" : "Row Type", x => x.RowType.ToString()),
        new(isArabic ? "رقم المستند" : "Document No.", x => x.DocumentNumber ?? string.Empty),
        new(isArabic ? "التاريخ" : "Date", x => x.TransactionDateUtc.HasValue ? x.TransactionDateUtc.Value.ToString("yyyy-MM-dd HH:mm") : string.Empty),
        new(isArabic ? "البيان" : "Description", x => isArabic ? x.DescriptionAr : x.DescriptionEn),
        new(isArabic ? "الصنف" : "Product", x => x.RowType == StatementRowType.Item ? $"{x.ProductCode} - {(isArabic ? x.ProductNameAr : x.ProductNameEn)}" : string.Empty),
        new(isArabic ? "الكمية" : "Qty", x => x.Quantity),
        new(isArabic ? "سعر الوحدة" : "Unit Price", x => x.UnitPrice),
        new(isArabic ? "الخصم" : "Discount", x => x.RowType == StatementRowType.Item ? x.LineDiscountAmount : x.HeaderDiscountAmount),
        new(isArabic ? "الضريبة" : "Tax", x => x.RowType == StatementRowType.Item ? x.LineTaxAmount : x.DocumentTaxAmount),
        new(isArabic ? "إجمالي البند" : "Line Total", x => x.LineTotal),
        new(isArabic ? "إجمالي المستند" : "Document Total", x => x.DocumentTotal),
        new(isArabic ? "مدين" : "Debit", x => x.Debit),
        new(isArabic ? "دائن" : "Credit", x => x.Credit),
        new(isArabic ? "رصيد العميل (المديونية)" : "Receivable After", x => x.BalanceAfter),
        new(isArabic ? "رصيد مسترد للعميل" : "Refund Payable After", x => x.RefundBalanceAfter),
        new(isArabic ? "ملاحظات" : "Notes", x => x.Notes ?? string.Empty)
    ];

    private sealed record RawCustomerTransactionItem(
        long Id,
        int CustomerId,
        string CustomerNameAr,
        string CustomerNameEn,
        CustomerTransactionType TransactionType,
        decimal Amount,
        decimal ReceivableDelta,
        decimal ReceivableBalanceAfter,
        decimal RefundPayableDelta,
        decimal RefundPayableBalanceAfter,
        int ReferenceId,
        string ReferenceNumber,
        bool IsReversal,
        DateTimeOffset TransactionDateUtc,
        string? Username,
        string? Notes);

    private async Task<List<CustomerTransactionDto>> EnrichCustomerTransactionsAsync(
        IReadOnlyList<RawCustomerTransactionItem> items,
        DateOnly? toDate,
        CancellationToken ct)
    {
        if (items.Count == 0)
            return [];

        var invoiceIds = items
            .Where(t => t.TransactionType == CustomerTransactionType.SalesInvoice)
            .Select(t => t.ReferenceId)
            .Distinct()
            .ToList();

        Dictionary<int, (SalesPaymentType PaymentType, decimal GrandTotal, decimal PaidAmount, DateOnly InvoiceDate)> invoices = [];
        Dictionary<int, decimal> initialReceipts = [];
        Dictionary<int, decimal> voucherPayments = [];

        if (invoiceIds.Count > 0)
        {
            invoices = await db.SalesInvoices.AsNoTracking()
                .Where(i => invoiceIds.Contains(i.Id))
                .Select(i => new
                {
                    i.Id,
                    i.PaymentType,
                    i.GrandTotal,
                    i.PaidAmount,
                    i.InvoiceDate
                })
                .ToDictionaryAsync(i => i.Id, i => (i.PaymentType, i.GrandTotal, i.PaidAmount, i.InvoiceDate), ct);

            initialReceipts = await db.FinancialTransactions.AsNoTracking()
                .Where(t => t.ReferenceType == "SalesInvoice" && invoiceIds.Contains(t.ReferenceId) && t.TransactionType == FinancialTransactionType.SalesReceipt && !t.IsReversal)
                .Where(t => !toDate.HasValue || t.TransactionDate <= toDate.Value)
                .GroupBy(t => t.ReferenceId)
                .Select(g => new { InvoiceId = g.Key, TotalPaid = g.Sum(t => t.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.TotalPaid, ct);

            voucherPayments = await db.FinancialVouchers.AsNoTracking()
                .Where(v => v.SalesInvoiceId.HasValue && invoiceIds.Contains(v.SalesInvoiceId.Value) && v.Status == DocumentStatus.Approved && v.VoucherType == FinancialVoucherType.CustomerCollection)
                .Where(v => !toDate.HasValue || v.VoucherDate <= toDate.Value)
                .GroupBy(v => v.SalesInvoiceId!.Value)
                .Select(g => new { InvoiceId = g.Key, TotalPaid = g.Sum(v => v.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.TotalPaid, ct);
        }

        var result = new List<CustomerTransactionDto>(items.Count);
        foreach (var item in items)
        {
            string? invType = null;
            string? invTypeAr = null;
            string? invTypeEn = null;
            decimal? paidAmount = null;
            decimal? invoiceDebt = null;

            if (item.TransactionType == CustomerTransactionType.SalesInvoice && invoices.TryGetValue(item.ReferenceId, out var inv))
            {
                (invType, invTypeAr, invTypeEn) = inv.PaymentType switch
                {
                    SalesPaymentType.Cash => ("Cash", "كاش", "Cash"),
                    SalesPaymentType.Partial => ("Partial", "جزئي", "Partial"),
                    SalesPaymentType.Credit => ("Credit", "آجل", "Credit"),
                    _ => ("Other", "أخرى", "Other")
                };

                decimal paid;
                if (!toDate.HasValue)
                {
                    paid = inv.PaidAmount;
                }
                else
                {
                    var initial = initialReceipts.TryGetValue(item.ReferenceId, out var initVal)
                        ? initVal
                        : (inv.PaymentType == SalesPaymentType.Cash && inv.InvoiceDate <= toDate.Value ? inv.GrandTotal : 0m);
                    var voucher = voucherPayments.TryGetValue(item.ReferenceId, out var vVal) ? vVal : 0m;
                    paid = Math.Min(inv.GrandTotal, initial + voucher);
                }

                paidAmount = decimal.Round(paid, 4, MidpointRounding.AwayFromZero);
                invoiceDebt = decimal.Round(Math.Max(0m, inv.GrandTotal - paid), 4, MidpointRounding.AwayFromZero);
            }

            result.Add(new CustomerTransactionDto(
                item.Id,
                item.CustomerId,
                item.CustomerNameAr,
                item.CustomerNameEn,
                item.TransactionType,
                item.Amount,
                item.ReceivableDelta,
                item.ReceivableBalanceAfter,
                item.RefundPayableDelta,
                item.RefundPayableBalanceAfter,
                item.ReferenceNumber,
                item.IsReversal,
                item.TransactionDateUtc,
                item.Username,
                item.Notes,
                invType,
                invTypeAr,
                invTypeEn,
                paidAmount,
                invoiceDebt));
        }

        return result;
    }

    private IQueryable<CustomerTransaction> BuildLedgerQuery(CustomerTransactionFilterRequest request)
    {
        var query = db.CustomerTransactions.AsNoTracking();

        if (request.CustomerId.HasValue)
            query = query.Where(t => t.CustomerId == request.CustomerId.Value);

        if (request.FromDate.HasValue)
        {
            var fromUtc = new DateTimeOffset(request.FromDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(t => t.TransactionDateUtc >= fromUtc);
        }

        if (request.ToDate.HasValue)
        {
            var toUtc = new DateTimeOffset(request.ToDate.Value.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
            query = query.Where(t => t.TransactionDateUtc <= toUtc);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(t =>
                t.ReferenceNumber.Contains(term) ||
                t.Customer.NameAr.Contains(term) ||
                t.Customer.NameEn.Contains(term) ||
                (t.Notes != null && t.Notes.Contains(term)));
        }

        return query.OrderByDescending(t => t.TransactionDateUtc).ThenByDescending(t => t.Id);
    }

    private static IReadOnlyList<ExportColumn<CustomerTransactionDto>> BuildLedgerExportColumns(bool isArabic) =>
    [
        new(isArabic ? "التاريخ" : "Date", x => x.TransactionDateUtc.ToString("yyyy-MM-dd HH:mm")),
        new(isArabic ? "المرجع" : "Reference #", x => x.ReferenceNumber),
        new(isArabic ? "العميل" : "Customer", x => isArabic ? x.CustomerNameAr : x.CustomerNameEn),
        new(isArabic ? "نوع الفاتورة" : "Invoice Type", x => isArabic ? (x.InvoiceTypeAr ?? "-") : (x.InvoiceTypeEn ?? "-")),
        new(isArabic ? "نوع الحركة" : "Type", x => x.TransactionType.ToString()),
        new(isArabic ? "إجمالي القيمة" : "Total Amount", x => x.Amount),
        new(isArabic ? "المدفوع" : "Paid Amount", x => x.PaidAmount.HasValue ? x.PaidAmount.Value.ToString("N2") : "-"),
        new(isArabic ? "مديونية الفاتورة" : "Invoice Debt", x => x.InvoiceDebt.HasValue ? x.InvoiceDebt.Value.ToString("N2") : "-"),
        new(isArabic ? "تغير الذمم" : "Receivable Δ", x => x.ReceivableDelta),
        new(isArabic ? "رصيد العميل (المديونية)" : "Customer Debt", x => x.ReceivableBalanceAfter),
        new(isArabic ? "رصيد مسترد للعميل" : "Refund Payable After", x => x.RefundPayableBalanceAfter)
    ];
}
