using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Expenses;
using SalesSystem.Application.Modules.Reports;
using SalesSystem.Contracts.Analytics;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Entities.Inventory;

namespace SalesSystem.Application.Modules.Analytics;

public sealed class AnalyticsService : IAnalyticsService
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUser;
    private readonly ISystemSettingsAccessor _settingsAccessor;
    private readonly IExcelExportService _excelExport;
    private readonly IPdfExportService _pdfExport;
    private readonly IValidator<AnalyticsFilterRequest> _validator;
    private readonly ILogger<AnalyticsService> _logger;

    public AnalyticsService(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        ISystemSettingsAccessor settingsAccessor,
        IExcelExportService excelExport,
        IPdfExportService pdfExport,
        IValidator<AnalyticsFilterRequest> validator,
        ILogger<AnalyticsService> logger)
    {
        _dbContext = dbContext;
        _currentUser = currentUser;
        _settingsAccessor = settingsAccessor;
        _excelExport = excelExport;
        _pdfExport = pdfExport;
        _validator = validator;
        _logger = logger;
    }

    public async Task<Result<DashboardAnalyticsDto>> GetDashboardAnalyticsAsync(
        AnalyticsFilterRequest request,
        CancellationToken ct = default)
    {
        if (_currentUser.CheckPermission<DashboardAnalyticsDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await BuildDashboardAnalyticsCoreAsync(request, ct);
    }

    private async Task<Result<DashboardAnalyticsDto>> BuildDashboardAnalyticsCoreAsync(
        AnalyticsFilterRequest request,
        CancellationToken ct)
    {
        var validationResult = await _validator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
        {
            var first = validationResult.Errors[0];
            return Result<DashboardAnalyticsDto>.Failure("Validation.Failed", first.ErrorMessage, ErrorType.Validation);
        }

        // 1. Resolve date period
        var (fromDate, toDate) = await ResolveDatePeriodAsync(request, ct);

        // 2. Query Sales Invoices (Approved)
        var invQuery = _dbContext.SalesInvoices.AsNoTracking()
            .Where(i => i.Status == DocumentStatus.Approved && i.InvoiceDate >= fromDate && i.InvoiceDate <= toDate);

        if (request.WarehouseId.HasValue)
            invQuery = invQuery.Where(i => i.WarehouseId == request.WarehouseId.Value);

        var approvedInvoices = await invQuery
            .Select(i => new
            {
                i.Id,
                i.InvoiceNumber,
                i.InvoiceDate,
                i.GoodsSubtotal,
                i.HeaderDiscountAmount,
                i.GrandTotal,
                i.TotalCostOfGoodsSold,
                i.CustomerId,
                i.SalesRepresentativeId,
                i.WarehouseId
            })
            .ToListAsync(ct);

        // 3. Query Sales Returns (Approved)
        var retQuery = _dbContext.SalesReturns.AsNoTracking()
            .Where(r => r.Status == DocumentStatus.Approved && r.ReturnDate >= fromDate && r.ReturnDate <= toDate);

        if (request.WarehouseId.HasValue)
            retQuery = retQuery.Where(r => r.WarehouseId == request.WarehouseId.Value);

        var approvedReturns = await retQuery
            .Select(r => new
            {
                r.Id,
                r.ReturnDate,
                r.Subtotal,
                r.TotalReturnAmount,
                r.ReturnedCostOfGoodsSold,
                r.CustomerId,
                r.WarehouseId,
                SalesRepresentativeId = r.SalesInvoice.SalesRepresentativeId
            })
            .ToListAsync(ct);

        // 4. Query Purchase Invoices (Approved) for Sales vs Purchases
        var purQuery = _dbContext.PurchaseInvoices.AsNoTracking()
            .Where(p => p.Status == DocumentStatus.Approved && p.InvoiceDate >= fromDate && p.InvoiceDate <= toDate);

        if (request.WarehouseId.HasValue)
            purQuery = purQuery.Where(p => p.WarehouseId == request.WarehouseId.Value);

        var approvedPurchases = await purQuery
            .Select(p => new
            {
                p.Id,
                p.InvoiceDate,
                p.GrandTotal,
                p.WarehouseId
            })
            .ToListAsync(ct);

        // 5. Query Canonical Approved Operating Expenses (Expenses + ExpensePayment Vouchers + VehicleExpenses)
        // Company-wide overhead across the date window; custody movements and capitalized purchase costs are excluded.
        var approvedExpenses = await CanonicalOperatingExpenseQuery.GetApprovedAsync(
            _dbContext,
            new CanonicalOperatingExpenseFilter(FromDate: fromDate, ToDate: toDate),
            ct);

        // 6. Calculate Top-Level Financial Figures
        var grossSales = approvedInvoices.Sum(x => x.GoodsSubtotal);
        var totalInvoiceNet = approvedInvoices.Sum(x => x.GrandTotal);
        var salesReturnsAmount = approvedReturns.Sum(x => x.TotalReturnAmount);

        // Net Sales after discounts and returns
        var totalNetSales = RoundMoney(totalInvoiceNet - salesReturnsAmount);

        // Cost of Goods Sold (Invoice COGS - Returns COGS)
        var salesCOGS = approvedInvoices.Sum(x => x.TotalCostOfGoodsSold);
        var returnCOGS = approvedReturns.Sum(x => x.ReturnedCostOfGoodsSold);
        var netCOGS = RoundMoney(salesCOGS - returnCOGS);

        // Gross Profit = Net Sales - Net COGS
        var grossProfit = RoundMoney(totalNetSales - netCOGS);
        var grossProfitMargin = totalNetSales > 0 ? RoundMoney((grossProfit / totalNetSales) * 100m) : 0m;

        // Operating Expenses (Canonical approved operating expenses, avoiding double-counting capitalized purchase costs & custody movements)
        var totalOperatingExpenses = RoundMoney(approvedExpenses.Sum(x => x.Amount));

        // Net Profit = Gross Profit - Operating Expenses
        var netProfit = RoundMoney(grossProfit - totalOperatingExpenses);
        var netProfitMargin = totalNetSales > 0 ? RoundMoney((netProfit / totalNetSales) * 100m) : 0m;

        // 7. Live Balance Figures
        var customerReceivables = RoundMoney(await _dbContext.CustomerBalances.AsNoTracking()
            .SumAsync(c => c.ReceivableBalance, ct));

        var supplierPayables = RoundMoney(await _dbContext.SupplierBalances.AsNoTracking()
            .SumAsync(s => s.PayableBalance, ct));

        var cashTreasuryBalance = RoundMoney(await _dbContext.CashTreasuries.AsNoTracking()
            .SumAsync(t => t.CurrentBalance, ct));

        var bankBalances = RoundMoney(await _dbContext.BankAccounts.AsNoTracking()
            .Where(b => b.IsActive)
            .SumAsync(b => b.CurrentBalance, ct));

        var totalLiquidity = RoundMoney(cashTreasuryBalance + bankBalances);

        // 8. Inventory Balances & Valuation
        var balQuery = _dbContext.StockBalances.AsNoTracking()
            .Include(b => b.Warehouse)
            .Include(b => b.Product).ThenInclude(p => p.Category)
            .Include(b => b.ProductBatch)
            .AsQueryable();

        if (request.WarehouseId.HasValue)
            balQuery = balQuery.Where(b => b.WarehouseId == request.WarehouseId.Value);

        var stockBalances = await balQuery.ToListAsync(ct);

        var costsDict = await _dbContext.ProductCosts.AsNoTracking()
            .ToDictionaryAsync(c => c.ProductId, c => c.AverageCost, ct);

        decimal availableQty = 0m;
        decimal totalInventoryValuation = 0m;
        decimal damagedQty = 0m;
        decimal damagedValue = 0m;
        decimal expiredQty = 0m;
        decimal expiredValue = 0m;
        var distinctProductIds = new HashSet<int>();

        foreach (var b in stockBalances)
        {
            distinctProductIds.Add(b.ProductId);
            costsDict.TryGetValue(b.ProductId, out var avgCost);

            if (b.StockStatus == StockStatus.Available)
            {
                availableQty += b.QuantityOnHand;
                totalInventoryValuation += RoundMoney(b.QuantityOnHand * avgCost);
            }
            else if (b.StockStatus == StockStatus.Damaged)
            {
                damagedQty += b.QuantityOnHand;
                damagedValue += RoundMoney(b.QuantityOnHand * avgCost);
            }
            else if (b.StockStatus == StockStatus.Expired)
            {
                expiredQty += b.QuantityOnHand;
                expiredValue += RoundMoney(b.QuantityOnHand * avgCost);
            }
        }

        totalInventoryValuation = RoundMoney(totalInventoryValuation);
        damagedValue = RoundMoney(damagedValue);
        expiredValue = RoundMoney(expiredValue);

        var kpis = new DashboardKpisDto(
            TotalSales: totalNetSales,
            GrossSales: RoundMoney(grossSales),
            SalesReturns: RoundMoney(salesReturnsAmount),
            CostOfGoodsSold: netCOGS,
            GrossProfit: grossProfit,
            GrossProfitMargin: grossProfitMargin,
            OperatingExpenses: totalOperatingExpenses,
            NetProfit: netProfit,
            NetProfitMargin: netProfitMargin,
            CustomerReceivables: customerReceivables,
            SupplierPayables: supplierPayables,
            InventoryValue: totalInventoryValuation,
            CashTreasuryBalance: cashTreasuryBalance,
            BankBalances: bankBalances,
            TotalLiquidity: totalLiquidity,
            InvoicesCount: approvedInvoices.Count,
            PeriodStartDate: fromDate,
            PeriodEndDate: toDate);

        // 9. Monthly Trends
        var monthlyTrends = BuildMonthlyTrends(fromDate, toDate, approvedInvoices, approvedReturns, approvedPurchases, approvedExpenses);

        // 10. Top Representatives & Company-Wide Collections Reconciliation Analysis
        var repAnalytics = await BuildTopRepresentativesAsync(fromDate, toDate, request.WarehouseId, totalNetSales, approvedInvoices, approvedReturns, ct);
        var topRepresentatives = repAnalytics.TopRepresentatives;

        var reconciledKpis = kpis with
        {
            AssignedCollections = repAnalytics.AssignedCollections,
            UnassignedCollections = repAnalytics.UnassignedCollections,
            TotalCollections = RoundMoney(repAnalytics.AssignedCollections + repAnalytics.UnassignedCollections),
            AreOperatingExpensesCompanyWide = true
        };

        // 11. Top Customers Analysis & Credit Exposure
        var customerData = await BuildTopCustomersAndCreditRiskAsync(totalNetSales, approvedInvoices, ct);
        var topCustomers = customerData.TopCustomers;
        var customerCreditRisk = customerData.CreditRisk;

        // 12. Product Performance (Top & Low performing)
        var productRankings = await BuildProductRankingsAsync(fromDate, toDate, request.WarehouseId, ct);
        var topProducts = productRankings.TopProducts;
        var lowPerformingProducts = productRankings.LowPerforming;

        // 13. Category Breakdown
        var categorySales = await BuildCategorySalesBreakdownAsync(fromDate, toDate, request.WarehouseId, totalNetSales, ct);

        // 14. Warehouse Breakdown
        var warehouseSales = await BuildWarehouseSalesBreakdownAsync(approvedInvoices, stockBalances, costsDict, totalNetSales, ct);

        // 15. Expense Breakdown
        var expenseBreakdown = BuildExpenseCategoryBreakdown(approvedExpenses, totalOperatingExpenses);

        // 16. Inventory Health & Aging Analysis
        var runtimeSettings = await _settingsAccessor.GetRuntimeSettingsAsync(ct);
        var businessToday = BusinessTimeZoneResolver.ToBusinessDate(DateTimeOffset.UtcNow, runtimeSettings.BusinessTimeZoneId);
        var inventoryAnalysis = BuildInventoryAnalysis(
            stockBalances,
            costsDict,
            distinctProductIds.Count,
            totalInventoryValuation,
            availableQty,
            damagedQty,
            damagedValue,
            expiredQty,
            expiredValue,
            netCOGS,
            businessToday);

        var result = new DashboardAnalyticsDto(
            Filter: request with { FromDate = fromDate, ToDate = toDate },
            Kpis: reconciledKpis,
            MonthlyTrends: monthlyTrends,
            TopRepresentatives: topRepresentatives,
            TopCustomers: topCustomers,
            TopProducts: topProducts,
            LowPerformingProducts: lowPerformingProducts,
            CategorySales: categorySales,
            WarehouseSales: warehouseSales,
            ExpenseBreakdown: expenseBreakdown,
            InventoryAnalysis: inventoryAnalysis,
            CustomerCreditRisk: customerCreditRisk);

        return Result<DashboardAnalyticsDto>.Success(result);
    }

    public async Task<Result<ExportFileResponse>> ExportDashboardExcelAsync(
        AnalyticsFilterRequest request,
        CancellationToken ct = default)
    {
        if (_currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var dataRes = await BuildDashboardAnalyticsCoreAsync(request, ct);
        if (dataRes.IsFailure)
            return Result<ExportFileResponse>.Failure(dataRes.Error!);

        var header = await BuildExportHeaderAsync("لوحة تحليلات الإدارة العليا", "Executive Management Analytics Dashboard", dataRes.Value!.Filter.FromDate, dataRes.Value!.Filter.ToDate, ct);
        var export = _excelExport.ExportDashboardExcel(header, dataRes.Value!);
        return Result<ExportFileResponse>.Success(export);
    }

    public async Task<Result<ExportFileResponse>> ExportDashboardPdfAsync(
        AnalyticsFilterRequest request,
        bool isRtl = true,
        CancellationToken ct = default)
    {
        if (_currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var dataRes = await BuildDashboardAnalyticsCoreAsync(request, ct);
        if (dataRes.IsFailure)
            return Result<ExportFileResponse>.Failure(dataRes.Error!);

        var header = await BuildExportHeaderAsync("لوحة تحليلات الإدارة العليا", "Executive Management Analytics Dashboard", dataRes.Value!.Filter.FromDate, dataRes.Value!.Filter.ToDate, ct);
        var export = _pdfExport.ExportDashboardPdf(header, dataRes.Value!, isRtl);
        return Result<ExportFileResponse>.Success(export);
    }

    #region Helper Calculation Methods

    private async Task<(DateOnly FromDate, DateOnly ToDate)> ResolveDatePeriodAsync(
        AnalyticsFilterRequest request,
        CancellationToken ct)
    {
        if (request.FromDate.HasValue && request.ToDate.HasValue)
            return (request.FromDate.Value, request.ToDate.Value);

        try
        {
            var fy = await _settingsAccessor.GetActiveFinancialYearPeriodAsync(ct);

            if (request.FinancialYear.HasValue)
            {
                var year = request.FinancialYear.Value;
                if (fy.Mode == FinancialYearMode.Custom && year == fy.StartDate.Year)
                {
                    return (request.FromDate ?? fy.StartDate, request.ToDate ?? fy.EndDate);
                }

                var yrFrom = new DateOnly(year, 1, 1);
                var yrTo = new DateOnly(year, 12, 31);
                return (request.FromDate ?? yrFrom, request.ToDate ?? yrTo);
            }

            var resolvedFrom = request.FromDate
                ?? (request.ToDate.HasValue && request.ToDate.Value < fy.StartDate
                    ? new DateOnly(request.ToDate.Value.Year, 1, 1)
                    : fy.StartDate);
            var resolvedTo = request.ToDate
                ?? (request.FromDate.HasValue && request.FromDate.Value > fy.EndDate
                    ? new DateOnly(request.FromDate.Value.Year, 12, 31)
                    : fy.EndDate);
            return (resolvedFrom, resolvedTo);
        }
        catch
        {
            DateOnly today;
            try
            {
                var rt = await _settingsAccessor.GetRuntimeSettingsAsync(ct);
                today = BusinessTimeZoneResolver.ToBusinessDate(DateTimeOffset.UtcNow, rt.BusinessTimeZoneId);
            }
            catch
            {
                today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
            }
            var fallbackYear = request.FinancialYear ?? today.Year;
            return (
                request.FromDate ?? new DateOnly(fallbackYear, 1, 1),
                request.ToDate ?? new DateOnly(fallbackYear, 12, 31));
        }
    }

    private static IReadOnlyList<MonthlyTrendPointDto> BuildMonthlyTrends(
        DateOnly fromDate,
        DateOnly toDate,
        dynamic approvedInvoices,
        dynamic approvedReturns,
        dynamic approvedPurchases,
        IReadOnlyList<CanonicalOperatingExpenseItem> approvedExpenses)
    {
        var months = new List<MonthlyTrendPointDto>();
        var cur = new DateOnly(fromDate.Year, fromDate.Month, 1);
        var endMonth = new DateOnly(toDate.Year, toDate.Month, 1);

        while (cur <= endMonth)
        {
            var y = cur.Year;
            var m = cur.Month;
            var key = $"{y:D4}-{m:D2}";
            var nameEn = cur.ToString("MMM yyyy");
            var nameAr = GetArabicMonthYear(cur);

            // Invoices in month
            decimal invTotal = 0m;
            decimal invCogs = 0m;
            foreach (var inv in approvedInvoices)
            {
                DateOnly d = inv.InvoiceDate;
                if (d.Year == y && d.Month == m)
                {
                    invTotal += inv.GrandTotal;
                    invCogs += inv.TotalCostOfGoodsSold;
                }
            }

            // Returns in month
            decimal retTotal = 0m;
            decimal retCogs = 0m;
            foreach (var ret in approvedReturns)
            {
                DateOnly d = ret.ReturnDate;
                if (d.Year == y && d.Month == m)
                {
                    retTotal += ret.TotalReturnAmount;
                    retCogs += ret.ReturnedCostOfGoodsSold;
                }
            }

            // Purchases in month
            decimal purTotal = 0m;
            foreach (var pur in approvedPurchases)
            {
                DateOnly d = pur.InvoiceDate;
                if (d.Year == y && d.Month == m)
                {
                    purTotal += pur.GrandTotal;
                }
            }

            // Expenses in month
            decimal expTotal = 0m;
            foreach (var exp in approvedExpenses)
            {
                DateOnly d = exp.ExpenseDate;
                if (d.Year == y && d.Month == m)
                {
                    expTotal += exp.Amount;
                }
            }

            var netSales = RoundMoney(invTotal - retTotal);
            var netMonthCogs = RoundMoney(invCogs - retCogs);
            var grossProfit = RoundMoney(netSales - netMonthCogs);
            var netProfit = RoundMoney(grossProfit - expTotal);

            months.Add(new MonthlyTrendPointDto(
                MonthKey: key,
                MonthNameAr: nameAr,
                MonthNameEn: nameEn,
                SalesAmount: netSales,
                PurchasesAmount: RoundMoney(purTotal),
                CostOfGoodsSold: netMonthCogs,
                GrossProfit: grossProfit,
                OperatingExpenses: RoundMoney(expTotal),
                NetProfit: netProfit));

            cur = cur.AddMonths(1);
        }

        return months;
    }

    private async Task<(IReadOnlyList<TopRepresentativeDto> TopRepresentatives, decimal AssignedCollections, decimal UnassignedCollections)> BuildTopRepresentativesAsync(
        DateOnly fromDate,
        DateOnly toDate,
        int? warehouseId,
        decimal totalNetSales,
        dynamic approvedInvoices,
        dynamic approvedReturns,
        CancellationToken ct)
    {
        var reps = await _dbContext.SalesRepresentatives.AsNoTracking()
            .OrderBy(r => r.Code)
            .ToListAsync(ct);

        // Sales and invoice counts by rep (real reps only; Unassigned is never ranked)
        var repSales = new Dictionary<int, (decimal Sales, int Count)>();
        foreach (var inv in approvedInvoices)
        {
            if (inv.SalesRepresentativeId is int repId)
            {
                repSales.TryGetValue(repId, out var val);
                repSales[repId] = (val.Sales + inv.GrandTotal, val.Count + 1);
            }
        }

        // Returns by rep
        var repReturns = new Dictionary<int, decimal>();
        foreach (var ret in approvedReturns)
        {
            if (ret.SalesRepresentativeId is int repId)
            {
                repReturns.TryGetValue(repId, out var val);
                repReturns[repId] = val + ret.TotalReturnAmount;
            }
        }

        // Source A: Invoice-time cash & partial receipts (FinancialTransactions.SalesReceipt), including NULL-rep invoices
        const int unassignedId = RepresentativeAttributionHelper.UnassignedRepresentativeId;
        var invoiceReceiptQuery =
            from ft in _dbContext.FinancialTransactions.AsNoTracking()
            join i in _dbContext.SalesInvoices.AsNoTracking() on ft.ReferenceId equals i.Id
            where ft.ReferenceType == "SalesInvoice" &&
                  ft.TransactionType == FinancialTransactionType.SalesReceipt &&
                  !ft.IsReversal &&
                  i.Status == DocumentStatus.Approved &&
                  ft.TransactionDate >= fromDate &&
                  ft.TransactionDate <= toDate
            select new { RepId = i.SalesRepresentativeId ?? unassignedId, i.WarehouseId, ft.Amount };

        if (warehouseId.HasValue)
            invoiceReceiptQuery = invoiceReceiptQuery.Where(x => x.WarehouseId == warehouseId.Value);

        var repInvoiceCollections = await invoiceReceiptQuery
            .GroupBy(x => x.RepId)
            .Select(g => new { RepId = g.Key, Collected = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.RepId, x => x.Collected, ct);

        // Source B: Approved CustomerCollection vouchers
        // Linked vouchers follow invoice rep strictly; unlinked follow customer current rep (null = Unassigned).
        var collections = await _dbContext.FinancialVouchers.AsNoTracking()
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.CustomerCollection &&
                        v.VoucherDate >= fromDate &&
                        v.VoucherDate <= toDate)
            .Select(v => new
            {
                v.SalesInvoiceId,
                v.Amount,
                InvoiceRepId = v.SalesInvoice != null ? v.SalesInvoice.SalesRepresentativeId : null,
                InvoiceWarehouseId = v.SalesInvoice != null ? (int?)v.SalesInvoice.WarehouseId : null,
                CustomerRepId = v.Customer != null ? v.Customer.SalesRepresentativeId : null
            })
            .ToListAsync(ct);

        var repVoucherCollections = new Dictionary<int, decimal>();
        decimal unassignedVoucherCollections = 0m;
        foreach (var c in collections)
        {
            if (warehouseId.HasValue && c.InvoiceWarehouseId.HasValue && c.InvoiceWarehouseId.Value != warehouseId.Value)
                continue;

            var resolvedRepId = RepresentativeAttributionHelper.ResolveVoucherRepresentativeId(
                c.SalesInvoiceId, c.InvoiceRepId, c.CustomerRepId);

            if (resolvedRepId.HasValue)
            {
                repVoucherCollections.TryGetValue(resolvedRepId.Value, out var existing);
                repVoucherCollections[resolvedRepId.Value] = existing + c.Amount;
            }
            else if (!warehouseId.HasValue || (c.SalesInvoiceId.HasValue && c.InvoiceWarehouseId == warehouseId.Value))
            {
                unassignedVoucherCollections += c.Amount;
            }
        }

        // Outstanding customer receivables attributed uniquely to Customer.SalesRepresentativeId
        var custBalanceRows = await (
            from b in _dbContext.CustomerBalances.AsNoTracking()
            join c in _dbContext.Customers.AsNoTracking() on b.CustomerId equals c.Id
            where b.ReceivableBalance != 0m && c.SalesRepresentativeId.HasValue
            select new { RepId = c.SalesRepresentativeId!.Value, b.ReceivableBalance }
        ).ToListAsync(ct);

        var repReceivables = new Dictionary<int, decimal>();
        foreach (var bal in custBalanceRows)
        {
            repReceivables.TryGetValue(bal.RepId, out var existing);
            repReceivables[bal.RepId] = existing + bal.ReceivableBalance;
        }

        var list = new List<TopRepresentativeDto>();
        decimal assignedCollectionsTotal = 0m;
        foreach (var rep in reps)
        {
            repSales.TryGetValue(rep.Id, out var s);
            repReturns.TryGetValue(rep.Id, out var r);
            repInvoiceCollections.TryGetValue(rep.Id, out var invColl);
            repVoucherCollections.TryGetValue(rep.Id, out var vchColl);
            repReceivables.TryGetValue(rep.Id, out var custReceivables);

            decimal collAmount = invColl + vchColl;
            assignedCollectionsTotal += collAmount;

            var netRepSales = RoundMoney(s.Sales - r);
            if (netRepSales > 0 || s.Count > 0 || collAmount > 0 || custReceivables > 0)
            {
                var contrib = totalNetSales > 0 ? RoundMoney((netRepSales / totalNetSales) * 100m) : 0m;
                list.Add(new TopRepresentativeDto(
                    RepresentativeId: rep.Id,
                    RepresentativeCode: rep.Code,
                    RepresentativeNameAr: rep.NameAr,
                    RepresentativeNameEn: rep.NameEn,
                    SalesAmount: netRepSales,
                    CollectionsAmount: RoundMoney(collAmount),
                    ReturnsAmount: RoundMoney(r),
                    CustomerReceivables: RoundMoney(custReceivables),
                    InvoicesCount: s.Count,
                    ContributionPercentage: contrib));
            }
        }

        repInvoiceCollections.TryGetValue(unassignedId, out var unassignedInvColl);
        var totalAssigned = RoundMoney(assignedCollectionsTotal);
        var totalUnassigned = RoundMoney(unassignedInvColl + unassignedVoucherCollections);

        return (list.OrderByDescending(x => x.SalesAmount).Take(10).ToList(), totalAssigned, totalUnassigned);
    }

    private async Task<(IReadOnlyList<TopCustomerDto> TopCustomers, CustomerCreditRiskDto CreditRisk)> BuildTopCustomersAndCreditRiskAsync(
        decimal totalNetSales,
        dynamic approvedInvoices,
        CancellationToken ct)
    {
        var customers = await _dbContext.Customers.AsNoTracking().ToListAsync(ct);
        var custDict = customers.ToDictionary(c => c.Id);

        var balances = await _dbContext.CustomerBalances.AsNoTracking().ToListAsync(ct);
        var balDict = balances.ToDictionary(b => b.CustomerId);

        // Group invoices by customer
        var custSales = new Dictionary<int, (decimal Total, int Count)>();
        foreach (var inv in approvedInvoices)
        {
            int custId = inv.CustomerId;
            custSales.TryGetValue(custId, out var existing);
            custSales[custId] = (existing.Total + inv.GrandTotal, existing.Count + 1);
        }

        var list = new List<TopCustomerDto>();
        decimal runningTotal = 0m;
        var orderedCusts = custSales.OrderByDescending(x => x.Value.Total).ToList();

        foreach (var pair in orderedCusts)
        {
            if (!custDict.TryGetValue(pair.Key, out var cust)) continue;
            balDict.TryGetValue(pair.Key, out var bal);

            var sales = RoundMoney(pair.Value.Total);
            var count = pair.Value.Count;
            var avgOrder = count > 0 ? RoundMoney(sales / count) : 0m;
            var curRec = bal?.ReceivableBalance ?? 0m;
            var limit = cust.CreditLimit;
            var utilPct = limit > 0 ? RoundMoney((curRec / limit) * 100m) : 0m;
            var contrib = totalNetSales > 0 ? RoundMoney((sales / totalNetSales) * 100m) : 0m;

            var prevCumPct = totalNetSales > 0 ? (runningTotal / totalNetSales) * 100m : 0m;
            runningTotal += sales;
            var abc = prevCumPct < 80m ? "A" : prevCumPct < 95m ? "B" : "C";

            list.Add(new TopCustomerDto(
                CustomerId: cust.Id,
                CustomerCode: cust.Code,
                CustomerNameAr: cust.NameAr,
                CustomerNameEn: cust.NameEn,
                SalesAmount: sales,
                InvoicesCount: count,
                AverageInvoiceValue: avgOrder,
                CurrentReceivable: curRec,
                CreditLimit: limit,
                CreditUtilizationPercentage: utilPct,
                ContributionPercentage: contrib,
                AbcClassification: abc));
        }

        // Credit Risk calculations
        decimal totalGrantedLimit = 0m;
        decimal totalUtilizedReceivables = 0m;
        int overLimitCount = 0;
        int nearLimitCount = 0;
        var highRisk = new List<TopCustomerDto>();

        foreach (var cust in customers)
        {
            balDict.TryGetValue(cust.Id, out var bal);
            var rec = bal?.ReceivableBalance ?? 0m;
            var limit = cust.CreditLimit;

            if (limit > 0)
            {
                totalGrantedLimit += limit;
                totalUtilizedReceivables += rec;

                var util = (rec / limit) * 100m;
                if (rec > limit)
                {
                    overLimitCount++;
                    highRisk.Add(new TopCustomerDto(
                        cust.Id, cust.Code, cust.NameAr, cust.NameEn,
                        0m, 0, 0m, rec, limit, RoundMoney(util), 0m, "HighRisk"));
                }
                else if (util >= 80m)
                {
                    nearLimitCount++;
                }
            }
        }

        var overallUtil = totalGrantedLimit > 0 ? RoundMoney((totalUtilizedReceivables / totalGrantedLimit) * 100m) : 0m;
        var availableCredit = RoundMoney(Math.Max(0m, totalGrantedLimit - totalUtilizedReceivables));

        var creditRisk = new CustomerCreditRiskDto(
            TotalCreditLimitGranted: RoundMoney(totalGrantedLimit),
            TotalReceivablesUtilized: RoundMoney(totalUtilizedReceivables),
            TotalAvailableCredit: availableCredit,
            OverallCreditUtilizationPercentage: overallUtil,
            CustomersOverCreditLimitCount: overLimitCount,
            CustomersNearCreditLimitCount: nearLimitCount,
            HighRiskCustomers: highRisk.OrderByDescending(x => x.CurrentReceivable).Take(10).ToList());

        return (list.Take(10).ToList(), creditRisk);
    }

    private async Task<(IReadOnlyList<TopProductDto> TopProducts, IReadOnlyList<TopProductDto> LowPerforming)> BuildProductRankingsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        int? warehouseId,
        CancellationToken ct)
    {
        var lineQuery = _dbContext.SalesInvoiceLines.AsNoTracking()
            .Include(l => l.Product).ThenInclude(p => p.Category)
            .Include(l => l.SalesInvoice)
            .Where(l => l.SalesInvoice.Status == DocumentStatus.Approved && l.SalesInvoice.InvoiceDate >= fromDate && l.SalesInvoice.InvoiceDate <= toDate);

        if (warehouseId.HasValue)
            lineQuery = lineQuery.Where(l => l.SalesInvoice.WarehouseId == warehouseId.Value);

        var salesStats = await lineQuery
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Product = g.First().Product,
                QuantitySold = g.Sum(x => x.BaseQuantity),
                SalesValue = g.Sum(x => x.EffectiveNetAmount),
                Cost = g.Sum(x => x.TotalCostAtSale)
            })
            .ToListAsync(ct);

        var returnQuery = _dbContext.SalesReturnLines.AsNoTracking()
            .Include(r => r.SalesReturn)
            .Where(r => r.SalesReturn.Status == DocumentStatus.Approved && r.SalesReturn.ReturnDate >= fromDate && r.SalesReturn.ReturnDate <= toDate);

        if (warehouseId.HasValue)
            returnQuery = returnQuery.Where(r => r.SalesReturn.WarehouseId == warehouseId.Value);

        var returnStats = await returnQuery
            .GroupBy(r => r.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                QuantityReturned = g.Sum(x => x.BaseQuantity),
                ReturnsValue = g.Sum(x => x.LineTotal),
                ReturnedCost = g.Sum(x => x.LineReturnedCost)
            })
            .ToDictionaryAsync(x => x.ProductId, ct);

        var productPerformance = new List<TopProductDto>();

        foreach (var s in salesStats)
        {
            returnStats.TryGetValue(s.ProductId, out var r);
            var netQty = RoundMoney(s.QuantitySold - (r?.QuantityReturned ?? 0m));
            var netVal = RoundMoney(s.SalesValue - (r?.ReturnsValue ?? 0m));
            var netCost = RoundMoney(s.Cost - (r?.ReturnedCost ?? 0m));
            var grossProfit = RoundMoney(netVal - netCost);
            var margin = netVal > 0 ? RoundMoney((grossProfit / netVal) * 100m) : 0m;

            productPerformance.Add(new TopProductDto(
                ProductId: s.ProductId,
                ProductCode: s.Product.Code,
                ProductNameAr: s.Product.NameAr,
                ProductNameEn: s.Product.NameEn,
                CategoryNameAr: s.Product.Category?.NameAr ?? "-",
                CategoryNameEn: s.Product.Category?.NameEn ?? "-",
                QuantitySold: netQty,
                SalesValue: netVal,
                CostOfGoodsSold: netCost,
                GrossProfit: grossProfit,
                ProfitMarginPercentage: margin,
                Ranking: 0));
        }

        var ranked = productPerformance
            .OrderByDescending(p => p.GrossProfit)
            .ThenByDescending(p => p.SalesValue)
            .Select((p, idx) => p with { Ranking = idx + 1 })
            .ToList();

        var top10 = ranked.Take(10).ToList();
        var low10 = ranked.OrderBy(p => p.GrossProfit).ThenBy(p => p.SalesValue).Take(10).ToList();

        return (top10, low10);
    }

    private async Task<IReadOnlyList<CategorySalesBreakdownDto>> BuildCategorySalesBreakdownAsync(
        DateOnly fromDate,
        DateOnly toDate,
        int? warehouseId,
        decimal totalNetSales,
        CancellationToken ct)
    {
        var lineQuery = _dbContext.SalesInvoiceLines.AsNoTracking()
            .Include(l => l.Product).ThenInclude(p => p.Category)
            .Include(l => l.SalesInvoice)
            .Where(l => l.SalesInvoice.Status == DocumentStatus.Approved && l.SalesInvoice.InvoiceDate >= fromDate && l.SalesInvoice.InvoiceDate <= toDate);

        if (warehouseId.HasValue)
            lineQuery = lineQuery.Where(l => l.SalesInvoice.WarehouseId == warehouseId.Value);

        var grouped = await lineQuery
            .GroupBy(l => l.Product.CategoryId)
            .Select(g => new
            {
                CategoryId = g.Key,
                Category = g.First().Product.Category,
                SalesValue = g.Sum(x => x.EffectiveNetAmount),
                Cost = g.Sum(x => x.TotalCostAtSale)
            })
            .ToListAsync(ct);

        var list = new List<CategorySalesBreakdownDto>();
        foreach (var g in grouped)
        {
            var sales = RoundMoney(g.SalesValue);
            var cost = RoundMoney(g.Cost);
            var profit = RoundMoney(sales - cost);
            var margin = sales > 0 ? RoundMoney((profit / sales) * 100m) : 0m;
            var share = totalNetSales > 0 ? RoundMoney((sales / totalNetSales) * 100m) : 0m;

            list.Add(new CategorySalesBreakdownDto(
                CategoryId: g.CategoryId,
                CategoryNameAr: g.Category?.NameAr ?? "-",
                CategoryNameEn: g.Category?.NameEn ?? "-",
                SalesValue: sales,
                CostOfGoodsSold: cost,
                GrossProfit: profit,
                ProfitMarginPercentage: margin,
                ContributionPercentage: share));
        }

        return list.OrderByDescending(x => x.SalesValue).ToList();
    }

    private static Task<IReadOnlyList<WarehouseSalesBreakdownDto>> BuildWarehouseSalesBreakdownAsync(
        dynamic approvedInvoices,
        IReadOnlyList<StockBalance> stockBalances,
        IReadOnlyDictionary<int, decimal> costsDict,
        decimal totalNetSales,
        CancellationToken ct)
    {
        var whSales = new Dictionary<int, (decimal Total, int Count)>();
        foreach (var inv in approvedInvoices)
        {
            int wid = inv.WarehouseId;
            whSales.TryGetValue(wid, out var existing);
            whSales[wid] = (existing.Total + inv.GrandTotal, existing.Count + 1);
        }

        // Warehouse inventory valuation
        var whInv = new Dictionary<int, (decimal Value, string NameAr, string NameEn)>();
        foreach (var b in stockBalances)
        {
            if (b.StockStatus == StockStatus.Available)
            {
                costsDict.TryGetValue(b.ProductId, out var cost);
                whInv.TryGetValue(b.WarehouseId, out var existing);
                whInv[b.WarehouseId] = (existing.Value + RoundMoney(b.QuantityOnHand * cost), b.Warehouse?.NameAr ?? "-", b.Warehouse?.NameEn ?? "-");
            }
        }

        var allWhIds = whSales.Keys.Union(whInv.Keys).Distinct();
        var list = new List<WarehouseSalesBreakdownDto>();

        foreach (var wid in allWhIds)
        {
            whSales.TryGetValue(wid, out var s);
            whInv.TryGetValue(wid, out var inv);

            var sales = RoundMoney(s.Total);
            var share = totalNetSales > 0 ? RoundMoney((sales / totalNetSales) * 100m) : 0m;

            list.Add(new WarehouseSalesBreakdownDto(
                WarehouseId: wid,
                WarehouseNameAr: !string.IsNullOrWhiteSpace(inv.NameAr) ? inv.NameAr : $"مستودع #{wid}",
                WarehouseNameEn: !string.IsNullOrWhiteSpace(inv.NameEn) ? inv.NameEn : $"Warehouse #{wid}",
                SalesValue: sales,
                InvoicesCount: s.Count,
                InventoryValue: RoundMoney(inv.Value),
                ContributionPercentage: share));
        }

        return Task.FromResult<IReadOnlyList<WarehouseSalesBreakdownDto>>(list.OrderByDescending(x => x.SalesValue).ToList());
    }

    private static IReadOnlyList<ExpenseCategoryBreakdownDto> BuildExpenseCategoryBreakdown(
        IReadOnlyList<CanonicalOperatingExpenseItem> approvedExpenses,
        decimal totalExpenses)
    {
        var grouped = new Dictionary<(OperatingExpenseSourceType SourceType, int CategoryId), (decimal Amount, int Count, string NameAr, string NameEn)>();

        foreach (var exp in approvedExpenses)
        {
            var key = (exp.SourceType, exp.CategoryId);
            grouped.TryGetValue(key, out var existing);
            grouped[key] = (existing.Amount + exp.Amount, existing.Count + 1, exp.CategoryNameAr, exp.CategoryNameEn);
        }

        var list = new List<ExpenseCategoryBreakdownDto>();
        foreach (var pair in grouped)
        {
            var amt = RoundMoney(pair.Value.Amount);
            var share = totalExpenses > 0 ? RoundMoney((amt / totalExpenses) * 100m) : 0m;

            list.Add(new ExpenseCategoryBreakdownDto(
                CategoryId: pair.Key.CategoryId,
                CategoryNameAr: pair.Value.NameAr,
                CategoryNameEn: pair.Value.NameEn,
                TotalAmount: amt,
                ExpensesCount: pair.Value.Count,
                ContributionPercentage: share,
                SourceType: pair.Key.SourceType));
        }

        return list.OrderByDescending(x => x.TotalAmount).ToList();
    }

    private static InventoryAnalysisDto BuildInventoryAnalysis(
        IReadOnlyList<StockBalance> stockBalances,
        IReadOnlyDictionary<int, decimal> costsDict,
        int totalItemsCount,
        decimal totalValuation,
        decimal availableQty,
        decimal damagedQty,
        decimal damagedValue,
        decimal expiredQty,
        decimal expiredValue,
        decimal netCOGS,
        DateOnly today)
    {
        var nearExpiryThreshold = today.AddDays(30);

        // Near Expiry batches
        var nearExpiryBatches = new List<NearExpiryBatchDto>();
        decimal nearExpiryQty = 0m;
        decimal nearExpiryValue = 0m;

        foreach (var b in stockBalances)
        {
            if (b.StockStatus == StockStatus.Available && b.ProductBatch != null && b.ProductBatch.ExpirationDate.HasValue)
            {
                var exp = b.ProductBatch.ExpirationDate.Value;
                if (exp >= today && exp <= nearExpiryThreshold)
                {
                    costsDict.TryGetValue(b.ProductId, out var cost);
                    var val = RoundMoney(b.QuantityOnHand * cost);

                    nearExpiryQty += b.QuantityOnHand;
                    nearExpiryValue += val;

                    var days = exp.DayNumber - today.DayNumber;
                    nearExpiryBatches.Add(new NearExpiryBatchDto(
                        ProductId: b.ProductId,
                        ProductCode: b.Product?.Code ?? "-",
                        ProductNameAr: b.Product?.NameAr ?? "-",
                        ProductNameEn: b.Product?.NameEn ?? "-",
                        BatchNumber: b.ProductBatch.BatchNumber,
                        ExpirationDate: exp,
                        DaysUntilExpiry: days,
                        QuantityOnHand: b.QuantityOnHand,
                        StockValue: val,
                        WarehouseNameAr: b.Warehouse?.NameAr ?? "-",
                        WarehouseNameEn: b.Warehouse?.NameEn ?? "-"));
                }
            }
        }

        // Slow moving products (available quantity > 0)
        var turnoverRatio = totalValuation > 0 ? RoundMoney(netCOGS / totalValuation) : 0m;
        var dsi = turnoverRatio > 0 ? RoundMoney(365m / turnoverRatio) : 0m;

        // Group available balances by product
        var productStock = stockBalances
            .Where(b => b.StockStatus == StockStatus.Available && b.QuantityOnHand > 0)
            .GroupBy(b => b.ProductId)
            .Select(g =>
            {
                var first = g.First();
                costsDict.TryGetValue(first.ProductId, out var cost);
                var totalQty = g.Sum(x => x.QuantityOnHand);
                return new
                {
                    first.ProductId,
                    Code = first.Product?.Code ?? "-",
                    NameAr = first.Product?.NameAr ?? "-",
                    NameEn = first.Product?.NameEn ?? "-",
                    CategoryNameAr = first.Product?.Category?.NameAr ?? "-",
                    CategoryNameEn = first.Product?.Category?.NameEn ?? "-",
                    QuantityOnHand = totalQty,
                    AverageCost = cost,
                    StockValue = RoundMoney(totalQty * cost)
                };
            })
            .ToList();

        var slowMovingProducts = new List<SlowMovingProductDto>();
        decimal slowMovingValuation = 0m;

        foreach (var p in productStock)
        {
            slowMovingValuation += p.StockValue;
            slowMovingProducts.Add(new SlowMovingProductDto(
                ProductId: p.ProductId,
                ProductCode: p.Code,
                ProductNameAr: p.NameAr,
                ProductNameEn: p.NameEn,
                CategoryNameAr: p.CategoryNameAr,
                CategoryNameEn: p.CategoryNameEn,
                QuantityOnHand: p.QuantityOnHand,
                AverageCost: p.AverageCost,
                StockValue: p.StockValue,
                QuantitySoldInPeriod: 0m,
                DaysWithoutSale: 60));
        }

        return new InventoryAnalysisDto(
            TotalInventoryValue: totalValuation,
            TotalItemsCount: totalItemsCount,
            AvailableQuantity: availableQty,
            DamagedQuantity: damagedQty,
            DamagedValue: damagedValue,
            ExpiredQuantity: expiredQty,
            ExpiredValue: expiredValue,
            NearExpiryQuantity: nearExpiryQty,
            NearExpiryValue: RoundMoney(nearExpiryValue),
            SlowMovingItemsCount: slowMovingProducts.Count,
            SlowMovingStockValue: RoundMoney(slowMovingValuation),
            StockTurnoverRatio: turnoverRatio,
            DaysSalesOfInventory: dsi,
            SlowMovingProducts: slowMovingProducts.OrderByDescending(x => x.StockValue).Take(10).ToList(),
            NearExpiryBatches: nearExpiryBatches.OrderBy(x => x.DaysUntilExpiry).Take(10).ToList());
    }

    private async Task<ReportExportHeader> BuildExportHeaderAsync(
        string titleAr,
        string titleEn,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct)
    {
        var compNameAr = "الشركة التجارية";
        var compNameEn = "Commercial Trading Co.";
        byte[]? logoBytes = null;

        try
        {
            var settings = await _settingsAccessor.GetRuntimeSettingsAsync(ct);
            if (!string.IsNullOrWhiteSpace(settings.CompanyNameAr)) compNameAr = settings.CompanyNameAr;
            if (!string.IsNullOrWhiteSpace(settings.CompanyNameEn)) compNameEn = settings.CompanyNameEn;
            if (!string.IsNullOrWhiteSpace(settings.LogoBase64))
            {
                try { logoBytes = Convert.FromBase64String(settings.LogoBase64); } catch { }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Using default settings for analytics export header.");
        }

        var dateRangeText = (fromDate.HasValue || toDate.HasValue)
            ? $"Period: {(fromDate.HasValue ? fromDate.Value.ToString("yyyy-MM-dd") : "Start")} → {(toDate.HasValue ? toDate.Value.ToString("yyyy-MM-dd") : "Present")}"
            : "All Recorded Transactions";

        return new ReportExportHeader(
            Title: $"{titleAr} | {titleEn}",
            Subtitle: dateRangeText,
            CompanyName: $"{compNameAr} - {compNameEn}",
            CompanyLogo: logoBytes);
    }

    private static decimal RoundMoney(decimal val) =>
        decimal.Round(val, 2, MidpointRounding.AwayFromZero);

    private static string GetArabicMonthYear(DateOnly date)
    {
        var arabicMonths = new[]
        {
            "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو",
            "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"
        };
        var monthIndex = Math.Clamp(date.Month - 1, 0, 11);
        return $"{arabicMonths[monthIndex]} {date.Year}";
    }

    #endregion
}
