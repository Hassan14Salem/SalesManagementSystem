using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Domain.Entities.Purchasing;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Application.Modules.Financial;

public sealed class AccountStatementService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    ISystemSettingsAccessor settingsAccessor,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<AccountStatementFilterRequest> statementValidator,
    IValidator<AccountStatementSummaryRequest> summaryValidator) : IAccountStatementService
{
    private const int MaxExportRows = 5000;

    public Task<Result<AccountStatementSummaryDto>> GetCustomerStatementSummaryAsync(
        AccountStatementSummaryRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<AccountStatementSummaryDto>(Permissions.Treasury.View) is not null &&
            currentUser.CheckPermission<AccountStatementSummaryDto>(Permissions.Sales.View) is not null)
        {
            return Task.FromResult(Result<AccountStatementSummaryDto>.Failure("Auth.Forbidden", "Permission 'Treasury.View' or 'Sales.View' is required.", ErrorType.Forbidden));
        }

        return summaryValidator.ValidateAndExecuteAsync(request, () => CalculateCustomerStatementSummaryAsync(request.PartyId, request.FromDate, request.ToDate, ct), ct);
    }

    public Task<Result<AccountStatementSummaryDto>> GetSupplierStatementSummaryAsync(
        AccountStatementSummaryRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<AccountStatementSummaryDto>(Permissions.Treasury.View) is not null &&
            currentUser.CheckPermission<AccountStatementSummaryDto>(Permissions.Purchasing.View) is not null)
        {
            return Task.FromResult(Result<AccountStatementSummaryDto>.Failure("Auth.Forbidden", "Permission 'Treasury.View' or 'Purchasing.View' is required.", ErrorType.Forbidden));
        }

        return summaryValidator.ValidateAndExecuteAsync(request, () => CalculateSupplierStatementSummaryAsync(request.PartyId, request.FromDate, request.ToDate, ct), ct);
    }

    public Task<Result<AccountStatementDto>> GetCustomerStatementAsync(
        AccountStatementFilterRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<AccountStatementDto>(Permissions.Treasury.View) is not null &&
            currentUser.CheckPermission<AccountStatementDto>(Permissions.Sales.View) is not null)
        {
            return Task.FromResult(Result<AccountStatementDto>.Failure("Auth.Forbidden", "Permission 'Treasury.View' or 'Sales.View' is required.", ErrorType.Forbidden));
        }

        return statementValidator.ValidateAndExecuteAsync(request, () => BuildCustomerStatementAsync(request, ct), ct);
    }

    public Task<Result<AccountStatementDto>> GetSupplierStatementAsync(
        AccountStatementFilterRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<AccountStatementDto>(Permissions.Treasury.View) is not null &&
            currentUser.CheckPermission<AccountStatementDto>(Permissions.Purchasing.View) is not null)
        {
            return Task.FromResult(Result<AccountStatementDto>.Failure("Auth.Forbidden", "Permission 'Treasury.View' or 'Purchasing.View' is required.", ErrorType.Forbidden));
        }

        return statementValidator.ValidateAndExecuteAsync(request, () => BuildSupplierStatementAsync(request, ct), ct);
    }

    public Task<Result<ExportFileResponse>> ExportCustomerStatementExcelAsync(
        AccountStatementFilterRequest request,
        bool isArabic,
        CancellationToken ct = default) =>
        ExportStatementAsync(isCustomer: true, request, isArabic, isPdf: false, ct);

    public Task<Result<ExportFileResponse>> ExportCustomerStatementPdfAsync(
        AccountStatementFilterRequest request,
        bool isArabic,
        CancellationToken ct = default) =>
        ExportStatementAsync(isCustomer: true, request, isArabic, isPdf: true, ct);

    public Task<Result<ExportFileResponse>> ExportSupplierStatementExcelAsync(
        AccountStatementFilterRequest request,
        bool isArabic,
        CancellationToken ct = default) =>
        ExportStatementAsync(isCustomer: false, request, isArabic, isPdf: false, ct);

    public Task<Result<ExportFileResponse>> ExportSupplierStatementPdfAsync(
        AccountStatementFilterRequest request,
        bool isArabic,
        CancellationToken ct = default) =>
        ExportStatementAsync(isCustomer: false, request, isArabic, isPdf: true, ct);

    private async Task<Result<AccountStatementSummaryDto>> CalculateCustomerStatementSummaryAsync(
        int? customerId,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct)
    {
        var (fromUtc, toExclusiveUtc) = await ResolveDateBoundsAsync(fromDate, toDate, ct);

        // 1. Opening Balance: Balance immediately before selected statement period starts
        decimal openingBalance = 0m;
        if (fromUtc.HasValue)
        {
            var priorQuery = db.CustomerTransactions.AsNoTracking();
            if (customerId.HasValue && customerId.Value > 0)
                priorQuery = priorQuery.Where(t => t.CustomerId == customerId.Value);

            openingBalance = await priorQuery
                .Where(t => t.TransactionDateUtc < fromUtc.Value)
                .SumAsync(t => (decimal?)(t.ReceivableDelta - t.RefundPayableDelta), ct) ?? 0m;
        }

        // 2. Period transactions aggregation
        var periodQuery = db.CustomerTransactions.AsNoTracking();
        if (customerId.HasValue && customerId.Value > 0)
            periodQuery = periodQuery.Where(t => t.CustomerId == customerId.Value);

        if (fromUtc.HasValue)
            periodQuery = periodQuery.Where(t => t.TransactionDateUtc >= fromUtc.Value);
        if (toExclusiveUtc.HasValue)
            periodQuery = periodQuery.Where(t => t.TransactionDateUtc < toExclusiveUtc.Value);

        var aggregates = await periodQuery
            .GroupBy(_ => 1)
            .Select(g => new
            {
                // Sales Invoices (Gross full amount):
                SalesInvoicesAmount = g.Where(t => t.TransactionType == CustomerTransactionType.SalesInvoice && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                SalesInvoicesReceivableDelta = g.Where(t => t.TransactionType == CustomerTransactionType.SalesInvoice && !t.IsReversal).Sum(t => (decimal?)t.ReceivableDelta) ?? 0m,

                // Invoice Reversals:
                InvoiceReversalsAmount = g.Where(t => t.TransactionType == CustomerTransactionType.InvoiceReversal || (t.TransactionType == CustomerTransactionType.SalesInvoice && t.IsReversal)).Sum(t => (decimal?)t.Amount) ?? 0m,
                InvoiceReversalsReceivableDelta = g.Where(t => t.TransactionType == CustomerTransactionType.InvoiceReversal || (t.TransactionType == CustomerTransactionType.SalesInvoice && t.IsReversal)).Sum(t => (decimal?)-t.ReceivableDelta) ?? 0m,

                // Customer Collections (Vouchers):
                CollectionsAmount = g.Where(t => t.TransactionType == CustomerTransactionType.CustomerCollection && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                CollectionReversalsAmount = g.Where(t => t.TransactionType == CustomerTransactionType.ReceiptReversal || (t.TransactionType == CustomerTransactionType.CustomerCollection && t.IsReversal)).Sum(t => (decimal?)t.Amount) ?? 0m,

                // Sales Returns:
                ReturnsAmount = g.Where(t => t.TransactionType == CustomerTransactionType.SalesReturn && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                ReturnReversalsAmount = g.Where(t => t.TransactionType == CustomerTransactionType.ReturnReversal || (t.TransactionType == CustomerTransactionType.SalesReturn && t.IsReversal)).Sum(t => (decimal?)t.Amount) ?? 0m,

                // Customer Refunds (Company paying refund to customer):
                RefundsAmount = g.Where(t => t.TransactionType == CustomerTransactionType.CustomerRefund && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                RefundReversalsAmount = g.Where(t => t.TransactionType == CustomerTransactionType.CustomerRefund && t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,

                // Opening Balance Vouchers:
                OpeningBalanceVouchers = g.Where(t => t.TransactionType == CustomerTransactionType.OpeningBalance && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                OpeningBalanceReversals = g.Where(t => t.TransactionType == CustomerTransactionType.OpeningBalanceReversal || (t.TransactionType == CustomerTransactionType.OpeningBalance && t.IsReversal)).Sum(t => (decimal?)t.Amount) ?? 0m
            })
            .FirstOrDefaultAsync(ct);

        var netInvoices = (aggregates?.SalesInvoicesAmount ?? 0m) - (aggregates?.InvoiceReversalsAmount ?? 0m);
        var netInvoiceCollections = ((aggregates?.SalesInvoicesAmount ?? 0m) - (aggregates?.SalesInvoicesReceivableDelta ?? 0m))
                                  - ((aggregates?.InvoiceReversalsAmount ?? 0m) - (aggregates?.InvoiceReversalsReceivableDelta ?? 0m));
        var netVoucherCollections = (aggregates?.CollectionsAmount ?? 0m) - (aggregates?.CollectionReversalsAmount ?? 0m);
        var netReturns = (aggregates?.ReturnsAmount ?? 0m) - (aggregates?.ReturnReversalsAmount ?? 0m);
        var netRefunds = (aggregates?.RefundsAmount ?? 0m) - (aggregates?.RefundReversalsAmount ?? 0m);
        var netOpening = (aggregates?.OpeningBalanceVouchers ?? 0m) - (aggregates?.OpeningBalanceReversals ?? 0m);

        // B. Total Debit: ALL approved sales invoices at FULL amounts + Customer Refunds + Customer Opening Balance
        var totalDebit = decimal.Round(netInvoices + netRefunds + netOpening, 4, MidpointRounding.AwayFromZero);

        // C. Total Credit: ALL actual customer collections (invoice-time cash/partial collections + later collections)
        var totalCredit = decimal.Round(netInvoiceCollections + netVoucherCollections, 4, MidpointRounding.AwayFromZero);

        // D. Total Returns: Approved Sales Returns that reduce the customer balance
        var totalReturns = decimal.Round(netReturns, 4, MidpointRounding.AwayFromZero);

        // E. Closing Balance = Opening Balance + Total Debit - Total Credit - Customer Returns
        var closingBalance = decimal.Round(openingBalance + totalDebit - totalCredit - totalReturns, 4, MidpointRounding.AwayFromZero);

        var totalSales = decimal.Round(netInvoices, 4, MidpointRounding.AwayFromZero);
        var totalInvoicePaid = decimal.Round(netInvoiceCollections + netVoucherCollections, 4, MidpointRounding.AwayFromZero);
        var totalInvoiceDebt = decimal.Round(Math.Max(0m, totalSales - totalReturns - totalInvoicePaid), 4, MidpointRounding.AwayFromZero);

        return Result<AccountStatementSummaryDto>.Success(new AccountStatementSummaryDto(
            customerId,
            fromDate,
            toDate,
            openingBalance,
            totalDebit,
            totalCredit,
            totalReturns,
            closingBalance,
            "Customer",
            TotalSales: totalSales,
            TotalInvoicePaid: totalInvoicePaid,
            TotalInvoiceDebt: totalInvoiceDebt));
    }

    private async Task<Result<AccountStatementSummaryDto>> CalculateSupplierStatementSummaryAsync(
        int? supplierId,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct)
    {
        var (fromUtc, toExclusiveUtc) = await ResolveDateBoundsAsync(fromDate, toDate, ct);

        // 1. Opening Balance: Supplier's balance immediately before selected statement period starts
        decimal openingBalance = 0m;
        if (fromUtc.HasValue)
        {
            var priorQuery = db.SupplierTransactions.AsNoTracking();
            if (supplierId.HasValue && supplierId.Value > 0)
                priorQuery = priorQuery.Where(t => t.SupplierId == supplierId.Value);

            openingBalance = await priorQuery
                .Where(t => t.TransactionDateUtc < fromUtc.Value)
                .SumAsync(t => (decimal?)(t.PayableDelta - t.RefundReceivableDelta), ct) ?? 0m;
        }

        // 2. Period transactions aggregation
        var periodQuery = db.SupplierTransactions.AsNoTracking();
        if (supplierId.HasValue && supplierId.Value > 0)
            periodQuery = periodQuery.Where(t => t.SupplierId == supplierId.Value);

        if (fromUtc.HasValue)
            periodQuery = periodQuery.Where(t => t.TransactionDateUtc >= fromUtc.Value);
        if (toExclusiveUtc.HasValue)
            periodQuery = periodQuery.Where(t => t.TransactionDateUtc < toExclusiveUtc.Value);

        var aggregates = await periodQuery
            .GroupBy(_ => 1)
            .Select(g => new
            {
                // Purchase Invoices (Gross full amount):
                PurchasesAmount = g.Where(t => t.TransactionType == SupplierTransactionType.PurchaseInvoice && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                PurchasesPayableDelta = g.Where(t => t.TransactionType == SupplierTransactionType.PurchaseInvoice && !t.IsReversal).Sum(t => (decimal?)t.PayableDelta) ?? 0m,

                // Purchase Invoice Reversals:
                PurchaseReversalsAmount = g.Where(t => t.TransactionType == SupplierTransactionType.InvoiceReversal || (t.TransactionType == SupplierTransactionType.PurchaseInvoice && t.IsReversal)).Sum(t => (decimal?)t.Amount) ?? 0m,
                PurchaseReversalsPayableDelta = g.Where(t => t.TransactionType == SupplierTransactionType.InvoiceReversal || (t.TransactionType == SupplierTransactionType.PurchaseInvoice && t.IsReversal)).Sum(t => (decimal?)-t.PayableDelta) ?? 0m,

                // Supplier Payments (Payments module):
                PaymentsAmount = g.Where(t => t.TransactionType == SupplierTransactionType.SupplierPayment && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                PaymentReversalsAmount = g.Where(t => t.TransactionType == SupplierTransactionType.PaymentReversal || (t.TransactionType == SupplierTransactionType.SupplierPayment && t.IsReversal)).Sum(t => (decimal?)t.Amount) ?? 0m,

                // Purchase Returns:
                ReturnsAmount = g.Where(t => t.TransactionType == SupplierTransactionType.PurchaseReturn && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                ReturnReversalsAmount = g.Where(t => t.TransactionType == SupplierTransactionType.ReturnReversal || (t.TransactionType == SupplierTransactionType.PurchaseReturn && t.IsReversal)).Sum(t => (decimal?)t.Amount) ?? 0m,

                // Supplier Refunds received (Supplier paid company refund cash):
                SupplierRefundsAmount = g.Where(t => t.TransactionType == SupplierTransactionType.SupplierRefund && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                SupplierRefundReversalsAmount = g.Where(t => t.TransactionType == SupplierTransactionType.SupplierRefund && t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,

                // Opening Balance Vouchers:
                OpeningBalanceVouchers = g.Where(t => t.TransactionType == SupplierTransactionType.OpeningBalance && !t.IsReversal).Sum(t => (decimal?)t.Amount) ?? 0m,
                OpeningBalanceReversals = g.Where(t => t.TransactionType == SupplierTransactionType.OpeningBalanceReversal || (t.TransactionType == SupplierTransactionType.OpeningBalance && t.IsReversal)).Sum(t => (decimal?)t.Amount) ?? 0m
            })
            .FirstOrDefaultAsync(ct);

        var netPurchases = (aggregates?.PurchasesAmount ?? 0m) - (aggregates?.PurchaseReversalsAmount ?? 0m);
        var netPurchasePayments = ((aggregates?.PurchasesAmount ?? 0m) - (aggregates?.PurchasesPayableDelta ?? 0m))
                                - ((aggregates?.PurchaseReversalsAmount ?? 0m) - (aggregates?.PurchaseReversalsPayableDelta ?? 0m));
        var netVoucherPayments = (aggregates?.PaymentsAmount ?? 0m) - (aggregates?.PaymentReversalsAmount ?? 0m);
        var netReturns = (aggregates?.ReturnsAmount ?? 0m) - (aggregates?.ReturnReversalsAmount ?? 0m);
        var netSupplierRefunds = (aggregates?.SupplierRefundsAmount ?? 0m) - (aggregates?.SupplierRefundReversalsAmount ?? 0m);
        var netOpening = (aggregates?.OpeningBalanceVouchers ?? 0m) - (aggregates?.OpeningBalanceReversals ?? 0m);

        // B. Total Credit (إجمالي الدائن): ALL approved purchase invoices at FULL amounts + Supplier Refunds + Supplier Opening Balance
        var totalCredit = decimal.Round(netPurchases + netSupplierRefunds + netOpening, 4, MidpointRounding.AwayFromZero);

        // C. Total Debit (إجمالي المدين): ALL actual supplier payments (invoice-time + later payments) + Approved Purchase Returns
        var totalDebit = decimal.Round(netPurchasePayments + netVoucherPayments + netReturns, 4, MidpointRounding.AwayFromZero);

        // D. Total Returns: Approved Purchase Returns (separate breakdown card)
        var totalReturns = decimal.Round(netReturns, 4, MidpointRounding.AwayFromZero);

        // E. Supplier Closing Balance = Opening Balance + Total Credit - Total Debit (Purchase Returns already included in Total Debit)
        var closingBalance = decimal.Round(openingBalance + totalCredit - totalDebit, 4, MidpointRounding.AwayFromZero);

        return Result<AccountStatementSummaryDto>.Success(new AccountStatementSummaryDto(
            supplierId,
            fromDate,
            toDate,
            openingBalance,
            totalDebit,
            totalCredit,
            totalReturns,
            closingBalance,
            "Supplier"));
    }

    private async Task<Result<AccountStatementDto>> BuildCustomerStatementAsync(AccountStatementFilterRequest request, CancellationToken ct)
    {
        var customer = await db.Customers
            .AsNoTracking()
            .Where(c => c.Id == request.PartyId)
            .Select(c => new { c.Id, c.Code, c.NameAr, c.NameEn })
            .FirstOrDefaultAsync(ct);

        if (customer is null)
            return Result<AccountStatementDto>.Failure("Sales.CustomerNotFound", "Customer not found.", ErrorType.NotFound);

        // Calculate unified summary using the shared service logic
        var summaryResult = await CalculateCustomerStatementSummaryAsync(request.PartyId, request.FromDate, request.ToDate, ct);
        if (summaryResult.IsFailure)
            return Result<AccountStatementDto>.Failure(summaryResult.Error!);

        var summary = summaryResult.Value!;
        var (fromUtc, toExclusiveUtc) = await ResolveDateBoundsAsync(request.FromDate, request.ToDate, ct);

        var rangeQuery = db.CustomerTransactions.AsNoTracking().Where(t => t.CustomerId == customer.Id);
        if (fromUtc.HasValue)
            rangeQuery = rangeQuery.Where(t => t.TransactionDateUtc >= fromUtc.Value);
        if (toExclusiveUtc.HasValue)
            rangeQuery = rangeQuery.Where(t => t.TransactionDateUtc < toExclusiveUtc.Value);

        var ordered = rangeQuery.OrderBy(t => t.TransactionDateUtc).ThenBy(t => t.Id);
        var totalCount = await ordered.CountAsync(ct);
        var skip = (request.PageNumber - 1) * request.PageSize;

        decimal priorNet = 0m;
        if (skip > 0)
        {
            priorNet = await ordered
                .Take(skip)
                .SumAsync(t => (decimal?)(t.ReceivableDelta - t.RefundPayableDelta), ct) ?? 0m;
        }

        var pageItems = await ordered
            .Skip(skip)
            .Take(request.PageSize)
            .Select(t => new
            {
                t.Id,
                t.ReferenceId,
                t.TransactionDateUtc,
                t.TransactionType,
                t.ReferenceNumber,
                t.IsReversal,
                t.Amount,
                t.ReceivableDelta,
                t.RefundPayableDelta,
                NetDelta = t.ReceivableDelta - t.RefundPayableDelta,
                t.Username,
                t.Notes
            })
            .ToListAsync(ct);

        var invoiceIds = pageItems
            .Where(t => t.TransactionType == CustomerTransactionType.SalesInvoice)
            .Select(t => t.ReferenceId)
            .Distinct()
            .ToList();

        var returnIds = pageItems
            .Where(t => t.TransactionType == CustomerTransactionType.SalesReturn)
            .Select(t => t.ReferenceId)
            .Distinct()
            .ToList();

        Dictionary<int, (SalesPaymentType PaymentType, decimal GrandTotal, decimal PaidAmount, DateOnly InvoiceDate)> invoices = [];
        Dictionary<int, decimal> initialReceipts = [];
        Dictionary<int, decimal> voucherPayments = [];
        Dictionary<int, List<AccountStatementItemLineDto>> salesInvoiceItems = [];
        Dictionary<int, List<AccountStatementItemLineDto>> salesReturnItems = [];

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
                .Where(t => !request.ToDate.HasValue || t.TransactionDate <= request.ToDate.Value)
                .GroupBy(t => t.ReferenceId)
                .Select(g => new { InvoiceId = g.Key, TotalPaid = g.Sum(t => t.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.TotalPaid, ct);

            voucherPayments = await db.FinancialVouchers.AsNoTracking()
                .Where(v => v.SalesInvoiceId.HasValue && invoiceIds.Contains(v.SalesInvoiceId.Value) && v.Status == DocumentStatus.Approved && v.VoucherType == FinancialVoucherType.CustomerCollection)
                .Where(v => !request.ToDate.HasValue || v.VoucherDate <= request.ToDate.Value)
                .GroupBy(v => v.SalesInvoiceId!.Value)
                .Select(g => new { InvoiceId = g.Key, TotalPaid = g.Sum(v => v.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.TotalPaid, ct);

            var rawInvLines = await db.SalesInvoiceLines.AsNoTracking()
                .Where(l => invoiceIds.Contains(l.SalesInvoiceId))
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
                    LineTotal = l.LineNetAmount
                })
                .ToListAsync(ct);

            salesInvoiceItems = rawInvLines
                .GroupBy(l => l.SalesInvoiceId)
                .ToDictionary(g => g.Key, g => g.Select(l => new AccountStatementItemLineDto(
                    l.ProductCode, l.ProductNameAr, l.ProductNameEn, l.UnitNameAr, l.UnitNameEn, l.Quantity, l.UnitPrice, l.LineTotal)).ToList());
        }

        if (returnIds.Count > 0)
        {
            var rawRetLines = await db.SalesReturnLines.AsNoTracking()
                .Where(l => returnIds.Contains(l.SalesReturnId))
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
                    l.LineTotal
                })
                .ToListAsync(ct);

            salesReturnItems = rawRetLines
                .GroupBy(l => l.SalesReturnId)
                .ToDictionary(g => g.Key, g => g.Select(l => new AccountStatementItemLineDto(
                    l.ProductCode, l.ProductNameAr, l.ProductNameEn, l.UnitNameAr, l.UnitNameEn, l.Quantity, l.UnitPrice, l.LineTotal)).ToList());
        }

        var running = decimal.Round(summary.OpeningBalance + priorNet, 4, MidpointRounding.AwayFromZero);
        var lines = new List<AccountStatementLineDto>(pageItems.Count);
        foreach (var item in pageItems)
        {
            running = decimal.Round(running + item.NetDelta, 4, MidpointRounding.AwayFromZero);

            decimal debit = 0m;
            decimal credit = 0m;

            if (item.TransactionType == CustomerTransactionType.SalesInvoice && !item.IsReversal)
            {
                debit = item.Amount;
                credit = item.Amount - item.ReceivableDelta; // Invoice-time cash/partial payment credited
            }
            else if (item.TransactionType == CustomerTransactionType.InvoiceReversal || (item.TransactionType == CustomerTransactionType.SalesInvoice && item.IsReversal))
            {
                debit = -item.Amount;
                credit = -(item.Amount - (-item.ReceivableDelta));
            }
            else if (item.TransactionType == CustomerTransactionType.CustomerCollection)
            {
                credit = item.IsReversal ? -item.Amount : item.Amount;
            }
            else if (item.TransactionType == CustomerTransactionType.ReceiptReversal)
            {
                credit = -item.Amount;
            }
            else if (item.TransactionType == CustomerTransactionType.SalesReturn)
            {
                credit = item.IsReversal ? -item.Amount : item.Amount;
            }
            else if (item.TransactionType == CustomerTransactionType.ReturnReversal)
            {
                credit = -item.Amount;
            }
            else if (item.TransactionType == CustomerTransactionType.CustomerRefund)
            {
                debit = item.IsReversal ? -item.Amount : item.Amount;
            }
            else if (item.TransactionType == CustomerTransactionType.OpeningBalance)
            {
                debit = item.IsReversal ? -item.Amount : item.Amount;
            }
            else if (item.TransactionType == CustomerTransactionType.OpeningBalanceReversal)
            {
                debit = -item.Amount;
            }
            else
            {
                debit = item.NetDelta >= 0m ? item.NetDelta : 0m;
                credit = item.NetDelta < 0m ? -item.NetDelta : 0m;
            }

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
                if (!request.ToDate.HasValue)
                {
                    paid = inv.PaidAmount;
                }
                else
                {
                    var initial = initialReceipts.TryGetValue(item.ReferenceId, out var initVal)
                        ? initVal
                        : (inv.PaymentType == SalesPaymentType.Cash && inv.InvoiceDate <= request.ToDate.Value ? inv.GrandTotal : 0m);
                    var voucher = voucherPayments.TryGetValue(item.ReferenceId, out var vVal) ? vVal : 0m;
                    paid = Math.Min(inv.GrandTotal, initial + voucher);
                }

                paidAmount = decimal.Round(paid, 4, MidpointRounding.AwayFromZero);
                invoiceDebt = decimal.Round(Math.Max(0m, inv.GrandTotal - paid), 4, MidpointRounding.AwayFromZero);
            }

            IReadOnlyList<AccountStatementItemLineDto>? custItemLines = null;
            if (item.TransactionType == CustomerTransactionType.SalesInvoice && salesInvoiceItems.TryGetValue(item.ReferenceId, out var cInvItems))
                custItemLines = cInvItems;
            else if (item.TransactionType == CustomerTransactionType.SalesReturn && salesReturnItems.TryGetValue(item.ReferenceId, out var cRetItems))
                custItemLines = cRetItems;

            lines.Add(new AccountStatementLineDto(
                item.Id,
                item.TransactionDateUtc,
                item.TransactionType.ToString(),
                item.ReferenceNumber,
                item.IsReversal,
                debit,
                credit,
                running,
                item.Username,
                item.Notes,
                invType,
                invTypeAr,
                invTypeEn,
                paidAmount,
                invoiceDebt,
                custItemLines));
        }

        var paged = new PagedResult<AccountStatementLineDto>(lines, totalCount, request.PageNumber, request.PageSize);
        return Result<AccountStatementDto>.Success(new AccountStatementDto(
            customer.Id,
            customer.Code,
            customer.NameAr,
            customer.NameEn,
            request.FromDate,
            request.ToDate,
            summary.OpeningBalance,
            summary.TotalDebit,
            summary.TotalCredit,
            summary.TotalReturns,
            summary.ClosingBalance,
            paged));
    }

    private async Task<Result<AccountStatementDto>> BuildSupplierStatementAsync(AccountStatementFilterRequest request, CancellationToken ct)
    {
        var supplier = await db.Suppliers
            .AsNoTracking()
            .Where(s => s.Id == request.PartyId)
            .Select(s => new { s.Id, s.Code, s.NameAr, s.NameEn })
            .FirstOrDefaultAsync(ct);

        if (supplier is null)
            return Result<AccountStatementDto>.Failure("Purchasing.SupplierNotFound", "Supplier not found.", ErrorType.NotFound);

        // Calculate unified summary using the shared service logic
        var summaryResult = await CalculateSupplierStatementSummaryAsync(request.PartyId, request.FromDate, request.ToDate, ct);
        if (summaryResult.IsFailure)
            return Result<AccountStatementDto>.Failure(summaryResult.Error!);

        var summary = summaryResult.Value!;
        var (fromUtc, toExclusiveUtc) = await ResolveDateBoundsAsync(request.FromDate, request.ToDate, ct);

        var rangeQuery = db.SupplierTransactions.AsNoTracking().Where(t => t.SupplierId == supplier.Id);
        if (fromUtc.HasValue)
            rangeQuery = rangeQuery.Where(t => t.TransactionDateUtc >= fromUtc.Value);
        if (toExclusiveUtc.HasValue)
            rangeQuery = rangeQuery.Where(t => t.TransactionDateUtc < toExclusiveUtc.Value);

        var ordered = rangeQuery.OrderBy(t => t.TransactionDateUtc).ThenBy(t => t.Id);
        var totalCount = await ordered.CountAsync(ct);
        var skip = (request.PageNumber - 1) * request.PageSize;

        decimal priorNet = 0m;
        if (skip > 0)
        {
            priorNet = await ordered
                .Take(skip)
                .SumAsync(t => (decimal?)(t.PayableDelta - t.RefundReceivableDelta), ct) ?? 0m;
        }

        var pageItems = await ordered
            .Skip(skip)
            .Take(request.PageSize)
            .Select(t => new
            {
                t.Id,
                t.ReferenceId,
                t.TransactionDateUtc,
                t.TransactionType,
                t.ReferenceNumber,
                t.IsReversal,
                t.Amount,
                t.PayableDelta,
                t.RefundReceivableDelta,
                NetDelta = t.PayableDelta - t.RefundReceivableDelta,
                t.Username,
                t.Notes
            })
            .ToListAsync(ct);

        var purInvoiceIds = pageItems
            .Where(t => t.TransactionType == SupplierTransactionType.PurchaseInvoice)
            .Select(t => t.ReferenceId)
            .Distinct()
            .ToList();

        var purReturnIds = pageItems
            .Where(t => t.TransactionType == SupplierTransactionType.PurchaseReturn)
            .Select(t => t.ReferenceId)
            .Distinct()
            .ToList();

        Dictionary<int, List<AccountStatementItemLineDto>> purchaseInvoiceItems = [];
        Dictionary<int, List<AccountStatementItemLineDto>> purchaseReturnItems = [];
        Dictionary<int, string> autoInvoicePayments = [];

        if (purInvoiceIds.Count > 0)
        {
            var rawPurLines = await db.PurchaseInvoiceLines.AsNoTracking()
                .Where(l => purInvoiceIds.Contains(l.PurchaseInvoiceId))
                .OrderBy(l => l.Id)
                .Select(l => new
                {
                    l.PurchaseInvoiceId,
                    ProductCode = l.Product.Code,
                    ProductNameAr = l.Product.NameAr,
                    ProductNameEn = l.Product.NameEn,
                    UnitNameAr = l.Unit.NameAr,
                    UnitNameEn = l.Unit.NameEn,
                    l.Quantity,
                    l.UnitPrice,
                    LineTotal = l.LineNetAmount
                })
                .ToListAsync(ct);

            purchaseInvoiceItems = rawPurLines
                .GroupBy(l => l.PurchaseInvoiceId)
                .ToDictionary(g => g.Key, g => g.Select(l => new AccountStatementItemLineDto(
                    l.ProductCode, l.ProductNameAr, l.ProductNameEn, l.UnitNameAr, l.UnitNameEn, l.Quantity, l.UnitPrice, l.LineTotal)).ToList());

            var autoPays = await db.SupplierPayments.AsNoTracking()
                .Where(p => p.PurchaseInvoiceId.HasValue && purInvoiceIds.Contains(p.PurchaseInvoiceId.Value) && p.IsAutoGeneratedFromInvoice && p.Status == DocumentStatus.Approved)
                .Select(p => new { InvoiceId = p.PurchaseInvoiceId!.Value, p.PaymentNumber, p.Amount })
                .ToListAsync(ct);

            autoInvoicePayments = autoPays
                .GroupBy(p => p.InvoiceId)
                .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(p => $"{p.PaymentNumber} ({p.Amount:N2})")));
        }

        if (purReturnIds.Count > 0)
        {
            var rawPurRetLines = await db.PurchaseReturnLines.AsNoTracking()
                .Where(l => purReturnIds.Contains(l.PurchaseReturnId))
                .OrderBy(l => l.Id)
                .Select(l => new
                {
                    l.PurchaseReturnId,
                    ProductCode = l.Product.Code,
                    ProductNameAr = l.Product.NameAr,
                    ProductNameEn = l.Product.NameEn,
                    UnitNameAr = l.Unit.NameAr,
                    UnitNameEn = l.Unit.NameEn,
                    l.Quantity,
                    l.UnitPrice,
                    l.LineTotal
                })
                .ToListAsync(ct);

            purchaseReturnItems = rawPurRetLines
                .GroupBy(l => l.PurchaseReturnId)
                .ToDictionary(g => g.Key, g => g.Select(l => new AccountStatementItemLineDto(
                    l.ProductCode, l.ProductNameAr, l.ProductNameEn, l.UnitNameAr, l.UnitNameEn, l.Quantity, l.UnitPrice, l.LineTotal)).ToList());
        }

        var running = decimal.Round(summary.OpeningBalance + priorNet, 4, MidpointRounding.AwayFromZero);
        var lines = new List<AccountStatementLineDto>(pageItems.Count);
        foreach (var item in pageItems)
        {
            running = decimal.Round(running + item.NetDelta, 4, MidpointRounding.AwayFromZero);

            decimal credit = 0m;
            decimal debit = 0m;

            if (item.TransactionType == SupplierTransactionType.PurchaseInvoice && !item.IsReversal)
            {
                credit = item.Amount;
                debit = item.Amount - item.PayableDelta; // Invoice-time payment debited
            }
            else if (item.TransactionType == SupplierTransactionType.InvoiceReversal || (item.TransactionType == SupplierTransactionType.PurchaseInvoice && item.IsReversal))
            {
                credit = -item.Amount;
                debit = -(item.Amount - (-item.PayableDelta));
            }
            else if (item.TransactionType == SupplierTransactionType.SupplierPayment)
            {
                debit = item.IsReversal ? -item.Amount : item.Amount;
            }
            else if (item.TransactionType == SupplierTransactionType.PaymentReversal)
            {
                debit = -item.Amount;
            }
            else if (item.TransactionType == SupplierTransactionType.PurchaseReturn)
            {
                debit = item.IsReversal ? -item.Amount : item.Amount;
            }
            else if (item.TransactionType == SupplierTransactionType.ReturnReversal)
            {
                debit = -item.Amount;
            }
            else if (item.TransactionType == SupplierTransactionType.SupplierRefund)
            {
                credit = item.IsReversal ? -item.Amount : item.Amount;
            }
            else if (item.TransactionType == SupplierTransactionType.OpeningBalance)
            {
                credit = item.IsReversal ? -item.Amount : item.Amount;
            }
            else if (item.TransactionType == SupplierTransactionType.OpeningBalanceReversal)
            {
                credit = -item.Amount;
            }
            else
            {
                credit = item.NetDelta >= 0m ? item.NetDelta : 0m;
                debit = item.NetDelta < 0m ? -item.NetDelta : 0m;
            }

            IReadOnlyList<AccountStatementItemLineDto>? suppItemLines = null;
            string? linkedPaymentNumbers = null;
            var lineNotes = item.Notes;
            if (item.TransactionType == SupplierTransactionType.PurchaseInvoice)
            {
                if (purchaseInvoiceItems.TryGetValue(item.ReferenceId, out var sInvItems))
                    suppItemLines = sInvItems;
                if (autoInvoicePayments.TryGetValue(item.ReferenceId, out var payNums))
                {
                    linkedPaymentNumbers = payNums;
                    lineNotes = string.IsNullOrWhiteSpace(lineNotes)
                        ? $"Paid via: {payNums}"
                        : $"{lineNotes} | Paid via: {payNums}";
                }
            }
            else if (item.TransactionType == SupplierTransactionType.PurchaseReturn && purchaseReturnItems.TryGetValue(item.ReferenceId, out var sRetItems))
            {
                suppItemLines = sRetItems;
            }

            lines.Add(new AccountStatementLineDto(
                item.Id,
                item.TransactionDateUtc,
                item.TransactionType.ToString(),
                item.ReferenceNumber,
                item.IsReversal,
                debit,
                credit,
                running,
                item.Username,
                lineNotes,
                ItemLines: suppItemLines,
                LinkedPaymentNumbers: linkedPaymentNumbers));
        }

        var paged = new PagedResult<AccountStatementLineDto>(lines, totalCount, request.PageNumber, request.PageSize);
        return Result<AccountStatementDto>.Success(new AccountStatementDto(
            supplier.Id,
            supplier.Code,
            supplier.NameAr,
            supplier.NameEn,
            request.FromDate,
            request.ToDate,
            summary.OpeningBalance,
            summary.TotalDebit,
            summary.TotalCredit,
            summary.TotalReturns,
            summary.ClosingBalance,
            paged));
    }

    private async Task<Result<ExportFileResponse>> ExportStatementAsync(
        bool isCustomer,
        AccountStatementFilterRequest request,
        bool isArabic,
        bool isPdf,
        CancellationToken ct)
    {
        var requiredPermission = isCustomer ? Permissions.Sales.Export : Permissions.Purchasing.Export;
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Treasury.Export) is not null &&
            currentUser.CheckPermission<ExportFileResponse>(requiredPermission) is not null)
        {
            return Result<ExportFileResponse>.Failure("Auth.Forbidden", "Permission required to export statements.", ErrorType.Forbidden);
        }

        var statementRequest = new AccountStatementFilterRequest
        {
            PartyId = request.PartyId,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            PageNumber = 1,
            PageSize = MaxExportRows
        };

        var result = isCustomer
            ? await GetCustomerStatementAsync(statementRequest, ct)
            : await GetSupplierStatementAsync(statementRequest, ct);

        if (result.IsFailure)
            return Result<ExportFileResponse>.Failure(result.Error!);

        var st = result.Value!;
        var title = isCustomer
            ? (isArabic ? $"كشف حساب عميل - {st.PartyNameAr}" : $"Customer Statement - {st.PartyNameEn}")
            : (isArabic ? $"كشف حساب مورد - {st.PartyNameAr}" : $"Supplier Statement - {st.PartyNameEn}");

        var columns = new List<ExportColumn<AccountStatementLineDto>>
        {
            new(isArabic ? "التاريخ" : "Date", x => x.TransactionDateUtc.ToString("yyyy-MM-dd HH:mm")),
            new(isArabic ? "نوع الحركة" : "Type", x => x.TransactionTypeLabel),
            new(isArabic ? "المرجع" : "Reference", x => x.ReferenceNumber)
        };

        if (isCustomer)
        {
            columns.Add(new(isArabic ? "نوع الفاتورة" : "Invoice Type", x => isArabic ? (x.InvoiceTypeAr ?? "-") : (x.InvoiceTypeEn ?? "-")));
            columns.Add(new(isArabic ? "المدفوع" : "Paid Amount", x => x.PaidAmount.HasValue ? x.PaidAmount.Value.ToString("N2") : "-"));
            columns.Add(new(isArabic ? "مديونية الفاتورة" : "Invoice Debt", x => x.InvoiceDebt.HasValue ? x.InvoiceDebt.Value.ToString("N2") : "-"));
        }

        columns.Add(new(isArabic ? "مدين" : "Debit", x => x.Debit));
        columns.Add(new(isArabic ? "دائن" : "Credit", x => x.Credit));
        columns.Add(new(isArabic ? "الرصيد التراكمي" : "Running Balance", x => x.RunningBalance));
        columns.Add(new(isArabic ? "ملاحظات" : "Notes", x => x.Notes ?? string.Empty));

        var exportRows = new List<AccountStatementLineDto>();
        foreach (var line in st.Lines.Items)
        {
            exportRows.Add(line);
            if (line.ItemLines is { Count: > 0 })
            {
                foreach (var il in line.ItemLines)
                {
                    var itemName = isArabic ? il.ProductNameAr : il.ProductNameEn;
                    var unitName = isArabic ? il.UnitNameAr : il.UnitNameEn;
                    var detailText = isArabic
                        ? $"   • {il.ProductCode} - {itemName} | الكمية: {QuantityFormatting.Format(il.Quantity)} {unitName} | السعر: {il.UnitPrice:N2} | الإجمالي: {il.LineTotal:N2}"
                        : $"   • {il.ProductCode} - {itemName} | Qty: {QuantityFormatting.Format(il.Quantity)} {unitName} | Price: {il.UnitPrice:N2} | Total: {il.LineTotal:N2}";

                    exportRows.Add(new AccountStatementLineDto(
                        0,
                        line.TransactionDateUtc,
                        isArabic ? "تفصيل صنف" : "Item",
                        il.ProductCode,
                        false,
                        0m,
                        0m,
                        0m,
                        null,
                        detailText));
                }
            }
        }

        if (isPdf)
        {
            return Result<ExportFileResponse>.Success(pdfExport.ExportTable(
                title,
                isCustomer ? "CustomerStatement" : "SupplierStatement",
                isArabic,
                exportRows,
                columns));
        }

        return Result<ExportFileResponse>.Success(excelExport.Export(
            title,
            isCustomer ? "CustomerStatement" : "SupplierStatement",
            exportRows,
            columns));
    }

    private async Task<(DateTimeOffset? FromUtc, DateTimeOffset? ToExclusiveUtc)> ResolveDateBoundsAsync(DateOnly? fromDate, DateOnly? toDate, CancellationToken ct)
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
}
