using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Expenses;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Reports;

namespace SalesSystem.Application.Modules.Reports;

public sealed class ReportService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    ISystemSettingsAccessor settingsAccessor,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    ILogger<ReportService> logger) : IReportService
{
    private static readonly RepresentativePerformanceFilterValidator RepValidator = new();
    private static readonly CustomerPerformanceFilterValidator CustValidator = new();
    private static readonly ProductPerformanceFilterValidator ProdValidator = new();
    private static readonly SalesReportFilterValidator SalesValidator = new();
    private static readonly PurchasesReportFilterValidator PurchasesValidator = new();
    private static readonly InventoryReportFilterValidator InvValidator = new();
    private static readonly PartyBalancesReportFilterValidator PartyValidator = new();
    private static readonly CashAndBankReportFilterValidator CashValidator = new();
    private static readonly ExpensesReportFilterValidator ExpValidator = new();
    private static readonly MasterDataSummaryFilterValidator MasterValidator = new();
    private static readonly NonSellingProductsFilterValidator NonSellingValidator = new();
    private static readonly VehiclePerformanceFilterValidator VehicleValidator = new();
    private static readonly CustomersWithoutCollectionsFilterValidator CustNoCollectionValidator = new();
    private static readonly InactiveCustomersFilterValidator InactiveCustValidator = new();
    private static readonly NewCustomersByRepresentativeFilterValidator NewCustomersByRepValidator = new();

    private static Result<T>? Validate<TRequest, T>(FluentValidation.IValidator<TRequest> validator, TRequest request)
    {
        var val = validator.Validate(request);
        if (!val.IsValid)
        {
            var errors = val.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

            return Result<T>.Failure(
                "Validation.Failed",
                "One or more validation errors occurred.",
                ErrorType.Validation,
                errors);
        }
        return null;
    }

    private static decimal RoundMoney(decimal val) =>
        decimal.Round(val, 4, MidpointRounding.AwayFromZero);

    private static decimal RoundPercentage(decimal val) =>
        decimal.Round(val, 2, MidpointRounding.AwayFromZero);

    #region Helper: Export Header Builder

    private async Task<ReportExportHeader> BuildExportHeaderAsync(
        string titleAr,
        string titleEn,
        DateOnly? fromDate,
        DateOnly? toDate,
        IReadOnlyList<ReportSummaryCard>? summaryCards = null,
        CancellationToken ct = default)
    {
        string compNameAr = "نظام الإدارة التجارية";
        string compNameEn = "Sales Management System";
        byte[]? logoBytes = null;

        try
        {
            var settings = await settingsAccessor.GetRuntimeSettingsAsync(ct);
            if (!string.IsNullOrWhiteSpace(settings.CompanyNameAr)) compNameAr = settings.CompanyNameAr;
            if (!string.IsNullOrWhiteSpace(settings.CompanyNameEn)) compNameEn = settings.CompanyNameEn;
            if (!string.IsNullOrWhiteSpace(settings.LogoBase64))
            {
                try { logoBytes = Convert.FromBase64String(settings.LogoBase64); } catch { }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Using default settings for report export header.");
        }

        var dateRangeText = (fromDate.HasValue || toDate.HasValue)
            ? $"Period: {(fromDate.HasValue ? fromDate.Value.ToString("yyyy-MM-dd") : "Start")} → {(toDate.HasValue ? toDate.Value.ToString("yyyy-MM-dd") : "Present")}"
            : "All Recorded Transactions";

        return new ReportExportHeader(
            Title: $"{titleAr} | {titleEn}",
            Subtitle: dateRangeText,
            CompanyName: $"{compNameAr} - {compNameEn}",
            CompanyLogo: logoBytes,
            SummaryCards: summaryCards);
    }

    #endregion

    #region 1. Representative Performance Report

    public async Task<Result<RepresentativePerformanceReportDto>> GetRepresentativePerformanceAsync(
        RepresentativePerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<RepresentativePerformanceReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetRepresentativePerformanceCoreAsync(request, ct);
    }

    private async Task<Result<RepresentativePerformanceReportDto>> GetRepresentativePerformanceCoreAsync(
        RepresentativePerformanceFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<RepresentativePerformanceFilterRequest, RepresentativePerformanceReportDto>(RepValidator, request);
        if (valErr is not null) return valErr;

        var repsQuery = dbContext.SalesRepresentatives.AsNoTracking();
        if (request.RepresentativeId.HasValue)
            repsQuery = repsQuery.Where(r => r.Id == request.RepresentativeId.Value);
        if (request.WarehouseId.HasValue)
            repsQuery = repsQuery.Where(r => r.DedicatedWarehouse != null && r.DedicatedWarehouse.Id == request.WarehouseId.Value);

        var reps = await repsQuery
            .Include(r => r.DedicatedWarehouse)
            .OrderBy(r => r.Code)
            .ToListAsync(ct);

        var repIds = reps.Select(r => r.Id).ToList();
        var includeUnassigned = !request.RepresentativeId.HasValue;
        const int unassignedId = RepresentativeAttributionHelper.UnassignedRepresentativeId;

        var activeFy = await settingsAccessor.GetActiveFinancialYearPeriodAsync(ct);
        var periodStartDate = request.FromDate
            ?? (request.ToDate.HasValue && request.ToDate.Value < activeFy.StartDate
                ? new DateOnly(request.ToDate.Value.Year, 1, 1)
                : activeFy.StartDate);
        var periodEndDate = request.ToDate
            ?? (request.FromDate.HasValue && request.FromDate.Value > activeFy.EndDate
                ? new DateOnly(request.FromDate.Value.Year, 12, 31)
                : activeFy.EndDate);

        // 1. Sales Invoices (assigned reps + unassigned historical NULL-rep invoices when viewing All)
        var invoiceQuery = dbContext.SalesInvoices.AsNoTracking()
            .Where(i => i.Status == DocumentStatus.Approved &&
                        i.InvoiceDate >= periodStartDate &&
                        i.InvoiceDate <= periodEndDate &&
                        (i.SalesRepresentativeId.HasValue
                            ? repIds.Contains(i.SalesRepresentativeId.Value)
                            : includeUnassigned && (!request.WarehouseId.HasValue || i.WarehouseId == request.WarehouseId.Value)));

        var invoiceStats = await invoiceQuery
            .GroupBy(i => i.SalesRepresentativeId ?? unassignedId)
            .Select(g => new
            {
                RepId = g.Key,
                Count = g.Count(),
                Gross = g.Sum(x => x.GoodsSubtotal),
                Discounts = g.Sum(x => x.HeaderDiscountAmount),
                NetGoods = g.Sum(x => x.NetGoodsTotal)
            })
            .ToDictionaryAsync(x => x.RepId, ct);

        // 2. Sales Returns (tax-exclusive Subtotal for revenue reporting consistency)
        var returnQuery = dbContext.SalesReturns.AsNoTracking()
            .Where(r => r.Status == DocumentStatus.Approved &&
                        r.ReturnDate >= periodStartDate &&
                        r.ReturnDate <= periodEndDate &&
                        (r.SalesInvoice.SalesRepresentativeId.HasValue
                            ? repIds.Contains(r.SalesInvoice.SalesRepresentativeId.Value)
                            : includeUnassigned && (!request.WarehouseId.HasValue || r.SalesInvoice.WarehouseId == request.WarehouseId.Value)));

        var returnStats = await returnQuery
            .GroupBy(r => r.SalesInvoice.SalesRepresentativeId ?? unassignedId)
            .Select(g => new
            {
                RepId = g.Key,
                Returns = g.Sum(x => x.Subtotal)
            })
            .ToDictionaryAsync(x => x.RepId, ct);

        // 3. Collections & Customer Balances (Source A: SalesReceipt + Source B: CustomerCollection vouchers, zero double counting)
        // Source A: Invoice-time cash & partial down-payments attributed directly to the invoice's SalesRepresentativeId (or Unassigned if NULL).
        var invoiceReceiptQuery =
            from ft in dbContext.FinancialTransactions.AsNoTracking()
            join i in dbContext.SalesInvoices.AsNoTracking() on ft.ReferenceId equals i.Id
            where ft.ReferenceType == "SalesInvoice" &&
                  ft.TransactionType == FinancialTransactionType.SalesReceipt &&
                  !ft.IsReversal &&
                  ft.TransactionDate >= periodStartDate &&
                  ft.TransactionDate <= periodEndDate &&
                  i.Status == DocumentStatus.Approved &&
                  (i.SalesRepresentativeId.HasValue
                      ? repIds.Contains(i.SalesRepresentativeId.Value)
                      : includeUnassigned && (!request.WarehouseId.HasValue || i.WarehouseId == request.WarehouseId.Value))
            select new { RepId = i.SalesRepresentativeId ?? unassignedId, ft.TransactionDate, ft.Amount };

        var invoiceReceiptByRep = await invoiceReceiptQuery
            .GroupBy(x => x.RepId)
            .Select(g => new { RepId = g.Key, Collected = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.RepId, x => x.Collected, ct);

        // Source B: Approved CustomerCollection FinancialVouchers
        // Linked vouchers follow original invoice's rep strictly (never falling back to customer rep);
        // Unlinked vouchers follow customer's current assigned rep (or Unassigned if none).
        var voucherQuery = dbContext.FinancialVouchers.AsNoTracking()
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.CustomerCollection &&
                        v.CustomerId.HasValue &&
                        v.VoucherDate >= periodStartDate &&
                        v.VoucherDate <= periodEndDate);

        var voucherRows = await voucherQuery
            .Select(v => new
            {
                v.SalesInvoiceId,
                InvoiceRepId = v.SalesInvoice != null ? v.SalesInvoice.SalesRepresentativeId : null,
                InvoiceWarehouseId = v.SalesInvoice != null ? (int?)v.SalesInvoice.WarehouseId : null,
                CustomerRepId = v.Customer != null ? v.Customer.SalesRepresentativeId : null,
                v.Amount
            })
            .ToListAsync(ct);

        var repIdSet = repIds.ToHashSet();
        var voucherCollectedByRep = new Dictionary<int, decimal>();
        decimal unassignedVoucherCollected = 0m;
        foreach (var v in voucherRows)
        {
            var resolvedRepId = RepresentativeAttributionHelper.ResolveVoucherRepresentativeId(
                v.SalesInvoiceId, v.InvoiceRepId, v.CustomerRepId);

            if (resolvedRepId.HasValue)
            {
                if (repIdSet.Contains(resolvedRepId.Value) &&
                    (!request.WarehouseId.HasValue || !v.InvoiceWarehouseId.HasValue || v.InvoiceWarehouseId.Value == request.WarehouseId.Value))
                {
                    voucherCollectedByRep.TryGetValue(resolvedRepId.Value, out var existing);
                    voucherCollectedByRep[resolvedRepId.Value] = existing + v.Amount;
                }
            }
            else if (includeUnassigned &&
                     (!request.WarehouseId.HasValue || (v.SalesInvoiceId.HasValue && v.InvoiceWarehouseId == request.WarehouseId.Value)))
            {
                unassignedVoucherCollected += v.Amount;
            }
        }
        if (unassignedVoucherCollected != 0m)
        {
            voucherCollectedByRep[unassignedId] = unassignedVoucherCollected;
        }

        // Outstanding Customer Balances: attributed uniquely to Customer.SalesRepresentativeId (or Unassigned if null)
        var customerBalanceRows = await (
            from b in dbContext.CustomerBalances.AsNoTracking()
            join c in dbContext.Customers.AsNoTracking() on b.CustomerId equals c.Id
            where b.ReceivableBalance != 0m
            select new { b.CustomerId, c.SalesRepresentativeId, b.ReceivableBalance }
        ).ToListAsync(ct);

        var outstandingByRep = new Dictionary<int, decimal>();
        decimal unassignedOutstanding = 0m;
        foreach (var bal in customerBalanceRows)
        {
            if (bal.SalesRepresentativeId.HasValue)
            {
                if (repIdSet.Contains(bal.SalesRepresentativeId.Value))
                {
                    outstandingByRep.TryGetValue(bal.SalesRepresentativeId.Value, out var existing);
                    outstandingByRep[bal.SalesRepresentativeId.Value] = existing + bal.ReceivableBalance;
                }
            }
            else if (includeUnassigned && !request.WarehouseId.HasValue)
            {
                unassignedOutstanding += bal.ReceivableBalance;
            }
        }
        if (unassignedOutstanding != 0m)
        {
            outstandingByRep[unassignedId] = unassignedOutstanding;
        }

        // 4. Assigned Customers & 3-Month (90-Day) Activity Rule
        var repRuntimeSettings = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var today = BusinessTimeZoneResolver.ToBusinessDate(DateTimeOffset.UtcNow, repRuntimeSettings.BusinessTimeZoneId);
        var threeMonthsAgo = today.AddDays(-90);
        var graceCutoffUtcStart = new DateTimeOffset(threeMonthsAgo.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var assignedCustomers = await dbContext.Customers.AsNoTracking()
            .Where(c => c.SalesRepresentativeId.HasValue
                ? repIds.Contains(c.SalesRepresentativeId.Value)
                : includeUnassigned && !request.WarehouseId.HasValue)
            .Select(c => new { c.Id, RepId = c.SalesRepresentativeId ?? unassignedId, c.CreatedAtUtc, c.IsActive })
            .ToListAsync(ct);

        var repToAssignedCustMap = assignedCustomers
            .GroupBy(c => c.RepId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var assignedCustomerIds = assignedCustomers.Select(c => c.Id).Distinct().ToList();
        var (activeTransactionCustomerIds, everTransactedCustomerIds) =
            await GetCustomerActivitySetsAsync(assignedCustomerIds, threeMonthsAgo, ct);

        var activeCustomerIds = assignedCustomers
            .Where(c => c.IsActive &&
                        (activeTransactionCustomerIds.Contains(c.Id) ||
                        (!everTransactedCustomerIds.Contains(c.Id) && c.CreatedAtUtc >= graceCutoffUtcStart)))
            .Select(c => c.Id)
            .ToHashSet();

        // 5. Sales Targets (filtered to reporting years and deterministically ordered by Version DESC)
        var minTargetYear = Math.Min(periodStartDate.Year, periodEndDate.Year);
        var maxTargetYear = Math.Max(periodStartDate.Year, periodEndDate.Year);
        var targets = await dbContext.SalesRepresentativeTargets.AsNoTracking()
            .Where(t => repIds.Contains(t.SalesRepresentativeId)
                     && t.IsCurrent
                     && t.FinancialYear >= minTargetYear
                     && t.FinancialYear <= maxTargetYear)
            .OrderByDescending(t => t.Version)
            .ToListAsync(ct);

        // 6. Vehicle Expenses (Approved only, attributable to rep at recording time)
        var vehExpenseQuery = dbContext.VehicleExpenses.AsNoTracking()
            .Where(ve => ve.Status == DocumentStatus.Approved &&
                         ve.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative &&
                         ve.ExpenseDate >= periodStartDate &&
                         ve.ExpenseDate <= periodEndDate &&
                         repIds.Contains(ve.ResponsiblePersonId));

        var vehExpensesByRep = await vehExpenseQuery
            .GroupBy(ve => ve.ResponsiblePersonId)
            .Select(g => new { RepId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.RepId, x => RoundMoney(x.Total), ct);

        // 7. Products and COGS per rep (for Gross Profit and Top/Least Selling Products)
        var invLineQuery = dbContext.SalesInvoiceLines.AsNoTracking()
            .Include(l => l.Product)
            .Where(l => l.SalesInvoice.Status == DocumentStatus.Approved &&
                        l.SalesInvoice.InvoiceDate >= periodStartDate &&
                        l.SalesInvoice.InvoiceDate <= periodEndDate &&
                        (l.SalesInvoice.SalesRepresentativeId.HasValue
                            ? repIds.Contains(l.SalesInvoice.SalesRepresentativeId.Value)
                            : includeUnassigned && (!request.WarehouseId.HasValue || l.SalesInvoice.WarehouseId == request.WarehouseId.Value)));

        var invLinesByRep = await invLineQuery
            .GroupBy(l => new { RepId = l.SalesInvoice.SalesRepresentativeId ?? unassignedId, l.ProductId, l.Product.Code, l.Product.NameAr, l.Product.NameEn })
            .Select(g => new
            {
                g.Key.RepId,
                g.Key.ProductId,
                g.Key.Code,
                g.Key.NameAr,
                g.Key.NameEn,
                SoldQty = g.Sum(x => x.BaseQuantity),
                SalesVal = g.Sum(x => x.EffectiveNetAmount),
                Cogs = g.Sum(x => x.TotalCostAtSale)
            })
            .ToListAsync(ct);

        var retLineQuery = dbContext.SalesReturnLines.AsNoTracking()
            .Where(rl => rl.SalesReturn.Status == DocumentStatus.Approved &&
                         rl.SalesReturn.ReturnDate >= periodStartDate &&
                         rl.SalesReturn.ReturnDate <= periodEndDate &&
                         (rl.SalesReturn.SalesInvoice.SalesRepresentativeId.HasValue
                             ? repIds.Contains(rl.SalesReturn.SalesInvoice.SalesRepresentativeId.Value)
                             : includeUnassigned && (!request.WarehouseId.HasValue || rl.SalesReturn.SalesInvoice.WarehouseId == request.WarehouseId.Value)));

        var retLinesByRep = await retLineQuery
            .GroupBy(rl => new { RepId = rl.SalesReturn.SalesInvoice.SalesRepresentativeId ?? unassignedId, rl.ProductId })
            .Select(g => new
            {
                g.Key.RepId,
                g.Key.ProductId,
                ReturnedQty = g.Sum(x => x.BaseQuantity),
                ReturnedVal = g.Sum(x => x.LineSubtotal),
                ReturnedCogs = g.Sum(x => x.LineReturnedCost)
            })
            .ToListAsync(ct);

        // 8. Salaries & Incentives (Tables + Approved Treasury/Bank Vouchers)
        var repSalaries = await dbContext.SalesRepresentativeSalaries.AsNoTracking()
            .Where(s => repIds.Contains(s.SalesRepresentativeId))
            .ToListAsync(ct);

        var salaryVoucherBaseQuery = dbContext.FinancialVouchers.AsNoTracking()
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.ExpensePayment &&
                        v.ExpenseCategory == FinancialExpenseCategory.Salaries &&
                        v.SalesRepresentativeId.HasValue &&
                        repIds.Contains(v.SalesRepresentativeId.Value));

        var repsWithAnySalaryVoucher = (await salaryVoucherBaseQuery
            .Select(v => v.SalesRepresentativeId!.Value)
            .Distinct()
            .ToListAsync(ct))
            .ToHashSet();

        var salaryVoucherPeriodQuery = salaryVoucherBaseQuery
            .Where(v => v.VoucherDate >= periodStartDate && v.VoucherDate <= periodEndDate);

        var salaryVoucherAmountsByRep = await salaryVoucherPeriodQuery
            .GroupBy(v => v.SalesRepresentativeId!.Value)
            .Select(g => new { RepId = g.Key, Total = g.Sum(v => v.Amount) })
            .ToDictionaryAsync(x => x.RepId, x => x.Total, ct);

        var incentiveQuery = dbContext.SalesRepresentativeIncentives.AsNoTracking()
            .Where(i => repIds.Contains(i.SalesRepresentativeId) &&
                        i.TransactionDate >= periodStartDate &&
                        i.TransactionDate <= periodEndDate);

        var repIncentives = await incentiveQuery.ToListAsync(ct);
        var totalSystemIncentiveRecords = await dbContext.SalesRepresentativeIncentives.CountAsync(ct);

        var incentiveVoucherBaseQuery = dbContext.FinancialVouchers.AsNoTracking()
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.ExpensePayment &&
                        v.ExpenseCategory == FinancialExpenseCategory.Incentives &&
                        v.SalesRepresentativeId.HasValue);

        var totalSystemIncentiveVouchers = await incentiveVoucherBaseQuery.CountAsync(ct);

        var incentiveVoucherPeriodQuery = incentiveVoucherBaseQuery
            .Where(v => repIds.Contains(v.SalesRepresentativeId!.Value) &&
                        v.VoucherDate >= periodStartDate &&
                        v.VoucherDate <= periodEndDate);

        var incentiveVoucherAmountsByRep = await incentiveVoucherPeriodQuery
            .GroupBy(v => v.SalesRepresentativeId!.Value)
            .Select(g => new { RepId = g.Key, Total = g.Sum(v => v.Amount) })
            .ToDictionaryAsync(x => x.RepId, x => x.Total, ct);

        // Build Rows
        var allRows = new List<RepresentativePerformanceRowDto>();
        foreach (var rep in reps)
        {
            invoiceStats.TryGetValue(rep.Id, out var inv);
            returnStats.TryGetValue(rep.Id, out var ret);

            var count = inv?.Count ?? 0;
            var gross = inv?.Gross ?? 0m;
            var discounts = inv?.Discounts ?? 0m;
            var returns = ret?.Returns ?? 0m;
            var netSales = RoundMoney((inv?.NetGoods ?? 0m) - returns);

            invoiceReceiptByRep.TryGetValue(rep.Id, out var invCollected);
            voucherCollectedByRep.TryGetValue(rep.Id, out var voucherCollected);
            decimal collections = RoundMoney(invCollected + voucherCollected);

            outstandingByRep.TryGetValue(rep.Id, out decimal outstanding);
            outstanding = RoundMoney(outstanding);

            // Customer counts (Active in last 3 months vs Inactive)
            repToAssignedCustMap.TryGetValue(rep.Id, out var assignedList);
            var assignedCount = assignedList?.Count ?? 0;
            var activeCount = assignedList?.Count(c => activeCustomerIds.Contains(c.Id)) ?? 0;
            var inactiveCount = assignedCount - activeCount;

            // Target calculation
            decimal? targetAmount = null;
            decimal? achievementPercentage = null;
            decimal? remainingTargetAmount = null;
            bool isTargetDefined = false;

            var repTargets = targets.Where(t => t.SalesRepresentativeId == rep.Id).ToList();
            if (repTargets.Count > 0)
            {
                var startDate = periodStartDate;
                var endDate = periodEndDate;

                decimal calculatedTarget = 0m;
                bool foundAnyTargetForPeriod = false;

                for (var cur = new DateOnly(startDate.Year, startDate.Month, 1); cur <= endDate; cur = cur.AddMonths(1))
                {
                    var y = cur.Year;
                    var m = cur.Month;
                    var tForYear = repTargets.FirstOrDefault(t => t.FinancialYear == y);
                    if (tForYear is not null)
                    {
                        foundAnyTargetForPeriod = true;
                        var daysInMonth = DateTime.DaysInMonth(y, m);
                        var periodStartInMonth = cur < startDate ? startDate : cur;
                        var periodEndInMonth = cur.AddMonths(1).AddDays(-1) > endDate ? endDate : cur.AddMonths(1).AddDays(-1);
                        var daysCovered = Math.Max(0, (periodEndInMonth.Day - periodStartInMonth.Day + 1));
                        var fraction = daysInMonth > 0 ? (decimal)daysCovered / daysInMonth : 1m;
                        calculatedTarget += tForYear.GetMonthAmount(m) * fraction;
                    }
                }

                if (foundAnyTargetForPeriod)
                {
                    isTargetDefined = true;
                    targetAmount = RoundMoney(calculatedTarget);
                    achievementPercentage = targetAmount.Value > 0m ? RoundPercentage((netSales / targetAmount.Value) * 100m) : 0m;
                    remainingTargetAmount = RoundMoney(targetAmount.Value - netSales);
                }
            }

            // Vehicle expenses
            vehExpensesByRep.TryGetValue(rep.Id, out var vehicleExpenses);

            // Gross profit and product performance
            var (repGrossProfit, topProdCode, topProdNameAr, topProdNameEn, topProdQty,
                leastProdCode, leastProdNameAr, leastProdNameEn, leastProdQty) = ComputeProductBreakdown(rep.Id);

            // Salaries
            var repSalaryRecords = repSalaries.Where(s => s.SalesRepresentativeId == rep.Id).ToList();
            bool hasVoucherSalaryHistory = repsWithAnySalaryVoucher.Contains(rep.Id);
            bool isSalaryAvailable = repSalaryRecords.Count > 0 || hasVoucherSalaryHistory;
            decimal? salaryCost = null;

            if (isSalaryAvailable)
            {
                decimal totalSal = 0m;
                if (repSalaryRecords.Count > 0)
                {
                    var sDate = periodStartDate;
                    var eDate = periodEndDate;

                    for (var cur = new DateOnly(sDate.Year, sDate.Month, 1); cur <= eDate; cur = cur.AddMonths(1))
                    {
                        var daysInMonth = DateTime.DaysInMonth(cur.Year, cur.Month);
                        var periodStartInMonth = cur < sDate ? sDate : cur;
                        var periodEndInMonth = cur.AddMonths(1).AddDays(-1) > eDate ? eDate : cur.AddMonths(1).AddDays(-1);
                        var daysCovered = Math.Max(0, (periodEndInMonth.Day - periodStartInMonth.Day + 1));
                        var fraction = daysInMonth > 0 ? (decimal)daysCovered / daysInMonth : 1m;

                        var activeSal = repSalaryRecords.FirstOrDefault(s =>
                            s.EffectiveFromDate <= periodEndInMonth && (!s.EffectiveToDate.HasValue || s.EffectiveToDate.Value >= periodStartInMonth));

                        if (activeSal is not null)
                        {
                            totalSal += activeSal.MonthlyBaseSalary * fraction;
                        }
                    }
                }

                if (salaryVoucherAmountsByRep.TryGetValue(rep.Id, out var voucherSal))
                {
                    totalSal += voucherSal;
                }

                salaryCost = RoundMoney(totalSal);
            }

            // Incentives (treat missing incentives as 0 when salary data is available)
            var repIncentiveRecords = repIncentives.Where(i => i.SalesRepresentativeId == rep.Id).ToList();
            incentiveVoucherAmountsByRep.TryGetValue(rep.Id, out var voucherIncentives);
            bool isIncentiveAvailable = isSalaryAvailable ||
                                        totalSystemIncentiveRecords > 0 ||
                                        totalSystemIncentiveVouchers > 0 ||
                                        repIncentiveRecords.Count > 0 ||
                                        voucherIncentives > 0m;
            decimal? incentivesAmount = null;

            if (isIncentiveAvailable)
            {
                incentivesAmount = RoundMoney(repIncentiveRecords.Sum(i => i.Amount) + voucherIncentives);
            }

            // Net Representative Contribution
            decimal? netContribution = null;
            if (isSalaryAvailable && isIncentiveAvailable)
            {
                netContribution = RoundMoney(repGrossProfit - (salaryCost ?? 0m) - (incentivesAmount ?? 0m) - vehicleExpenses);
            }

            allRows.Add(new RepresentativePerformanceRowDto(
                rep.Id,
                rep.Code,
                rep.NameAr,
                rep.NameEn,
                rep.Phone,
                rep.DedicatedWarehouse?.Id,
                rep.DedicatedWarehouse?.NameAr,
                rep.DedicatedWarehouse?.NameEn,
                count,
                RoundMoney(gross),
                RoundMoney(returns),
                RoundMoney(netSales),
                RoundMoney(collections),
                RoundMoney(outstanding),
                // Customers breakdown
                TotalCustomersCount: assignedCount,
                ActiveCustomersCount: activeCount,
                InactiveCustomersCount: inactiveCount,
                // Targets
                TargetAmount: targetAmount,
                AchievementPercentage: achievementPercentage,
                RemainingTargetAmount: remainingTargetAmount,
                IsTargetDefined: isTargetDefined,
                // Financial & Net Contribution
                SalaryCost: salaryCost,
                IsSalaryDataAvailable: isSalaryAvailable,
                IncentivesAmount: incentivesAmount,
                IsIncentiveDataAvailable: isIncentiveAvailable,
                ApprovedVehicleExpenses: vehicleExpenses,
                GrossProfit: repGrossProfit,
                NetContribution: netContribution,
                // Products
                TopSellingProductCode: topProdCode,
                TopSellingProductNameAr: topProdNameAr,
                TopSellingProductNameEn: topProdNameEn,
                TopSellingProductNetQuantity: topProdQty,
                LeastSellingProductCode: leastProdCode,
                LeastSellingProductNameAr: leastProdNameAr,
                LeastSellingProductNameEn: leastProdNameEn,
                LeastSellingProductNetQuantity: leastProdQty,
                DiscountsAmount: RoundMoney(discounts)));
        }

        // Helper to compute product extremes & gross profit uniformly for both assigned reps and Unassigned
        (decimal GrossProfit, string? TopCode, string? TopAr, string? TopEn, decimal TopQty, string? LeastCode, string? LeastAr, string? LeastEn, decimal LeastQty)
            ComputeProductBreakdown(int bucketRepId)
        {
            var repProdSales = invLinesByRep.Where(x => x.RepId == bucketRepId).ToList();
            var repProdReturns = retLinesByRep.Where(x => x.RepId == bucketRepId).ToDictionary(x => x.ProductId);

            decimal gp = 0m;
            var netProdStats = new List<(string Code, string NameAr, string NameEn, decimal NetQty, int ProductId)>();

            foreach (var ps in repProdSales)
            {
                repProdReturns.TryGetValue(ps.ProductId, out var pr);
                var returnedQty = pr?.ReturnedQty ?? 0m;
                var returnedVal = pr?.ReturnedVal ?? 0m;
                var returnedCogs = pr?.ReturnedCogs ?? 0m;

                gp += (ps.SalesVal - returnedVal) - (ps.Cogs - returnedCogs);

                var netQty = ps.SoldQty - returnedQty;
                if (netQty > 0m)
                    netProdStats.Add((ps.Code, ps.NameAr, ps.NameEn, netQty, ps.ProductId));
            }

            foreach (var pr in repProdReturns.Values)
            {
                if (!repProdSales.Any(ps => ps.ProductId == pr.ProductId))
                    gp -= (pr.ReturnedVal - pr.ReturnedCogs);
            }

            gp = RoundMoney(gp);
            if (netProdStats.Count == 0)
                return (gp, null, null, null, 0m, null, null, null, 0m);

            var top = netProdStats.OrderByDescending(x => x.NetQty).ThenBy(x => x.ProductId).First();
            var least = netProdStats.OrderBy(x => x.NetQty).ThenBy(x => x.ProductId).First();
            return (gp, top.Code, top.NameAr, top.NameEn, RoundMoney(top.NetQty), least.Code, least.NameAr, least.NameEn, RoundMoney(least.NetQty));
        }

        // Append Unassigned Representative reconciliation row when viewing All and unassigned activity exists
        if (includeUnassigned)
        {
            invoiceStats.TryGetValue(unassignedId, out var uInv);
            returnStats.TryGetValue(unassignedId, out var uRet);
            invoiceReceiptByRep.TryGetValue(unassignedId, out var uInvColl);
            voucherCollectedByRep.TryGetValue(unassignedId, out var uVchColl);
            outstandingByRep.TryGetValue(unassignedId, out var uOutstanding);
            repToAssignedCustMap.TryGetValue(unassignedId, out var uCustList);

            var uCount = uInv?.Count ?? 0;
            var uGross = RoundMoney(uInv?.Gross ?? 0m);
            var uDiscounts = RoundMoney(uInv?.Discounts ?? 0m);
            var uReturns = RoundMoney(uRet?.Returns ?? 0m);
            var uNetSales = RoundMoney((uInv?.NetGoods ?? 0m) - uReturns);
            var uCollections = RoundMoney(uInvColl + uVchColl);
            var uBal = RoundMoney(uOutstanding);
            var uCustCount = uCustList?.Count ?? 0;
            var uActiveCount = uCustList?.Count(c => activeCustomerIds.Contains(c.Id)) ?? 0;
            var uInactiveCount = uCustCount - uActiveCount;

            if (uCount > 0 || uGross != 0m || uDiscounts != 0m || uReturns != 0m || uCollections != 0m || uBal != 0m || uCustCount > 0)
            {
                var uProd = ComputeProductBreakdown(unassignedId);
                allRows.Add(new RepresentativePerformanceRowDto(
                    RepresentativeId: unassignedId,
                    RepresentativeCode: RepresentativeAttributionHelper.UnassignedRepresentativeCode,
                    RepresentativeNameAr: RepresentativeAttributionHelper.UnassignedRepresentativeNameAr,
                    RepresentativeNameEn: RepresentativeAttributionHelper.UnassignedRepresentativeNameEn,
                    PhoneNumber: null,
                    AssignedWarehouseId: null,
                    AssignedWarehouseNameAr: null,
                    AssignedWarehouseNameEn: null,
                    InvoicesCount: uCount,
                    GrossSales: uGross,
                    ReturnsAmount: uReturns,
                    NetSales: uNetSales,
                    CollectionsAmount: uCollections,
                    OutstandingCustomerBalance: uBal,
                    TotalCustomersCount: uCustCount,
                    ActiveCustomersCount: uActiveCount,
                    InactiveCustomersCount: uInactiveCount,
                    TargetAmount: null,
                    AchievementPercentage: null,
                    RemainingTargetAmount: null,
                    IsTargetDefined: false,
                    SalaryCost: null,
                    IsSalaryDataAvailable: false,
                    IncentivesAmount: null,
                    IsIncentiveDataAvailable: false,
                    ApprovedVehicleExpenses: 0m,
                    GrossProfit: uProd.GrossProfit,
                    NetContribution: null,
                    TopSellingProductCode: uProd.TopCode,
                    TopSellingProductNameAr: uProd.TopAr,
                    TopSellingProductNameEn: uProd.TopEn,
                    TopSellingProductNetQuantity: uProd.TopQty,
                    LeastSellingProductCode: uProd.LeastCode,
                    LeastSellingProductNameAr: uProd.LeastAr,
                    LeastSellingProductNameEn: uProd.LeastEn,
                    LeastSellingProductNetQuantity: uProd.LeastQty,
                    DiscountsAmount: uDiscounts));
            }
        }

        // Summary totals across assigned + unassigned rows (TotalRepresentatives excludes the synthetic Unassigned category)
        var assignedRows = allRows.Where(r => r.RepresentativeId > 0).ToList();
        var totalNet = RoundMoney(allRows.Sum(r => r.NetSales));
        var totalTgt = assignedRows.Any(r => r.IsTargetDefined) ? (decimal?)RoundMoney(assignedRows.Where(r => r.IsTargetDefined).Sum(r => r.TargetAmount ?? 0m)) : null;
        var assignedNet = RoundMoney(assignedRows.Sum(r => r.NetSales));
        var overallAch = totalTgt.HasValue && totalTgt.Value > 0m ? RoundPercentage((assignedNet / totalTgt.Value) * 100m) : (decimal?)null;
        var totalRemTgt = totalTgt.HasValue ? (decimal?)RoundMoney(totalTgt.Value - assignedNet) : null;

        var allHaveSalary = assignedRows.Count > 0 && assignedRows.All(r => r.IsSalaryDataAvailable);
        var totalSalCost = allHaveSalary ? (decimal?)RoundMoney(assignedRows.Sum(r => r.SalaryCost ?? 0m)) : null;

        var allHaveIncentive = assignedRows.Count > 0 && assignedRows.All(r => r.IsIncentiveDataAvailable);
        var totalIncCost = allHaveIncentive ? (decimal?)RoundMoney(assignedRows.Sum(r => r.IncentivesAmount ?? 0m)) : null;

        var totalVehCost = RoundMoney(assignedRows.Sum(r => r.ApprovedVehicleExpenses));
        var totalGrossProf = RoundMoney(allRows.Sum(r => r.GrossProfit));

        decimal? totalNetContrib = null;
        if (allHaveSalary && allHaveIncentive)
        {
            var assignedGrossProf = RoundMoney(assignedRows.Sum(r => r.GrossProfit));
            totalNetContrib = RoundMoney(assignedGrossProf - (totalSalCost ?? 0m) - (totalIncCost ?? 0m) - totalVehCost);
        }

        var assignedCollections = RoundMoney(assignedRows.Sum(r => r.CollectionsAmount));
        var unassignedCollections = RoundMoney(allRows.Where(r => r.RepresentativeId == unassignedId).Sum(r => r.CollectionsAmount));

        var summary = new RepresentativePerformanceSummaryDto(
            TotalRepresentatives: assignedRows.Count,
            TotalInvoicesCount: allRows.Sum(r => r.InvoicesCount),
            TotalGrossSales: RoundMoney(allRows.Sum(r => r.GrossSales)),
            TotalReturnsAmount: RoundMoney(allRows.Sum(r => r.ReturnsAmount)),
            TotalNetSales: totalNet,
            TotalCollectionsAmount: RoundMoney(assignedCollections + unassignedCollections),
            TotalOutstandingCustomerBalances: RoundMoney(allRows.Sum(r => r.OutstandingCustomerBalance)),
            // Extended Metrics
            TotalCustomersCount: allRows.Sum(r => r.TotalCustomersCount),
            TotalActiveCustomersCount: allRows.Sum(r => r.ActiveCustomersCount),
            TotalInactiveCustomersCount: allRows.Sum(r => r.InactiveCustomersCount),
            TotalTargetAmount: totalTgt,
            OverallAchievementPercentage: overallAch,
            TotalRemainingTargetAmount: totalRemTgt,
            IsTargetDefined: totalTgt.HasValue,
            TotalSalaryCost: totalSalCost,
            IsSalaryDataAvailable: allHaveSalary,
            TotalIncentivesAmount: totalIncCost,
            IsIncentiveDataAvailable: allHaveIncentive,
            TotalApprovedVehicleExpenses: totalVehCost,
            TotalGrossProfit: totalGrossProf,
            TotalNetRepresentativeContribution: totalNetContrib,
            AssignedCollectionsAmount: assignedCollections,
            UnassignedCollectionsAmount: unassignedCollections,
            TotalDiscountsAmount: RoundMoney(allRows.Sum(r => r.DiscountsAmount)));

        // Sorting & Pagination (keep actual reps ordered first, Unassigned reconciliation row at bottom)
        var sorted = allRows
            .OrderBy(r => r.RepresentativeId == unassignedId ? 1 : 0)
            .ThenByDescending(r => r.NetSales)
            .ThenBy(r => r.RepresentativeCode)
            .ToList();
        var pagedRows = sorted.Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize).ToList();

        var pagedResult = new PagedResult<RepresentativePerformanceRowDto>(
            pagedRows,
            allRows.Count,
            request.PageNumber,
            request.PageSize);

        return Result<RepresentativePerformanceReportDto>.Success(new RepresentativePerformanceReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportRepresentativePerformanceExcelAsync(
        RepresentativePerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var reportRes = await GetRepresentativePerformanceCoreAsync(new RepresentativePerformanceFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            RepresentativeId = request.RepresentativeId,
            WarehouseId = request.WarehouseId,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (reportRes.IsFailure)
            return Result<ExportFileResponse>.Failure(reportRes.Error!);

        var report = reportRes.Value!;
        var summaryCards = BuildRepresentativePerformanceSummaryCards(report.Summary, isRtl: false);
        var baseHeader = await BuildExportHeaderAsync("تقرير أداء المندوبين", "Representative Performance Report", request.FromDate, request.ToDate, summaryCards, ct);
        var filterMeta = await BuildRepresentativePerformanceFilterSubtitleAsync(request, isRtl: false, bilingual: true, ct);
        const string balanceNoteEn = "Current balance as of today; not limited to the selected date range.";
        const string balanceNoteAr = "الرصيد الحالي حتى اليوم، ولا يقتصر على الفترة المحددة.";
        var header = baseHeader with { Subtitle = $"{baseHeader.Subtitle} | {filterMeta} | Current Outstanding Balance: {balanceNoteEn} / المديونية الحالية: {balanceNoteAr}" };

        var columns = new List<ExportColumn<RepresentativePerformanceRowDto>>
        {
            new("Code", r => r.RepresentativeCode),
            new("Representative Name (Ar)", r => r.RepresentativeNameAr),
            new("Representative Name (En)", r => r.RepresentativeNameEn),
            new("Phone", r => r.PhoneNumber ?? "-"),
            new("Warehouse (Ar)", r => r.AssignedWarehouseNameAr ?? "-"),
            new("Warehouse (En)", r => r.AssignedWarehouseNameEn ?? "-"),
            new("Invoices Count", r => r.InvoicesCount),
            new("Gross Sales", r => r.GrossSales),
            new("Discounts", r => r.DiscountsAmount),
            new("Returns", r => r.ReturnsAmount),
            new("Net Sales", r => r.NetSales),
            new("Collections", r => r.CollectionsAmount),
            new("Current Outstanding Balance", r => r.OutstandingCustomerBalance),
            new("Total Customers", r => r.TotalCustomersCount),
            new("Active Customers", r => r.ActiveCustomersCount),
            new("Inactive Customers", r => r.InactiveCustomersCount),
            new("Target", r => r.IsTargetDefined && r.TargetAmount.HasValue ? r.TargetAmount.Value : "No Target Defined"),
            new("Achievement %", r => r.IsTargetDefined && r.AchievementPercentage.HasValue ? $"{r.AchievementPercentage.Value:N2}%" : "-"),
            new("Remaining Target", r => r.IsTargetDefined && r.RemainingTargetAmount.HasValue ? r.RemainingTargetAmount.Value : "No Target Defined"),
            new("Gross Profit", r => r.GrossProfit),
            new("Vehicle Expenses", r => r.ApprovedVehicleExpenses),
            new("Salary Cost", r => r.IsSalaryDataAvailable && r.SalaryCost.HasValue ? r.SalaryCost.Value : "Data Unavailable"),
            new("Incentives", r => r.IsIncentiveDataAvailable && r.IncentivesAmount.HasValue ? r.IncentivesAmount.Value : "Data Unavailable"),
            new("Net Contribution", r => r.NetContribution.HasValue ? r.NetContribution.Value : "Data Unavailable"),
            new("Top Selling Product", r => !string.IsNullOrEmpty(r.TopSellingProductCode)
                ? $"{r.TopSellingProductCode} - {r.TopSellingProductNameAr} / {r.TopSellingProductNameEn} ({QuantityFormatting.Format(r.TopSellingProductNetQuantity)})"
                : "-"),
            new("Least Selling Product", r => !string.IsNullOrEmpty(r.LeastSellingProductCode)
                ? $"{r.LeastSellingProductCode} - {r.LeastSellingProductNameAr} / {r.LeastSellingProductNameEn} ({QuantityFormatting.Format(r.LeastSellingProductNetQuantity)})"
                : "-")
        };

        var file = excelExport.ExportReport(header, "Rep_Performance", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportRepresentativePerformancePdfAsync(
        RepresentativePerformanceFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var reportRes = await GetRepresentativePerformanceCoreAsync(new RepresentativePerformanceFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            RepresentativeId = request.RepresentativeId,
            WarehouseId = request.WarehouseId,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (reportRes.IsFailure)
            return Result<ExportFileResponse>.Failure(reportRes.Error!);

        var report = reportRes.Value!;
        var summaryCards = BuildRepresentativePerformanceSummaryCards(report.Summary, isRtl);
        var baseHeader = await BuildExportHeaderAsync("تقرير أداء المندوبين", "Representative Performance Report", request.FromDate, request.ToDate, summaryCards, ct);
        var filterMeta = await BuildRepresentativePerformanceFilterSubtitleAsync(request, isRtl, bilingual: false, ct);
        var balanceNote = isRtl
            ? "المديونية الحالية: الرصيد الحالي حتى اليوم، ولا يقتصر على الفترة المحددة."
            : "Current Outstanding Balance: Current balance as of today; not limited to the selected date range.";
        var header = baseHeader with { Subtitle = $"{baseHeader.Subtitle} | {filterMeta} | {balanceNote}" };

        var noTargetLabel = isRtl ? "لم يُحدد تارجت" : "No Target Defined";
        var unavailableLabel = isRtl ? "البيانات غير متاحة" : "Data Unavailable";

        var columns = new List<ExportColumn<RepresentativePerformanceRowDto>>
        {
            new(isRtl ? "الكود" : "Code", r => r.RepresentativeCode),
            new(isRtl ? "المندوب" : "Representative", r => isRtl ? r.RepresentativeNameAr : r.RepresentativeNameEn),
            new(isRtl ? "الهاتف" : "Phone", r => r.PhoneNumber ?? "-"),
            new(isRtl ? "المستودع" : "Warehouse", r => isRtl ? (r.AssignedWarehouseNameAr ?? "-") : (r.AssignedWarehouseNameEn ?? "-")),
            new(isRtl ? "الفواتير" : "Invoices", r => r.InvoicesCount),
            new(isRtl ? "إجمالي البيع" : "Gross Sales", r => r.GrossSales.ToString("N2")),
            new(isRtl ? "الخصومات" : "Discounts", r => r.DiscountsAmount.ToString("N2")),
            new(isRtl ? "المرتجعات" : "Returns", r => r.ReturnsAmount.ToString("N2")),
            new(isRtl ? "صافي البيع" : "Net Sales", r => r.NetSales.ToString("N2")),
            new(isRtl ? "التحصيلات" : "Collections", r => r.CollectionsAmount.ToString("N2")),
            new(isRtl ? "المديونية الحالية" : "Current Outstanding Balance", r => r.OutstandingCustomerBalance.ToString("N2")),
            new(isRtl ? "العملاء (ك/ن/خ)" : "Customers (T/A/I)", r => $"{r.TotalCustomersCount} ({r.ActiveCustomersCount}/{r.InactiveCustomersCount})"),
            new(isRtl ? "التارجت" : "Target", r => r.IsTargetDefined && r.TargetAmount.HasValue ? r.TargetAmount.Value.ToString("N2") : noTargetLabel),
            new(isRtl ? "الإنجاز %" : "Ach. %", r => r.IsTargetDefined && r.AchievementPercentage.HasValue ? $"{r.AchievementPercentage.Value:N2}%" : "-"),
            new(isRtl ? "متبقي التارجت" : "Rem. Target", r => r.IsTargetDefined && r.RemainingTargetAmount.HasValue ? r.RemainingTargetAmount.Value.ToString("N2") : noTargetLabel),
            new(isRtl ? "مجمل الربح" : "Gross Profit", r => r.GrossProfit.ToString("N2")),
            new(isRtl ? "م. السيارات" : "Veh. Exp.", r => r.ApprovedVehicleExpenses.ToString("N2")),
            new(isRtl ? "الراتب" : "Salary", r => r.IsSalaryDataAvailable && r.SalaryCost.HasValue ? r.SalaryCost.Value.ToString("N2") : unavailableLabel),
            new(isRtl ? "الحوافز" : "Incentives", r => r.IsIncentiveDataAvailable && r.IncentivesAmount.HasValue ? r.IncentivesAmount.Value.ToString("N2") : unavailableLabel),
            new(isRtl ? "صافي المساهمة" : "Net Contrib.", r => r.NetContribution.HasValue ? r.NetContribution.Value.ToString("N2") : unavailableLabel),
            new(isRtl ? "الأكثر مبيعاً" : "Top Product", r => !string.IsNullOrEmpty(r.TopSellingProductCode)
                ? $"{r.TopSellingProductCode} - {(isRtl ? r.TopSellingProductNameAr : r.TopSellingProductNameEn)} ({QuantityFormatting.Format(r.TopSellingProductNetQuantity)})"
                : "-"),
            new(isRtl ? "الأقل مبيعاً" : "Least Product", r => !string.IsNullOrEmpty(r.LeastSellingProductCode)
                ? $"{r.LeastSellingProductCode} - {(isRtl ? r.LeastSellingProductNameAr : r.LeastSellingProductNameEn)} ({QuantityFormatting.Format(r.LeastSellingProductNetQuantity)})"
                : "-")
        };

        var file = pdfExport.ExportReport(header, "Rep_Performance", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    private async Task<string> BuildRepresentativePerformanceFilterSubtitleAsync(
        RepresentativePerformanceFilterRequest request,
        bool isRtl,
        bool bilingual,
        CancellationToken ct)
    {
        string repText;
        if (request.RepresentativeId.HasValue)
        {
            var rep = await dbContext.SalesRepresentatives
                .AsNoTracking()
                .Where(r => r.Id == request.RepresentativeId.Value)
                .Select(r => new { r.Code, r.NameAr, r.NameEn })
                .FirstOrDefaultAsync(ct);

            repText = rep is null
                ? $"#{request.RepresentativeId.Value}"
                : bilingual
                    ? $"{rep.Code} - {rep.NameAr} / {rep.NameEn}"
                    : $"{rep.Code} - {(isRtl ? rep.NameAr : rep.NameEn)}";
        }
        else
        {
            repText = isRtl ? "جميع المناديب" : "All Representatives";
        }

        string whText;
        if (request.WarehouseId.HasValue)
        {
            var wh = await dbContext.Warehouses
                .AsNoTracking()
                .Where(w => w.Id == request.WarehouseId.Value)
                .Select(w => new { w.Code, w.NameAr, w.NameEn })
                .FirstOrDefaultAsync(ct);

            whText = wh is null
                ? $"#{request.WarehouseId.Value}"
                : bilingual
                    ? $"{wh.Code} - {wh.NameAr} / {wh.NameEn}"
                    : $"{wh.Code} - {(isRtl ? wh.NameAr : wh.NameEn)}";
        }
        else
        {
            whText = isRtl ? "جميع المستودعات" : "All Warehouses";
        }

        return isRtl
            ? $"المندوب: {repText} | المستودع: {whText}"
            : $"Representative: {repText} | Warehouse: {whText}";
    }

    private static List<ReportSummaryCard> BuildRepresentativePerformanceSummaryCards(
        RepresentativePerformanceSummaryDto s,
        bool isRtl)
    {
        var noTargetLabel = isRtl ? "لم يُحدد تارجت" : "No Target Defined";
        var unavailableLabel = isRtl ? "البيانات غير متاحة" : "Data Unavailable";

        return
        [
            new(isRtl ? "عدد المناديب" : "Total Representatives", s.TotalRepresentatives.ToString()),
            new(isRtl ? "عدد الفواتير" : "Total Invoices", s.TotalInvoicesCount.ToString()),
            new(isRtl ? "إجمالي المبيعات" : "Gross Sales", s.TotalGrossSales.ToString("N2")),
            new(isRtl ? "الخصومات" : "Discounts", s.TotalDiscountsAmount.ToString("N2")),
            new(isRtl ? "المرتجعات" : "Returns", s.TotalReturnsAmount.ToString("N2")),
            new(isRtl ? "صافي المبيعات" : "Net Sales", s.TotalNetSales.ToString("N2")),
            new(isRtl ? "إجمالي التحصيلات" : "Total Collections", s.TotalCollectionsAmount.ToString("N2")),
            new(isRtl ? "تحصيلات المناديب" : "Assigned Collections", s.AssignedCollectionsAmount.ToString("N2")),
            new(isRtl ? "غير محدد" : "Unassigned Collections", s.UnassignedCollectionsAmount.ToString("N2")),
            new(isRtl ? "المديونية الحالية" : "Current Outstanding Balance", s.TotalOutstandingCustomerBalances.ToString("N2")),
            new(isRtl ? "العملاء (إجمالي/نشط/خامل)" : "Customers (Total/Active/Inactive)", $"{s.TotalCustomersCount} ({s.TotalActiveCustomersCount}/{s.TotalInactiveCustomersCount})"),
            new(isRtl ? "التارجت" : "Target", s.IsTargetDefined && s.TotalTargetAmount.HasValue ? s.TotalTargetAmount.Value.ToString("N2") : noTargetLabel),
            new(isRtl ? "نسبة الإنجاز %" : "Achievement %", s.IsTargetDefined && s.OverallAchievementPercentage.HasValue ? $"{s.OverallAchievementPercentage.Value:N2}%" : "-"),
            new(isRtl ? "المتبقي للتارجت" : "Remaining Target", s.IsTargetDefined && s.TotalRemainingTargetAmount.HasValue ? s.TotalRemainingTargetAmount.Value.ToString("N2") : noTargetLabel),
            new(isRtl ? "مجمل الربح" : "Gross Profit", s.TotalGrossProfit.ToString("N2")),
            new(isRtl ? "مصاريف السيارات" : "Vehicle Expenses", s.TotalApprovedVehicleExpenses.ToString("N2")),
            new(isRtl ? "تكلفة الرواتب" : "Salary Cost", s.IsSalaryDataAvailable && s.TotalSalaryCost.HasValue ? s.TotalSalaryCost.Value.ToString("N2") : unavailableLabel),
            new(isRtl ? "الحوافز" : "Incentives", s.IsIncentiveDataAvailable && s.TotalIncentivesAmount.HasValue ? s.TotalIncentivesAmount.Value.ToString("N2") : unavailableLabel),
            new(isRtl ? "صافي المساهمة" : "Net Contribution", s.TotalNetRepresentativeContribution.HasValue ? s.TotalNetRepresentativeContribution.Value.ToString("N2") : unavailableLabel)
        ];
    }

    private async Task<(HashSet<int> ActiveIds, HashSet<int> EverTransactedIds)> GetCustomerActivitySetsAsync(
        IReadOnlyCollection<int> customerIds,
        DateOnly cutoffDate,
        CancellationToken ct)
    {
        var activeIds = new HashSet<int>();
        var everTransactedIds = new HashSet<int>();
        if (customerIds.Count == 0)
            return (activeIds, everTransactedIds);

        void Collect(IEnumerable<(int CustomerId, DateOnly MaxDate)> rows)
        {
            foreach (var row in rows)
            {
                everTransactedIds.Add(row.CustomerId);
                if (row.MaxDate >= cutoffDate)
                    activeIds.Add(row.CustomerId);
            }
        }

        var invoiceStats = await dbContext.SalesInvoices.AsNoTracking()
            .Where(i => i.Status == DocumentStatus.Approved && customerIds.Contains(i.CustomerId))
            .GroupBy(i => i.CustomerId)
            .Select(g => new { CustomerId = g.Key, MaxDate = g.Max(x => x.InvoiceDate) })
            .ToListAsync(ct);
        Collect(invoiceStats.Select(x => (x.CustomerId, x.MaxDate)));

        var returnStats = await dbContext.SalesReturns.AsNoTracking()
            .Where(r => r.Status == DocumentStatus.Approved && customerIds.Contains(r.CustomerId))
            .GroupBy(r => r.CustomerId)
            .Select(g => new { CustomerId = g.Key, MaxDate = g.Max(x => x.ReturnDate) })
            .ToListAsync(ct);
        Collect(returnStats.Select(x => (x.CustomerId, x.MaxDate)));

        var voucherStats = await dbContext.FinancialVouchers.AsNoTracking()
            .Where(v => v.Status == DocumentStatus.Approved &&
                        (v.VoucherType == FinancialVoucherType.CustomerCollection || v.VoucherType == FinancialVoucherType.CustomerRefund) &&
                        v.CustomerId.HasValue &&
                        customerIds.Contains(v.CustomerId.Value))
            .GroupBy(v => v.CustomerId!.Value)
            .Select(g => new { CustomerId = g.Key, MaxDate = g.Max(x => x.VoucherDate) })
            .ToListAsync(ct);
        Collect(voucherStats.Select(x => (x.CustomerId, x.MaxDate)));

        return (activeIds, everTransactedIds);
    }

    #endregion

    #region 2. Customer Performance Report

    public async Task<Result<CustomerPerformanceReportDto>> GetCustomerPerformanceAsync(
        CustomerPerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<CustomerPerformanceReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetCustomerPerformanceCoreAsync(request, ct);
    }

    private async Task<Result<CustomerPerformanceReportDto>> GetCustomerPerformanceCoreAsync(
        CustomerPerformanceFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<CustomerPerformanceFilterRequest, CustomerPerformanceReportDto>(CustValidator, request);
        if (valErr is not null) return valErr;

        var custQuery = dbContext.Customers.AsNoTracking().Include(c => c.Area).AsQueryable();

        if (request.CustomerId.HasValue)
            custQuery = custQuery.Where(c => c.Id == request.CustomerId.Value);
        if (request.AreaId.HasValue)
            custQuery = custQuery.Where(c => c.AreaId == request.AreaId.Value);
        if (request.CityId.HasValue)
            custQuery = custQuery.Where(c => c.Area.CityId == request.CityId.Value);

        var customers = await custQuery.OrderBy(c => c.Code).ToListAsync(ct);
        var custIds = customers.Select(c => c.Id).ToList();

        // 1. Invoices
        var invoiceQuery = dbContext.SalesInvoices.AsNoTracking()
            .Where(i => i.Status == DocumentStatus.Approved && custIds.Contains(i.CustomerId));

        if (request.RepresentativeId.HasValue)
            invoiceQuery = invoiceQuery.Where(i => i.SalesRepresentativeId == request.RepresentativeId.Value);
        if (request.FromDate.HasValue)
            invoiceQuery = invoiceQuery.Where(i => i.InvoiceDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            invoiceQuery = invoiceQuery.Where(i => i.InvoiceDate <= request.ToDate.Value);

        var invoiceStats = await invoiceQuery
            .GroupBy(i => i.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key,
                Count = g.Count(),
                Total = g.Sum(x => x.GoodsSubtotal),
                Discounts = g.Sum(x => x.HeaderDiscountAmount),
                LastDate = g.Max(x => x.InvoiceDate)
            })
            .ToDictionaryAsync(x => x.CustomerId, ct);

        // 2. Returns (tax-exclusive Subtotal for revenue reporting consistency)
        var returnQuery = dbContext.SalesReturns.AsNoTracking()
            .Where(r => r.Status == DocumentStatus.Approved && custIds.Contains(r.CustomerId));

        if (request.RepresentativeId.HasValue)
            returnQuery = returnQuery.Where(r => r.SalesInvoice.SalesRepresentativeId == request.RepresentativeId.Value);
        if (request.FromDate.HasValue)
            returnQuery = returnQuery.Where(r => r.ReturnDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            returnQuery = returnQuery.Where(r => r.ReturnDate <= request.ToDate.Value);

        var returnStats = await returnQuery
            .GroupBy(r => r.CustomerId)
            .Select(g => new { CustomerId = g.Key, Returns = g.Sum(x => x.Subtotal) })
            .ToDictionaryAsync(x => x.CustomerId, ct);

        // 3. Collections (Source A: Invoice-time SalesReceipt + Source B: Approved CustomerCollection vouchers)
        var invoiceReceiptQuery =
            from ft in dbContext.FinancialTransactions.AsNoTracking()
            join i in dbContext.SalesInvoices.AsNoTracking() on ft.ReferenceId equals i.Id
            where ft.ReferenceType == "SalesInvoice" &&
                  ft.TransactionType == FinancialTransactionType.SalesReceipt &&
                  !ft.IsReversal &&
                  i.Status == DocumentStatus.Approved &&
                  custIds.Contains(i.CustomerId)
            select new { i.CustomerId, i.SalesRepresentativeId, ft.TransactionDate, ft.Amount };

        if (request.RepresentativeId.HasValue)
            invoiceReceiptQuery = invoiceReceiptQuery.Where(x => x.SalesRepresentativeId == request.RepresentativeId.Value);
        if (request.FromDate.HasValue)
            invoiceReceiptQuery = invoiceReceiptQuery.Where(x => x.TransactionDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            invoiceReceiptQuery = invoiceReceiptQuery.Where(x => x.TransactionDate <= request.ToDate.Value);

        var invoiceReceiptStats = await invoiceReceiptQuery
            .GroupBy(x => x.CustomerId)
            .Select(g => new { CustomerId = g.Key, Collected = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.CustomerId, x => x.Collected, ct);

        var receiptQuery = dbContext.FinancialVouchers.AsNoTracking()
            .Where(v => v.Status == DocumentStatus.Approved && v.VoucherType == FinancialVoucherType.CustomerCollection && v.CustomerId.HasValue && custIds.Contains(v.CustomerId.Value));

        if (request.RepresentativeId.HasValue)
        {
            var repIdFilter = request.RepresentativeId.Value;
            receiptQuery = receiptQuery.Where(v =>
                v.SalesInvoiceId.HasValue
                    ? v.SalesInvoice!.SalesRepresentativeId == repIdFilter
                    : v.Customer != null && v.Customer.SalesRepresentativeId == repIdFilter);
        }
        if (request.FromDate.HasValue)
            receiptQuery = receiptQuery.Where(v => v.VoucherDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            receiptQuery = receiptQuery.Where(v => v.VoucherDate <= request.ToDate.Value);

        var receiptStats = await receiptQuery
            .GroupBy(v => v.CustomerId!.Value)
            .Select(g => new { CustomerId = g.Key, Collected = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.CustomerId, x => x.Collected, ct);

        // 4. Balances
        var balances = await dbContext.CustomerBalances.AsNoTracking()
            .Where(b => custIds.Contains(b.CustomerId))
            .ToDictionaryAsync(b => b.CustomerId, b => b.ReceivableBalance, ct);

        var allRows = new List<CustomerPerformanceRowDto>();
        foreach (var c in customers)
        {
            invoiceStats.TryGetValue(c.Id, out var inv);
            returnStats.TryGetValue(c.Id, out var ret);
            invoiceReceiptStats.TryGetValue(c.Id, out var invCollected);
            receiptStats.TryGetValue(c.Id, out var voucherCollected);
            balances.TryGetValue(c.Id, out var bal);

            var count = inv?.Count ?? 0;
            var purchases = inv?.Total ?? 0m;
            var discounts = inv?.Discounts ?? 0m;
            var returns = ret?.Returns ?? 0m;
            var netPurchases = RoundMoney(purchases - discounts - returns);
            var collected = RoundMoney(invCollected + voucherCollected);

            if (request.RepresentativeId.HasValue && count == 0 && collected == 0m && returns == 0m)
                continue;

            allRows.Add(new CustomerPerformanceRowDto(
                c.Id,
                c.Code,
                c.NameAr,
                c.NameEn,
                c.Phone,
                c.Area.NameAr,
                c.Area.NameEn,
                count,
                RoundMoney(purchases),
                RoundMoney(returns),
                RoundMoney(netPurchases),
                RoundMoney(collected),
                RoundMoney(bal),
                inv?.LastDate,
                DiscountsAmount: RoundMoney(discounts)));
        }

        var summary = new CustomerPerformanceSummaryDto(
            TotalCustomers: allRows.Count,
            TotalInvoicesCount: allRows.Sum(r => r.InvoicesCount),
            TotalPurchases: RoundMoney(allRows.Sum(r => r.TotalPurchases)),
            TotalReturnsAmount: RoundMoney(allRows.Sum(r => r.ReturnsAmount)),
            TotalNetPurchases: RoundMoney(allRows.Sum(r => r.NetPurchases)),
            TotalCollectionsAmount: RoundMoney(allRows.Sum(r => r.CollectionsAmount)),
            TotalOutstandingBalance: RoundMoney(allRows.Sum(r => r.OutstandingBalance)),
            TotalDiscountsAmount: RoundMoney(allRows.Sum(r => r.DiscountsAmount)));

        var sorted = allRows.OrderByDescending(r => r.NetPurchases).ThenBy(r => r.CustomerCode).ToList();
        var pagedRows = sorted.Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize).ToList();

        var pagedResult = new PagedResult<CustomerPerformanceRowDto>(
            pagedRows,
            allRows.Count,
            request.PageNumber,
            request.PageSize);

        return Result<CustomerPerformanceReportDto>.Success(new CustomerPerformanceReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportCustomerPerformanceExcelAsync(
        CustomerPerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetCustomerPerformanceCoreAsync(new CustomerPerformanceFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            CustomerId = request.CustomerId,
            RepresentativeId = request.RepresentativeId,
            AreaId = request.AreaId,
            CityId = request.CityId,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Total Purchases", report.Summary.TotalPurchases.ToString("N2")),
            new("Discounts", report.Summary.TotalDiscountsAmount.ToString("N2")),
            new("Returns", report.Summary.TotalReturnsAmount.ToString("N2")),
            new("Net Purchases", report.Summary.TotalNetPurchases.ToString("N2")),
            new("Total Collections", report.Summary.TotalCollectionsAmount.ToString("N2")),
            new("Outstanding Balances", report.Summary.TotalOutstandingBalance.ToString("N2")),
            new("Total Invoices", report.Summary.TotalInvoicesCount.ToString())
        };

        var header = await BuildExportHeaderAsync("تقرير أداء ومبيعات العملاء", "Customer Performance Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<CustomerPerformanceRowDto>>
        {
            new("Code", r => r.CustomerCode),
            new("Customer Name (Ar)", r => r.CustomerNameAr),
            new("Customer Name (En)", r => r.CustomerNameEn),
            new("Phone", r => r.Phone ?? "-"),
            new("Area", r => r.AreaNameEn ?? "-"),
            new("Invoices Count", r => r.InvoicesCount),
            new("Total Purchases", r => r.TotalPurchases),
            new("Discounts", r => r.DiscountsAmount),
            new("Returns", r => r.ReturnsAmount),
            new("Net Purchases", r => r.NetPurchases),
            new("Collections", r => r.CollectionsAmount),
            new("Outstanding Balance", r => r.OutstandingBalance),
            new("Last Purchase Date", r => r.LastPurchaseDate?.ToString("yyyy-MM-dd") ?? "-")
        };

        var file = excelExport.ExportReport(header, "Customer_Performance", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportCustomerPerformancePdfAsync(
        CustomerPerformanceFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetCustomerPerformanceCoreAsync(new CustomerPerformanceFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            CustomerId = request.CustomerId,
            RepresentativeId = request.RepresentativeId,
            AreaId = request.AreaId,
            CityId = request.CityId,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "إجمالي المشتريات" : "Total Purchases", report.Summary.TotalPurchases.ToString("N2")),
            new(isRtl ? "الخصومات" : "Discounts", report.Summary.TotalDiscountsAmount.ToString("N2")),
            new(isRtl ? "المرتجع" : "Returns", report.Summary.TotalReturnsAmount.ToString("N2")),
            new(isRtl ? "صافي المسحوبات" : "Net Purchases", report.Summary.TotalNetPurchases.ToString("N2")),
            new(isRtl ? "التحصيلات" : "Collections", report.Summary.TotalCollectionsAmount.ToString("N2")),
            new(isRtl ? "الرصيد المدين" : "Receivables", report.Summary.TotalOutstandingBalance.ToString("N2")),
            new(isRtl ? "الفواتير" : "Invoices", report.Summary.TotalInvoicesCount.ToString())
        };

        var header = await BuildExportHeaderAsync("تقرير أداء ومبيعات العملاء", "Customer Performance Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<CustomerPerformanceRowDto>>
        {
            new(isRtl ? "الكود" : "Code", r => r.CustomerCode),
            new(isRtl ? "العميل" : "Customer", r => isRtl ? r.CustomerNameAr : r.CustomerNameEn),
            new(isRtl ? "المنطقة" : "Area", r => isRtl ? r.AreaNameAr ?? "-" : r.AreaNameEn ?? "-"),
            new(isRtl ? "الفواتير" : "Invoices", r => r.InvoicesCount),
            new(isRtl ? "المسحوبات" : "Purchases", r => r.TotalPurchases.ToString("N2")),
            new(isRtl ? "الخصومات" : "Discounts", r => r.DiscountsAmount.ToString("N2")),
            new(isRtl ? "المرتجع" : "Returns", r => r.ReturnsAmount.ToString("N2")),
            new(isRtl ? "الصافي" : "Net", r => r.NetPurchases.ToString("N2")),
            new(isRtl ? "التحصيلات" : "Collections", r => r.CollectionsAmount.ToString("N2")),
            new(isRtl ? "الرصيد القائم" : "Balance", r => r.OutstandingBalance.ToString("N2")),
            new(isRtl ? "آخر شراء" : "Last Buy", r => r.LastPurchaseDate?.ToString("yyyy-MM-dd") ?? "-")
        };

        var file = pdfExport.ExportReport(header, "Customer_Performance", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 3. Product Performance Report

    public async Task<Result<ProductPerformanceReportDto>> GetProductPerformanceAsync(
        ProductPerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ProductPerformanceReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetProductPerformanceCoreAsync(request, ct);
    }

    private async Task<Result<ProductPerformanceReportDto>> GetProductPerformanceCoreAsync(
        ProductPerformanceFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<ProductPerformanceFilterRequest, ProductPerformanceReportDto>(ProdValidator, request);
        if (valErr is not null) return valErr;

        var lineQuery = dbContext.SalesInvoiceLines.AsNoTracking()
            .Include(l => l.Product).ThenInclude(p => p.Category)
            .Include(l => l.Product).ThenInclude(p => p.BaseUnit)
            .Include(l => l.SalesInvoice)
            .Where(l => l.SalesInvoice.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            lineQuery = lineQuery.Where(l => l.SalesInvoice.InvoiceDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            lineQuery = lineQuery.Where(l => l.SalesInvoice.InvoiceDate <= request.ToDate.Value);
        if (request.ProductId.HasValue)
            lineQuery = lineQuery.Where(l => l.ProductId == request.ProductId.Value);
        if (request.CategoryId.HasValue)
            lineQuery = lineQuery.Where(l => l.Product.CategoryId == request.CategoryId.Value);
        if (request.WarehouseId.HasValue)
            lineQuery = lineQuery.Where(l => l.SalesInvoice.WarehouseId == request.WarehouseId.Value);

        var salesStats = await lineQuery
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Product = g.First().Product,
                QtySold = g.Sum(x => x.BaseQuantity),
                SalesVal = g.Sum(x => x.EffectiveNetAmount),
                Cogs = g.Sum(x => x.TotalCostAtSale)
            })
            .ToListAsync(ct);

        // Deduct returns on lines
        var returnLineQuery = dbContext.SalesReturnLines.AsNoTracking()
            .Include(rl => rl.SalesReturn).ThenInclude(sr => sr.SalesInvoice)
            .Include(rl => rl.Product)
            .Where(rl => rl.SalesReturn.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            returnLineQuery = returnLineQuery.Where(rl => rl.SalesReturn.ReturnDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            returnLineQuery = returnLineQuery.Where(rl => rl.SalesReturn.ReturnDate <= request.ToDate.Value);
        if (request.ProductId.HasValue)
            returnLineQuery = returnLineQuery.Where(rl => rl.ProductId == request.ProductId.Value);
        if (request.CategoryId.HasValue)
            returnLineQuery = returnLineQuery.Where(rl => rl.Product.CategoryId == request.CategoryId.Value);
        if (request.WarehouseId.HasValue)
            returnLineQuery = returnLineQuery.Where(rl => rl.SalesReturn.WarehouseId == request.WarehouseId.Value);

        var returnStats = await returnLineQuery
            .GroupBy(rl => rl.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                ReturnedQty = g.Sum(x => x.BaseQuantity),
                ReturnedVal = g.Sum(x => x.LineTotal),
                ReturnedCogs = g.Sum(x => x.LineReturnedCost)
            })
            .ToDictionaryAsync(x => x.ProductId, ct);

        // Rep sales per product
        var repSales = await lineQuery
            .Where(l => l.SalesInvoice.SalesRepresentativeId.HasValue)
            .GroupBy(l => new { l.ProductId, RepId = l.SalesInvoice.SalesRepresentativeId!.Value })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.RepId,
                QtySold = g.Sum(x => x.BaseQuantity),
                SalesVal = g.Sum(x => x.EffectiveNetAmount)
            })
            .ToListAsync(ct);

        // Rep returns per product
        var repReturns = await returnLineQuery
            .Where(rl => rl.SalesReturn.SalesInvoice.SalesRepresentativeId.HasValue)
            .GroupBy(rl => new { rl.ProductId, RepId = rl.SalesReturn.SalesInvoice.SalesRepresentativeId!.Value })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.RepId,
                ReturnedQty = g.Sum(x => x.BaseQuantity),
                ReturnedVal = g.Sum(x => x.LineTotal)
            })
            .ToListAsync(ct);

        var allRepIds = repSales.Select(x => x.RepId)
            .Union(repReturns.Select(x => x.RepId))
            .Distinct()
            .ToList();

        var repsDict = await dbContext.SalesRepresentatives.AsNoTracking()
            .Where(r => allRepIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, ct);

        var rawRows = new List<ProductPerformanceRowDto>();
        foreach (var s in salesStats)
        {
            returnStats.TryGetValue(s.ProductId, out var ret);

            var netQty = Math.Max(0m, s.QtySold - (ret?.ReturnedQty ?? 0m));
            var netVal = Math.Max(0m, s.SalesVal - (ret?.ReturnedVal ?? 0m));
            var netCogs = Math.Max(0m, s.Cogs - (ret?.ReturnedCogs ?? 0m));
            var grossProfit = RoundMoney(netVal - netCogs);
            var marginPct = netVal > 0m ? RoundPercentage((grossProfit / netVal) * 100m) : 0m;

            // Find top sales representative for this product
            var prodRepSales = repSales.Where(x => x.ProductId == s.ProductId).ToList();
            var prodRepReturns = repReturns.Where(x => x.ProductId == s.ProductId).ToDictionary(x => x.RepId);

            var candidateReps = prodRepSales.Select(rs =>
            {
                var retQty = prodRepReturns.TryGetValue(rs.RepId, out var rr) ? rr.ReturnedQty : 0m;
                var retVal = rr != null ? rr.ReturnedVal : 0m;
                var netRepQty = rs.QtySold - retQty;
                var netRepVal = rs.SalesVal - retVal;
                return new { rs.RepId, NetQty = netRepQty, NetVal = netRepVal };
            })
            .Where(x => x.NetQty > 0m)
            .OrderByDescending(x => x.NetQty)
            .ThenByDescending(x => x.NetVal)
            .ThenBy(x => x.RepId)
            .FirstOrDefault();

            int? topRepId = candidateReps?.RepId;
            string? topRepCode = null;
            string? topRepNameAr = null;
            string? topRepNameEn = null;
            decimal topRepQty = 0m;

            if (topRepId.HasValue && repsDict.TryGetValue(topRepId.Value, out var topRepEntity))
            {
                topRepCode = topRepEntity.Code;
                topRepNameAr = topRepEntity.NameAr;
                topRepNameEn = topRepEntity.NameEn;
                topRepQty = RoundMoney(candidateReps!.NetQty);
            }

            rawRows.Add(new ProductPerformanceRowDto(
                s.ProductId,
                s.Product.Code,
                s.Product.NameAr,
                s.Product.NameEn,
                s.Product.Category.NameAr,
                s.Product.Category.NameEn,
                s.Product.BaseUnit.NameAr,
                s.Product.BaseUnit.NameEn,
                RoundMoney(netQty),
                RoundMoney(netVal),
                RoundMoney(netCogs),
                RoundMoney(grossProfit),
                marginPct,
                0,
                topRepId,
                topRepCode,
                topRepNameAr,
                topRepNameEn,
                topRepQty));
        }

        // Rank by GrossProfit descending
        var ranked = rawRows
            .OrderByDescending(r => r.GrossProfit)
            .ThenByDescending(r => r.SalesValue)
            .Select((r, idx) => r with { ProfitabilityRank = idx + 1 })
            .ToList();

        var totalQty = ranked.Sum(r => r.QuantitySold);
        var totalSales = RoundMoney(ranked.Sum(r => r.SalesValue));
        var totalCogs = RoundMoney(ranked.Sum(r => r.CostOfGoodsSold));
        var totalProfit = RoundMoney(ranked.Sum(r => r.GrossProfit));
        var overallMargin = totalSales > 0m ? RoundPercentage((totalProfit / totalSales) * 100m) : 0m;

        var summary = new ProductPerformanceSummaryDto(
            TotalProducts: ranked.Count,
            TotalQuantitySold: RoundMoney(totalQty),
            TotalSalesValue: totalSales,
            TotalCostOfGoodsSold: totalCogs,
            TotalGrossProfit: totalProfit,
            OverallProfitMarginPercentage: overallMargin);

        var pagedRows = ranked.Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize).ToList();

        var pagedResult = new PagedResult<ProductPerformanceRowDto>(
            pagedRows,
            ranked.Count,
            request.PageNumber,
            request.PageSize);

        return Result<ProductPerformanceReportDto>.Success(new ProductPerformanceReportDto(summary, pagedResult));
    }

    public async Task<Result<IReadOnlyList<ProductRepresentativeSalesDetailDto>>> GetProductRepresentativeBreakdownAsync(
        int productId, ProductPerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<ProductRepresentativeSalesDetailDto>>(Permissions.Reports.View) is { } authError)
            return authError;

        var valErr = Validate<ProductPerformanceFilterRequest, IReadOnlyList<ProductRepresentativeSalesDetailDto>>(ProdValidator, request);
        if (valErr is not null) return valErr;

        var product = await dbContext.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null)
            return Result<IReadOnlyList<ProductRepresentativeSalesDetailDto>>.Failure("Product.NotFound", $"Product with ID {productId} was not found.", ErrorType.NotFound);

        var lineQuery = dbContext.SalesInvoiceLines.AsNoTracking()
            .Include(l => l.SalesInvoice)
            .Where(l => l.ProductId == productId && l.SalesInvoice.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            lineQuery = lineQuery.Where(l => l.SalesInvoice.InvoiceDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            lineQuery = lineQuery.Where(l => l.SalesInvoice.InvoiceDate <= request.ToDate.Value);
        if (request.WarehouseId.HasValue)
            lineQuery = lineQuery.Where(l => l.SalesInvoice.WarehouseId == request.WarehouseId.Value);

        var salesByRep = await lineQuery
            .GroupBy(l => l.SalesInvoice.SalesRepresentativeId)
            .Select(g => new
            {
                RepId = g.Key,
                GrossQty = g.Sum(x => x.BaseQuantity),
                GrossSales = g.Sum(x => x.EffectiveNetAmount),
                InvoiceCount = g.Select(x => x.SalesInvoiceId).Distinct().Count()
            })
            .ToListAsync(ct);

        var returnLineQuery = dbContext.SalesReturnLines.AsNoTracking()
            .Include(rl => rl.SalesReturn).ThenInclude(sr => sr.SalesInvoice)
            .Where(rl => rl.ProductId == productId && rl.SalesReturn.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            returnLineQuery = returnLineQuery.Where(rl => rl.SalesReturn.ReturnDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            returnLineQuery = returnLineQuery.Where(rl => rl.SalesReturn.ReturnDate <= request.ToDate.Value);
        if (request.WarehouseId.HasValue)
            returnLineQuery = returnLineQuery.Where(rl => rl.SalesReturn.WarehouseId == request.WarehouseId.Value);

        var returnsByRep = await returnLineQuery
            .GroupBy(rl => rl.SalesReturn.SalesInvoice.SalesRepresentativeId)
            .Select(g => new
            {
                RepId = g.Key,
                ReturnedQty = g.Sum(x => x.BaseQuantity),
                ReturnedAmount = g.Sum(x => x.LineTotal)
            })
            .ToListAsync(ct);

        var repIds = salesByRep.Select(x => x.RepId)
            .Union(returnsByRep.Select(x => x.RepId))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var repsDict = await dbContext.SalesRepresentatives.AsNoTracking()
            .Where(r => repIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, ct);

        var allKeys = salesByRep.Select(x => x.RepId)
            .Union(returnsByRep.Select(x => x.RepId))
            .Distinct()
            .ToList();

        var details = new List<ProductRepresentativeSalesDetailDto>();

        foreach (var key in allKeys)
        {
            var s = salesByRep.FirstOrDefault(x => x.RepId == key);
            var r = returnsByRep.FirstOrDefault(x => x.RepId == key);

            var grossQty = s?.GrossQty ?? 0m;
            var grossSales = s?.GrossSales ?? 0m;
            var invCount = s?.InvoiceCount ?? 0;
            var retQty = r?.ReturnedQty ?? 0m;
            var retAmount = r?.ReturnedAmount ?? 0m;

            var netQty = RoundMoney(grossQty - retQty);
            var netSales = RoundMoney(grossSales - retAmount);

            string? repCode = null;
            string repNameAr = "مبيعات مباشرة (بدون مندوب)";
            string repNameEn = "Direct Sale (No Rep)";

            if (key.HasValue && repsDict.TryGetValue(key.Value, out var repEntity))
            {
                repCode = repEntity.Code;
                repNameAr = repEntity.NameAr;
                repNameEn = repEntity.NameEn;
            }

            details.Add(new ProductRepresentativeSalesDetailDto(
                key,
                repCode,
                repNameAr,
                repNameEn,
                RoundMoney(grossQty),
                RoundMoney(retQty),
                netQty,
                RoundMoney(grossSales),
                RoundMoney(retAmount),
                netSales,
                invCount,
                0m));
        }

        var totalProductNetQty = details.Sum(d => d.NetSoldQuantity);

        var result = details
            .Select(d =>
            {
                var pct = (totalProductNetQty > 0m && d.NetSoldQuantity > 0m)
                    ? RoundPercentage((d.NetSoldQuantity / totalProductNetQty) * 100m)
                    : 0m;
                return d with { SalesPercentage = pct };
            })
            .OrderByDescending(d => d.NetSoldQuantity)
            .ThenByDescending(d => d.NetSalesAmount)
            .ThenBy(d => d.SalesRepresentativeId ?? int.MaxValue)
            .ToList();

        return Result<IReadOnlyList<ProductRepresentativeSalesDetailDto>>.Success(result);
    }

    public async Task<Result<ExportFileResponse>> ExportProductPerformanceExcelAsync(
        ProductPerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetProductPerformanceCoreAsync(new ProductPerformanceFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            ProductId = request.ProductId,
            CategoryId = request.CategoryId,
            WarehouseId = request.WarehouseId,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Total Sales Value", report.Summary.TotalSalesValue.ToString("N2")),
            new("Total Gross Profit", report.Summary.TotalGrossProfit.ToString("N2")),
            new("Profit Margin", $"{report.Summary.OverallProfitMarginPercentage}%"),
            new("Quantity Sold", QuantityFormatting.Format(report.Summary.TotalQuantitySold))
        };

        var header = await BuildExportHeaderAsync("تقرير ربحية وأداء المنتجات", "Product Profitability & Performance Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<ProductPerformanceRowDto>>
        {
            new("Rank", r => r.ProfitabilityRank),
            new("Code", r => r.ProductCode),
            new("Product Name (Ar)", r => r.ProductNameAr),
            new("Product Name (En)", r => r.ProductNameEn),
            new("Category", r => r.CategoryNameEn),
            new("Unit", r => r.BaseUnitNameEn),
            new("Qty Sold", r => r.QuantitySold),
            new("Sales Value", r => r.SalesValue),
            new("COGS", r => r.CostOfGoodsSold),
            new("Gross Profit", r => r.GrossProfit),
            new("Margin %", r => $"{r.ProfitMarginPercentage}%"),
            new("Top Sales Rep", r => r.TopSalesRepresentativeNameEn ?? r.TopSalesRepresentativeNameAr ?? "-"),
            new("Rep Sold Qty", r => r.TopRepresentativeSoldQuantity)
        };

        var file = excelExport.ExportReport(header, "Product_Performance", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportProductPerformancePdfAsync(
        ProductPerformanceFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetProductPerformanceCoreAsync(new ProductPerformanceFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            ProductId = request.ProductId,
            CategoryId = request.CategoryId,
            WarehouseId = request.WarehouseId,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "إجمالي المبيعات" : "Total Sales", report.Summary.TotalSalesValue.ToString("N2")),
            new(isRtl ? "مجمل الربح" : "Gross Profit", report.Summary.TotalGrossProfit.ToString("N2")),
            new(isRtl ? "هامش الربح" : "Margin %", $"{report.Summary.OverallProfitMarginPercentage}%"),
            new(isRtl ? "الكمية المباعة" : "Qty Sold", QuantityFormatting.Format(report.Summary.TotalQuantitySold))
        };

        var header = await BuildExportHeaderAsync("تقرير ربحية وأداء المنتجات", "Product Profitability & Performance Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<ProductPerformanceRowDto>>
        {
            new(isRtl ? "الترتيب" : "Rank", r => r.ProfitabilityRank),
            new(isRtl ? "الكود" : "Code", r => r.ProductCode),
            new(isRtl ? "المنتج" : "Product", r => isRtl ? r.ProductNameAr : r.ProductNameEn),
            new(isRtl ? "التصنيف" : "Category", r => isRtl ? r.CategoryNameAr : r.CategoryNameEn),
            new(isRtl ? "الكمية" : "Qty", r => QuantityFormatting.Format(r.QuantitySold)),
            new(isRtl ? "قيمة البيع" : "Revenue", r => r.SalesValue.ToString("N2")),
            new(isRtl ? "التكلفة" : "COGS", r => r.CostOfGoodsSold.ToString("N2")),
            new(isRtl ? "الربح" : "Profit", r => r.GrossProfit.ToString("N2")),
            new(isRtl ? "الهامش" : "Margin", r => $"{r.ProfitMarginPercentage}%"),
            new(isRtl ? "المندوب الأكثر مبيعاً" : "Top Sales Rep", r => isRtl ? (r.TopSalesRepresentativeNameAr ?? "-") : (r.TopSalesRepresentativeNameEn ?? r.TopSalesRepresentativeNameAr ?? "-")),
            new(isRtl ? "كمية المندوب" : "Rep Sold Qty", r => QuantityFormatting.Format(r.TopRepresentativeSoldQuantity))
        };

        var file = pdfExport.ExportReport(header, "Product_Performance", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 4. Sales Report

    public async Task<Result<SalesReportDto>> GetSalesReportAsync(
        SalesReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetSalesReportCoreAsync(request, ct);
    }

    private async Task<Result<SalesReportDto>> GetSalesReportCoreAsync(
        SalesReportFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<SalesReportFilterRequest, SalesReportDto>(SalesValidator, request);
        if (valErr is not null) return valErr;

        var query = dbContext.SalesInvoices.AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.SalesRepresentative)
            .Include(i => i.Warehouse)
            .AsQueryable();

        if (request.Status.HasValue)
            query = query.Where(i => i.Status == request.Status.Value);
        else
            query = query.Where(i => i.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            query = query.Where(i => i.InvoiceDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            query = query.Where(i => i.InvoiceDate <= request.ToDate.Value);
        if (request.CustomerId.HasValue)
            query = query.Where(i => i.CustomerId == request.CustomerId.Value);
        if (request.RepresentativeId.HasValue)
            query = query.Where(i => i.SalesRepresentativeId == request.RepresentativeId.Value);
        if (request.WarehouseId.HasValue)
            query = query.Where(i => i.WarehouseId == request.WarehouseId.Value);
        if (request.PaymentType.HasValue)
            query = query.Where(i => i.PaymentType == request.PaymentType.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(i => i.InvoiceNumber.ToLower().Contains(search) || i.Customer.NameAr.ToLower().Contains(search) || i.Customer.NameEn.ToLower().Contains(search));
        }

        var totalCount = await query.CountAsync(ct);

        var summaryData = await query.Select(i => new
        {
            i.GoodsSubtotal,
            i.HeaderDiscountAmount,
            i.TaxAmount,
            i.GrandTotal,
            i.PaidAmount,
            i.RemainingAmount
        }).ToListAsync(ct);

        decimal totalReturns = 0m;
        if (!request.Status.HasValue || request.Status.Value == DocumentStatus.Approved)
        {
            var returnQuery = dbContext.SalesReturns.AsNoTracking()
                .Where(r => r.Status == DocumentStatus.Approved && r.SalesInvoice.Status == DocumentStatus.Approved);
            if (request.FromDate.HasValue)
                returnQuery = returnQuery.Where(r => r.ReturnDate >= request.FromDate.Value);
            if (request.ToDate.HasValue)
                returnQuery = returnQuery.Where(r => r.ReturnDate <= request.ToDate.Value);
            if (request.CustomerId.HasValue)
                returnQuery = returnQuery.Where(r => r.SalesInvoice.CustomerId == request.CustomerId.Value);
            if (request.RepresentativeId.HasValue)
                returnQuery = returnQuery.Where(r => r.SalesInvoice.SalesRepresentativeId == request.RepresentativeId.Value);
            if (request.WarehouseId.HasValue)
                returnQuery = returnQuery.Where(r => r.SalesInvoice.WarehouseId == request.WarehouseId.Value);
            if (request.PaymentType.HasValue)
                returnQuery = returnQuery.Where(r => r.SalesInvoice.PaymentType == request.PaymentType.Value);
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim().ToLower();
                returnQuery = returnQuery.Where(r =>
                    r.SalesInvoice.InvoiceNumber.ToLower().Contains(search) ||
                    r.SalesInvoice.Customer.NameAr.ToLower().Contains(search) ||
                    r.SalesInvoice.Customer.NameEn.ToLower().Contains(search));
            }

            totalReturns = await returnQuery.SumAsync(r => (decimal?)r.TotalReturnAmount, ct) ?? 0m;
        }

        var totalGoods = RoundMoney(summaryData.Sum(x => x.GoodsSubtotal));
        var totalDiscounts = RoundMoney(summaryData.Sum(x => x.HeaderDiscountAmount));
        var totalTax = RoundMoney(summaryData.Sum(x => x.TaxAmount));
        var totalGrand = RoundMoney(summaryData.Sum(x => x.GrandTotal));
        var totalPaid = RoundMoney(summaryData.Sum(x => x.PaidAmount));
        var totalRemaining = RoundMoney(summaryData.Sum(x => x.RemainingAmount));
        var netRevenue = RoundMoney(totalGrand - totalReturns);

        var summary = new SalesReportSummaryDto(
            TotalInvoicesCount: totalCount,
            TotalGoodsSubtotal: totalGoods,
            TotalDiscounts: totalDiscounts,
            TotalTaxAmount: totalTax,
            TotalGrandTotal: totalGrand,
            TotalPaidAmount: totalPaid,
            TotalRemainingAmount: totalRemaining,
            TotalReturnsAmount: RoundMoney(totalReturns),
            NetSalesRevenue: netRevenue);

        var pagedInvoices = await query
            .OrderByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.InvoiceNumber)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(i => new SalesReportRowDto(
                i.Id,
                i.InvoiceNumber,
                i.InvoiceDate,
                i.Customer.Code,
                i.Customer.NameAr,
                i.Customer.NameEn,
                i.SalesRepresentative != null ? i.SalesRepresentative.NameAr : null,
                i.SalesRepresentative != null ? i.SalesRepresentative.NameEn : null,
                i.Warehouse.NameAr,
                i.Warehouse.NameEn,
                i.PaymentType,
                i.GoodsSubtotal,
                i.HeaderDiscountAmount,
                i.TaxAmount,
                i.GrandTotal,
                i.PaidAmount,
                i.RemainingAmount,
                i.RemainingAmount == 0m ? "Paid" : (i.PaidAmount > 0m ? "PartiallyPaid" : "Unpaid"),
                i.Status,
                i.SalesRepresentativeId,
                i.WarehouseId))
            .ToListAsync(ct);

        var pagedResult = new PagedResult<SalesReportRowDto>(
            pagedInvoices,
            totalCount,
            request.PageNumber,
            request.PageSize);

        return Result<SalesReportDto>.Success(new SalesReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportSalesExcelAsync(
        SalesReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetSalesReportCoreAsync(new SalesReportFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            CustomerId = request.CustomerId,
            RepresentativeId = request.RepresentativeId,
            WarehouseId = request.WarehouseId,
            PaymentType = request.PaymentType,
            Status = request.Status,
            Search = request.Search,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Total Invoices", report.Summary.TotalInvoicesCount.ToString()),
            new("Grand Total", report.Summary.TotalGrandTotal.ToString("N2")),
            new("Paid Amount", report.Summary.TotalPaidAmount.ToString("N2")),
            new("Remaining Amount", report.Summary.TotalRemainingAmount.ToString("N2")),
            new("Returns", report.Summary.TotalReturnsAmount.ToString("N2")),
            new("Net Revenue", report.Summary.NetSalesRevenue.ToString("N2"))
        };

        var baseHeader = await BuildExportHeaderAsync("تقرير فواتير المبيعات", "Sales Invoices Report", request.FromDate, request.ToDate, summaryCards, ct);
        var filterMeta = await BuildInvoiceReportFilterSubtitleAsync(request.RepresentativeId, request.WarehouseId, request.CustomerId, null, (int?)request.PaymentType, isRtl: false, bilingual: true, ct);
        var header = string.IsNullOrWhiteSpace(filterMeta) ? baseHeader : baseHeader with { Subtitle = $"{baseHeader.Subtitle} | {filterMeta}" };

        var columns = new List<ExportColumn<SalesReportRowDto>>
        {
            new("Invoice #", r => r.InvoiceNumber),
            new("Date", r => r.InvoiceDate.ToString("yyyy-MM-dd")),
            new("Customer (Ar)", r => r.CustomerNameAr),
            new("Customer (En)", r => r.CustomerNameEn),
            new("Representative ID", r => r.RepresentativeId.HasValue ? (object)r.RepresentativeId.Value : "Unassigned"),
            new("Representative (Ar)", r => r.RepresentativeNameAr ?? "غير محدد"),
            new("Representative (En)", r => r.RepresentativeNameEn ?? "Unassigned"),
            new("Warehouse ID", r => r.WarehouseId),
            new("Warehouse (Ar)", r => r.WarehouseNameAr),
            new("Warehouse (En)", r => r.WarehouseNameEn),
            new("Payment Type", r => FormatPaymentType((int)r.PaymentType, isRtl: false)),
            new("Subtotal", r => r.GoodsSubtotal),
            new("Discount", r => r.DiscountAmount),
            new("Tax", r => r.TaxAmount),
            new("Grand Total", r => r.GrandTotal),
            new("Paid", r => r.PaidAmount),
            new("Remaining", r => r.RemainingAmount),
            new("Payment Status", r => FormatPaymentStatus(r.PaymentStatus, isRtl: false))
        };

        var file = excelExport.ExportReport(header, "Sales_Invoices", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportSalesPdfAsync(
        SalesReportFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetSalesReportCoreAsync(new SalesReportFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            CustomerId = request.CustomerId,
            RepresentativeId = request.RepresentativeId,
            WarehouseId = request.WarehouseId,
            PaymentType = request.PaymentType,
            Status = request.Status,
            Search = request.Search,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "عدد الفواتير" : "Invoices", report.Summary.TotalInvoicesCount.ToString()),
            new(isRtl ? "إجمالي الفواتير" : "Grand Total", report.Summary.TotalGrandTotal.ToString("N2")),
            new(isRtl ? "المسدد" : "Paid", report.Summary.TotalPaidAmount.ToString("N2")),
            new(isRtl ? "المتبقي" : "Remaining", report.Summary.TotalRemainingAmount.ToString("N2")),
            new(isRtl ? "المرتجعات" : "Returns", report.Summary.TotalReturnsAmount.ToString("N2")),
            new(isRtl ? "صافي المبيعات" : "Net Sales", report.Summary.NetSalesRevenue.ToString("N2"))
        };

        var baseHeader = await BuildExportHeaderAsync("تقرير فواتير المبيعات", "Sales Invoices Report", request.FromDate, request.ToDate, summaryCards, ct);
        var filterMeta = await BuildInvoiceReportFilterSubtitleAsync(request.RepresentativeId, request.WarehouseId, request.CustomerId, null, (int?)request.PaymentType, isRtl, bilingual: false, ct);
        var header = string.IsNullOrWhiteSpace(filterMeta) ? baseHeader : baseHeader with { Subtitle = $"{baseHeader.Subtitle} | {filterMeta}" };

        var unassignedRepLabel = isRtl ? "غير محدد" : "Unassigned";

        var columns = new List<ExportColumn<SalesReportRowDto>>
        {
            new(isRtl ? "رقم الفاتورة" : "Invoice #", r => r.InvoiceNumber),
            new(isRtl ? "التاريخ" : "Date", r => r.InvoiceDate.ToString("yyyy-MM-dd")),
            new(isRtl ? "العميل" : "Customer", r => isRtl ? r.CustomerNameAr : r.CustomerNameEn),
            new(isRtl ? "رقم المندوب" : "Rep ID", r => r.RepresentativeId?.ToString() ?? "-"),
            new(isRtl ? "المندوب" : "Representative", r => (isRtl ? r.RepresentativeNameAr : r.RepresentativeNameEn) ?? unassignedRepLabel),
            new(isRtl ? "رقم المستودع" : "Wh ID", r => r.WarehouseId),
            new(isRtl ? "المستودع" : "Warehouse", r => isRtl ? r.WarehouseNameAr : r.WarehouseNameEn),
            new(isRtl ? "نوع الدفع" : "Payment Type", r => FormatPaymentType((int)r.PaymentType, isRtl)),
            new(isRtl ? "الخصم" : "Discount", r => r.DiscountAmount.ToString("N2")),
            new(isRtl ? "الضريبة" : "Tax", r => r.TaxAmount.ToString("N2")),
            new(isRtl ? "الإجمالي" : "Grand Total", r => r.GrandTotal.ToString("N2")),
            new(isRtl ? "المسدد" : "Paid", r => r.PaidAmount.ToString("N2")),
            new(isRtl ? "المتبقي" : "Remaining", r => r.RemainingAmount.ToString("N2")),
            new(isRtl ? "حالة السداد" : "Payment Status", r => FormatPaymentStatus(r.PaymentStatus, isRtl))
        };

        var file = pdfExport.ExportReport(header, "Sales_Invoices", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 5. Purchases Report

    public async Task<Result<PurchasesReportDto>> GetPurchasesReportAsync(
        PurchasesReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PurchasesReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetPurchasesReportCoreAsync(request, ct);
    }

    private async Task<Result<PurchasesReportDto>> GetPurchasesReportCoreAsync(
        PurchasesReportFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<PurchasesReportFilterRequest, PurchasesReportDto>(PurchasesValidator, request);
        if (valErr is not null) return valErr;

        var query = dbContext.PurchaseInvoices.AsNoTracking()
            .Include(p => p.Supplier)
            .Include(p => p.Warehouse)
            .AsQueryable();

        if (request.Status.HasValue)
            query = query.Where(p => p.Status == request.Status.Value);
        else
            query = query.Where(p => p.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            query = query.Where(p => p.InvoiceDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            query = query.Where(p => p.InvoiceDate <= request.ToDate.Value);
        if (request.SupplierId.HasValue)
            query = query.Where(p => p.SupplierId == request.SupplierId.Value);
        if (request.WarehouseId.HasValue)
            query = query.Where(p => p.WarehouseId == request.WarehouseId.Value);
        if (request.PaymentType.HasValue)
            query = query.Where(p => p.PaymentType == request.PaymentType.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(p => p.InvoiceNumber.ToLower().Contains(search) || p.Supplier.NameAr.ToLower().Contains(search) || p.Supplier.NameEn.ToLower().Contains(search));
        }

        var totalCount = await query.CountAsync(ct);

        var summaryData = await query.Select(p => new
        {
            p.NetGoodsTotal,
            p.TotalExpenses,
            p.TaxAmount,
            p.GrandTotal,
            p.PaidAmount,
            p.RemainingAmount
        }).ToListAsync(ct);

        decimal totalReturns = 0m;
        if (!request.Status.HasValue || request.Status.Value == DocumentStatus.Approved)
        {
            var returnQuery = dbContext.PurchaseReturns.AsNoTracking()
                .Where(r => r.Status == DocumentStatus.Approved && r.PurchaseInvoice.Status == DocumentStatus.Approved);
            if (request.FromDate.HasValue)
                returnQuery = returnQuery.Where(r => r.ReturnDate >= request.FromDate.Value);
            if (request.ToDate.HasValue)
                returnQuery = returnQuery.Where(r => r.ReturnDate <= request.ToDate.Value);
            if (request.SupplierId.HasValue)
                returnQuery = returnQuery.Where(r => r.PurchaseInvoice.SupplierId == request.SupplierId.Value);
            if (request.WarehouseId.HasValue)
                returnQuery = returnQuery.Where(r => r.PurchaseInvoice.WarehouseId == request.WarehouseId.Value);
            if (request.PaymentType.HasValue)
                returnQuery = returnQuery.Where(r => r.PurchaseInvoice.PaymentType == request.PaymentType.Value);
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim().ToLower();
                returnQuery = returnQuery.Where(r =>
                    r.PurchaseInvoice.InvoiceNumber.ToLower().Contains(search) ||
                    r.PurchaseInvoice.Supplier.NameAr.ToLower().Contains(search) ||
                    r.PurchaseInvoice.Supplier.NameEn.ToLower().Contains(search));
            }

            totalReturns = await returnQuery.SumAsync(r => (decimal?)r.TotalReturnAmount, ct) ?? 0m;
        }

        var netGoods = RoundMoney(summaryData.Sum(x => x.NetGoodsTotal));
        var totalExpenses = RoundMoney(summaryData.Sum(x => x.TotalExpenses));
        var totalTax = RoundMoney(summaryData.Sum(x => x.TaxAmount));
        var totalGrand = RoundMoney(summaryData.Sum(x => x.GrandTotal));
        var totalPaid = RoundMoney(summaryData.Sum(x => x.PaidAmount));
        var totalRemaining = RoundMoney(summaryData.Sum(x => x.RemainingAmount));
        var netPurchases = RoundMoney(totalGrand - totalReturns);

        var summary = new PurchasesReportSummaryDto(
            TotalInvoicesCount: totalCount,
            TotalNetGoods: netGoods,
            TotalExpenses: totalExpenses,
            TotalTaxAmount: totalTax,
            TotalGrandTotal: totalGrand,
            TotalPaidAmount: totalPaid,
            TotalRemainingAmount: totalRemaining,
            TotalReturnsAmount: RoundMoney(totalReturns),
            NetPurchasesTotal: netPurchases);

        var pagedInvoices = await query
            .OrderByDescending(p => p.InvoiceDate)
            .ThenByDescending(p => p.InvoiceNumber)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(p => new PurchasesReportRowDto(
                p.Id,
                p.InvoiceNumber,
                p.InvoiceDate,
                p.Supplier.Code,
                p.Supplier.NameAr,
                p.Supplier.NameEn,
                p.Warehouse.NameAr,
                p.Warehouse.NameEn,
                p.PaymentType,
                p.NetGoodsTotal,
                p.TotalExpenses,
                p.TaxAmount,
                p.GrandTotal,
                p.PaidAmount,
                p.RemainingAmount,
                p.Status,
                p.WarehouseId,
                p.RemainingAmount == 0m ? "Paid" : (p.PaidAmount > 0m ? "PartiallyPaid" : "Unpaid")))
            .ToListAsync(ct);

        var pagedResult = new PagedResult<PurchasesReportRowDto>(
            pagedInvoices,
            totalCount,
            request.PageNumber,
            request.PageSize);

        return Result<PurchasesReportDto>.Success(new PurchasesReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportPurchasesExcelAsync(
        PurchasesReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetPurchasesReportCoreAsync(new PurchasesReportFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            SupplierId = request.SupplierId,
            WarehouseId = request.WarehouseId,
            PaymentType = request.PaymentType,
            Status = request.Status,
            Search = request.Search,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Total Invoices", report.Summary.TotalInvoicesCount.ToString()),
            new("Grand Total", report.Summary.TotalGrandTotal.ToString("N2")),
            new("Paid Amount", report.Summary.TotalPaidAmount.ToString("N2")),
            new("Remaining Amount", report.Summary.TotalRemainingAmount.ToString("N2")),
            new("Returns", report.Summary.TotalReturnsAmount.ToString("N2")),
            new("Net Purchases", report.Summary.NetPurchasesTotal.ToString("N2"))
        };

        var baseHeader = await BuildExportHeaderAsync("تقرير فواتير المشتريات", "Purchase Invoices Report", request.FromDate, request.ToDate, summaryCards, ct);
        var filterMeta = await BuildInvoiceReportFilterSubtitleAsync(null, request.WarehouseId, null, request.SupplierId, (int?)request.PaymentType, isRtl: false, bilingual: true, ct);
        var header = string.IsNullOrWhiteSpace(filterMeta) ? baseHeader : baseHeader with { Subtitle = $"{baseHeader.Subtitle} | {filterMeta}" };

        var columns = new List<ExportColumn<PurchasesReportRowDto>>
        {
            new("Invoice #", r => r.InvoiceNumber),
            new("Date", r => r.InvoiceDate.ToString("yyyy-MM-dd")),
            new("Supplier (Ar)", r => r.SupplierNameAr),
            new("Supplier (En)", r => r.SupplierNameEn),
            new("Warehouse ID", r => r.WarehouseId),
            new("Warehouse (Ar)", r => r.WarehouseNameAr),
            new("Warehouse (En)", r => r.WarehouseNameEn),
            new("Payment Type", r => FormatPaymentType((int)r.PaymentType, isRtl: false)),
            new("Goods Net", r => r.NetGoodsTotal),
            new("Expenses", r => r.TotalExpenses),
            new("Tax", r => r.TaxAmount),
            new("Grand Total", r => r.GrandTotal),
            new("Paid", r => r.PaidAmount),
            new("Remaining", r => r.RemainingAmount),
            new("Payment Status", r => FormatPaymentStatus(r.PaymentStatus, isRtl: false))
        };

        var file = excelExport.ExportReport(header, "Purchase_Invoices", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportPurchasesPdfAsync(
        PurchasesReportFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetPurchasesReportCoreAsync(new PurchasesReportFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            SupplierId = request.SupplierId,
            WarehouseId = request.WarehouseId,
            PaymentType = request.PaymentType,
            Status = request.Status,
            Search = request.Search,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "عدد الفواتير" : "Invoices", report.Summary.TotalInvoicesCount.ToString()),
            new(isRtl ? "إجمالي المشتريات" : "Grand Total", report.Summary.TotalGrandTotal.ToString("N2")),
            new(isRtl ? "المسدد للموردين" : "Paid", report.Summary.TotalPaidAmount.ToString("N2")),
            new(isRtl ? "المتبقي للموردين" : "Remaining", report.Summary.TotalRemainingAmount.ToString("N2")),
            new(isRtl ? "المرتجعات" : "Returns", report.Summary.TotalReturnsAmount.ToString("N2")),
            new(isRtl ? "صافي المشتريات" : "Net Purchases", report.Summary.NetPurchasesTotal.ToString("N2"))
        };

        var baseHeader = await BuildExportHeaderAsync("تقرير فواتير المشتريات", "Purchase Invoices Report", request.FromDate, request.ToDate, summaryCards, ct);
        var filterMeta = await BuildInvoiceReportFilterSubtitleAsync(null, request.WarehouseId, null, request.SupplierId, (int?)request.PaymentType, isRtl, bilingual: false, ct);
        var header = string.IsNullOrWhiteSpace(filterMeta) ? baseHeader : baseHeader with { Subtitle = $"{baseHeader.Subtitle} | {filterMeta}" };

        var columns = new List<ExportColumn<PurchasesReportRowDto>>
        {
            new(isRtl ? "رقم الفاتورة" : "Invoice #", r => r.InvoiceNumber),
            new(isRtl ? "التاريخ" : "Date", r => r.InvoiceDate.ToString("yyyy-MM-dd")),
            new(isRtl ? "المورد" : "Supplier", r => isRtl ? r.SupplierNameAr : r.SupplierNameEn),
            new(isRtl ? "رقم المستودع" : "Wh ID", r => r.WarehouseId),
            new(isRtl ? "المستودع" : "Warehouse", r => isRtl ? r.WarehouseNameAr : r.WarehouseNameEn),
            new(isRtl ? "نوع الدفع" : "Payment Type", r => FormatPaymentType((int)r.PaymentType, isRtl)),
            new(isRtl ? "البضاعة" : "Goods Net", r => r.NetGoodsTotal.ToString("N2")),
            new(isRtl ? "المصاريف" : "Expenses", r => r.TotalExpenses.ToString("N2")),
            new(isRtl ? "الضريبة" : "Tax", r => r.TaxAmount.ToString("N2")),
            new(isRtl ? "الإجمالي" : "Total", r => r.GrandTotal.ToString("N2")),
            new(isRtl ? "المسدد" : "Paid", r => r.PaidAmount.ToString("N2")),
            new(isRtl ? "المتبقي" : "Remaining", r => r.RemainingAmount.ToString("N2")),
            new(isRtl ? "حالة السداد" : "Payment Status", r => FormatPaymentStatus(r.PaymentStatus, isRtl))
        };

        var file = pdfExport.ExportReport(header, "Purchase_Invoices", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    private static string FormatPaymentType(int paymentType, bool isRtl) => paymentType switch
    {
        1 => isRtl ? "نقدي (كاش)" : "Cash",
        2 => isRtl ? "آجل" : "Credit",
        3 => isRtl ? "جزئي" : "Partial",
        _ => paymentType.ToString()
    };

    private static string FormatPaymentStatus(string status, bool isRtl) => status switch
    {
        "Paid" => isRtl ? "مسدد بالكامل" : "Paid",
        "PartiallyPaid" => isRtl ? "مسدد جزئياً" : "Partially Paid",
        "Unpaid" => isRtl ? "غير مسدد" : "Unpaid",
        _ => status
    };

    private async Task<string> BuildInvoiceReportFilterSubtitleAsync(
        int? repId,
        int? warehouseId,
        int? customerId,
        int? supplierId,
        int? paymentType,
        bool isRtl,
        bool bilingual,
        CancellationToken ct)
    {
        var parts = new List<string>();

        if (repId.HasValue)
        {
            var rep = await dbContext.SalesRepresentatives.AsNoTracking()
                .Where(r => r.Id == repId.Value)
                .Select(r => new { r.Code, r.NameAr, r.NameEn })
                .FirstOrDefaultAsync(ct);
            var repText = rep is null ? $"#{repId.Value}" : bilingual ? $"{rep.Code} - {rep.NameAr} / {rep.NameEn}" : $"{rep.Code} - {(isRtl ? rep.NameAr : rep.NameEn)}";
            parts.Add(isRtl ? $"المندوب: {repText}" : $"Representative: {repText}");
        }

        if (customerId.HasValue)
        {
            var cust = await dbContext.Customers.AsNoTracking()
                .Where(c => c.Id == customerId.Value)
                .Select(c => new { c.Code, c.NameAr, c.NameEn })
                .FirstOrDefaultAsync(ct);
            var custText = cust is null ? $"#{customerId.Value}" : bilingual ? $"{cust.Code} - {cust.NameAr} / {cust.NameEn}" : $"{cust.Code} - {(isRtl ? cust.NameAr : cust.NameEn)}";
            parts.Add(isRtl ? $"العميل: {custText}" : $"Customer: {custText}");
        }

        if (supplierId.HasValue)
        {
            var sup = await dbContext.Suppliers.AsNoTracking()
                .Where(s => s.Id == supplierId.Value)
                .Select(s => new { s.Code, s.NameAr, s.NameEn })
                .FirstOrDefaultAsync(ct);
            var supText = sup is null ? $"#{supplierId.Value}" : bilingual ? $"{sup.Code} - {sup.NameAr} / {sup.NameEn}" : $"{sup.Code} - {(isRtl ? sup.NameAr : sup.NameEn)}";
            parts.Add(isRtl ? $"المورد: {supText}" : $"Supplier: {supText}");
        }

        if (warehouseId.HasValue)
        {
            var wh = await dbContext.Warehouses.AsNoTracking()
                .Where(w => w.Id == warehouseId.Value)
                .Select(w => new { w.Code, w.NameAr, w.NameEn })
                .FirstOrDefaultAsync(ct);
            var whText = wh is null ? $"#{warehouseId.Value}" : bilingual ? $"{wh.Code} - {wh.NameAr} / {wh.NameEn}" : $"{wh.Code} - {(isRtl ? wh.NameAr : wh.NameEn)}";
            parts.Add(isRtl ? $"المستودع: {whText}" : $"Warehouse: {whText}");
        }

        if (paymentType.HasValue)
        {
            var ptText = bilingual
                ? $"{FormatPaymentType(paymentType.Value, isRtl: true)} / {FormatPaymentType(paymentType.Value, isRtl: false)}"
                : FormatPaymentType(paymentType.Value, isRtl);
            parts.Add(isRtl ? $"نوع الدفع: {ptText}" : $"Payment Type: {ptText}");
        }

        return string.Join(" | ", parts);
    }

    #endregion

    #region 6. Inventory Report

    public async Task<Result<InventoryReportDto>> GetInventoryReportAsync(
        InventoryReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<InventoryReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetInventoryReportCoreAsync(request, ct);
    }

    private async Task<Result<InventoryReportDto>> GetInventoryReportCoreAsync(
        InventoryReportFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<InventoryReportFilterRequest, InventoryReportDto>(InvValidator, request);
        if (valErr is not null) return valErr;

        var balanceQuery = dbContext.StockBalances.AsNoTracking()
            .Include(b => b.Warehouse)
            .Include(b => b.Product).ThenInclude(p => p.Category)
            .Include(b => b.Product).ThenInclude(p => p.BaseUnit)
            .AsQueryable();

        if (request.WarehouseId.HasValue)
            balanceQuery = balanceQuery.Where(b => b.WarehouseId == request.WarehouseId.Value);
        if (request.ProductId.HasValue)
            balanceQuery = balanceQuery.Where(b => b.ProductId == request.ProductId.Value);
        if (request.CategoryId.HasValue)
            balanceQuery = balanceQuery.Where(b => b.Product.CategoryId == request.CategoryId.Value);
        if (request.StockStatus.HasValue)
            balanceQuery = balanceQuery.Where(b => b.StockStatus == request.StockStatus.Value);

        var groupedBalances = await balanceQuery
            .GroupBy(b => new { b.WarehouseId, b.ProductId })
            .Select(g => new
            {
                g.Key.WarehouseId,
                g.Key.ProductId,
                Warehouse = g.First().Warehouse,
                Product = g.First().Product,
                Available = g.Where(x => x.StockStatus == StockStatus.Available).Sum(x => x.QuantityOnHand),
                Damaged = g.Where(x => x.StockStatus == StockStatus.Damaged).Sum(x => x.QuantityOnHand),
                Expired = g.Where(x => x.StockStatus == StockStatus.Expired).Sum(x => x.QuantityOnHand)
            })
            .ToListAsync(ct);

        var costs = await dbContext.ProductCosts.AsNoTracking()
            .ToDictionaryAsync(c => c.ProductId, c => c.AverageCost, ct);

        var allRows = new List<InventoryReportRowDto>();
        foreach (var item in groupedBalances)
        {
            costs.TryGetValue(item.ProductId, out var avgCost);

            var totalQty = item.Available + item.Damaged + item.Expired;
            var stockVal = RoundMoney(item.Available * avgCost);
            var totalVal = RoundMoney(totalQty * avgCost);

            allRows.Add(new InventoryReportRowDto(
                item.WarehouseId,
                item.Warehouse.NameAr,
                item.Warehouse.NameEn,
                item.Warehouse.Type,
                item.ProductId,
                item.Product.Code,
                item.Product.NameAr,
                item.Product.NameEn,
                item.Product.Category.NameAr,
                item.Product.Category.NameEn,
                item.Product.BaseUnit.NameAr,
                item.Product.BaseUnit.NameEn,
                RoundMoney(item.Available),
                RoundMoney(item.Damaged),
                RoundMoney(item.Expired),
                RoundMoney(totalQty),
                RoundMoney(avgCost),
                stockVal,
                totalVal));
        }

        var summary = new InventoryReportSummaryDto(
            TotalItems: allRows.Count,
            TotalAvailableQuantity: RoundMoney(allRows.Sum(r => r.AvailableQuantity)),
            TotalDamagedQuantity: RoundMoney(allRows.Sum(r => r.DamagedQuantity)),
            TotalExpiredQuantity: RoundMoney(allRows.Sum(r => r.ExpiredQuantity)),
            TotalQuantity: RoundMoney(allRows.Sum(r => r.TotalQuantity)),
            TotalStockValue: RoundMoney(allRows.Sum(r => r.StockValue)),
            TotalOverallValue: RoundMoney(allRows.Sum(r => r.TotalValue)));

        var sorted = allRows.OrderBy(r => r.WarehouseNameEn).ThenBy(r => r.ProductCode).ToList();
        var pagedRows = sorted.Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize).ToList();

        var pagedResult = new PagedResult<InventoryReportRowDto>(
            pagedRows,
            allRows.Count,
            request.PageNumber,
            request.PageSize);

        return Result<InventoryReportDto>.Success(new InventoryReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportInventoryExcelAsync(
        InventoryReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetInventoryReportCoreAsync(new InventoryReportFilterRequest
        {
            WarehouseId = request.WarehouseId,
            CategoryId = request.CategoryId,
            ProductId = request.ProductId,
            StockStatus = request.StockStatus,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Available Stock Value", report.Summary.TotalStockValue.ToString("N2")),
            new("Available Quantity", QuantityFormatting.Format(report.Summary.TotalAvailableQuantity)),
            new("Damaged Quantity", QuantityFormatting.Format(report.Summary.TotalDamagedQuantity)),
            new("Expired Quantity", QuantityFormatting.Format(report.Summary.TotalExpiredQuantity))
        };

        var header = await BuildExportHeaderAsync("تقرير جرد وقيمة المخزون", "Inventory Stock & Valuation Report", null, null, summaryCards, ct);

        var columns = new List<ExportColumn<InventoryReportRowDto>>
        {
            new("Warehouse", r => r.WarehouseNameEn),
            new("Product Code", r => r.ProductCode),
            new("Product Name (Ar)", r => r.ProductNameAr),
            new("Product Name (En)", r => r.ProductNameEn),
            new("Category", r => r.CategoryNameEn),
            new("Unit", r => r.BaseUnitNameEn),
            new("Available Qty", r => r.AvailableQuantity),
            new("Damaged Qty", r => r.DamagedQuantity),
            new("Expired Qty", r => r.ExpiredQuantity),
            new("Total Qty", r => r.TotalQuantity),
            new("Average Cost (MWAC)", r => r.AverageCost),
            new("Available Value", r => r.StockValue)
        };

        var file = excelExport.ExportReport(header, "Inventory_Report", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportInventoryPdfAsync(
        InventoryReportFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetInventoryReportCoreAsync(new InventoryReportFilterRequest
        {
            WarehouseId = request.WarehouseId,
            CategoryId = request.CategoryId,
            ProductId = request.ProductId,
            StockStatus = request.StockStatus,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "قيمة المخزون الصالح" : "Stock Value", report.Summary.TotalStockValue.ToString("N2")),
            new(isRtl ? "الكمية الصالحة" : "Available Qty", QuantityFormatting.Format(report.Summary.TotalAvailableQuantity)),
            new(isRtl ? "الكمية التالفة" : "Damaged Qty", QuantityFormatting.Format(report.Summary.TotalDamagedQuantity)),
            new(isRtl ? "الكمية المنتهية" : "Expired Qty", QuantityFormatting.Format(report.Summary.TotalExpiredQuantity))
        };

        var header = await BuildExportHeaderAsync("تقرير جرد وقيمة المخزون", "Inventory Stock & Valuation Report", null, null, summaryCards, ct);

        var columns = new List<ExportColumn<InventoryReportRowDto>>
        {
            new(isRtl ? "المستودع" : "Warehouse", r => isRtl ? r.WarehouseNameAr : r.WarehouseNameEn),
            new(isRtl ? "الكود" : "Code", r => r.ProductCode),
            new(isRtl ? "المنتج" : "Product", r => isRtl ? r.ProductNameAr : r.ProductNameEn),
            new(isRtl ? "الوحدة" : "Unit", r => isRtl ? r.BaseUnitNameAr : r.BaseUnitNameEn),
            new(isRtl ? "صالح" : "Available", r => QuantityFormatting.Format(r.AvailableQuantity)),
            new(isRtl ? "تالف" : "Damaged", r => QuantityFormatting.Format(r.DamagedQuantity)),
            new(isRtl ? "منتهي" : "Expired", r => QuantityFormatting.Format(r.ExpiredQuantity)),
            new(isRtl ? "متوسط التكلفة" : "Avg Cost", r => r.AverageCost.ToString("N2")),
            new(isRtl ? "القيمة" : "Stock Value", r => r.StockValue.ToString("N2"))
        };

        var file = pdfExport.ExportReport(header, "Inventory_Report", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 7. Customer & Supplier Balances Report

    public async Task<Result<PartyBalanceReportDto>> GetPartyBalancesReportAsync(
        PartyBalancesReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PartyBalanceReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetPartyBalancesReportCoreAsync(request, ct);
    }

    private async Task<Result<PartyBalanceReportDto>> GetPartyBalancesReportCoreAsync(
        PartyBalancesReportFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<PartyBalancesReportFilterRequest, PartyBalanceReportDto>(PartyValidator, request);
        if (valErr is not null) return valErr;

        var runtimeSettings = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var businessTimeZoneId = runtimeSettings.BusinessTimeZoneId;

        var allRows = new List<PartyBalanceReportRowDto>();

        if (request.PartyType == PartyType.Customer)
        {
            var custQuery = dbContext.Customers.AsNoTracking().Include(c => c.Area).AsQueryable();
            if (request.PartyId.HasValue)
                custQuery = custQuery.Where(c => c.Id == request.PartyId.Value);
            if (request.AreaId.HasValue)
                custQuery = custQuery.Where(c => c.AreaId == request.AreaId.Value);
            if (request.CityId.HasValue)
                custQuery = custQuery.Where(c => c.Area.CityId == request.CityId.Value);

            var customers = await custQuery.OrderBy(c => c.Code).ToListAsync(ct);
            var custIds = customers.Select(c => c.Id).ToList();

            var currentBalances = await dbContext.CustomerBalances.AsNoTracking()
                .Where(b => custIds.Contains(b.CustomerId))
                .ToDictionaryAsync(b => b.CustomerId, b => b.ReceivableBalance, ct);

            var txQuery = dbContext.CustomerTransactions.AsNoTracking()
                .Where(tx => custIds.Contains(tx.CustomerId));

            var txList = await txQuery
                .Select(tx => new { tx.CustomerId, tx.TransactionDateUtc, tx.ReceivableDelta })
                .ToListAsync(ct);

            foreach (var c in customers)
            {
                currentBalances.TryGetValue(c.Id, out var curBal);
                var cTx = txList.Where(x => x.CustomerId == c.Id).ToList();

                decimal periodDebits = 0m;
                decimal periodCredits = 0m;

                foreach (var tx in cTx)
                {
                    var txDate = BusinessTimeZoneResolver.ToBusinessDate(tx.TransactionDateUtc, businessTimeZoneId);
                    var inPeriod = (!request.FromDate.HasValue || txDate >= request.FromDate.Value) &&
                                   (!request.ToDate.HasValue || txDate <= request.ToDate.Value);

                    if (inPeriod)
                    {
                        if (tx.ReceivableDelta > 0m) periodDebits += tx.ReceivableDelta;
                        else if (tx.ReceivableDelta < 0m) periodCredits += Math.Abs(tx.ReceivableDelta);
                    }
                }

                decimal debitsAfterFrom = 0m;
                decimal creditsAfterFrom = 0m;
                if (request.FromDate.HasValue)
                {
                    foreach (var tx in cTx)
                    {
                        var txDate = BusinessTimeZoneResolver.ToBusinessDate(tx.TransactionDateUtc, businessTimeZoneId);
                        if (txDate >= request.FromDate.Value)
                        {
                            if (tx.ReceivableDelta > 0m) debitsAfterFrom += tx.ReceivableDelta;
                            else if (tx.ReceivableDelta < 0m) creditsAfterFrom += Math.Abs(tx.ReceivableDelta);
                        }
                    }
                }

                var openingBal = request.FromDate.HasValue
                    ? RoundMoney(curBal - debitsAfterFrom + creditsAfterFrom)
                    : 0m;

                var netChange = RoundMoney(periodDebits - periodCredits);
                var closingBal = request.FromDate.HasValue
                    ? RoundMoney(openingBal + netChange)
                    : curBal;

                if (request.HasBalanceOnly == true && closingBal == 0m)
                    continue;

                allRows.Add(new PartyBalanceReportRowDto(
                    c.Id,
                    c.Code,
                    c.NameAr,
                    c.NameEn,
                    c.Phone,
                    c.Area.NameAr,
                    c.Area.NameEn,
                    openingBal,
                    RoundMoney(periodDebits),
                    RoundMoney(periodCredits),
                    netChange,
                    closingBal));
            }
        }
        else // Supplier
        {
            var suppQuery = dbContext.Suppliers.AsNoTracking().Include(s => s.Area).AsQueryable();
            if (request.PartyId.HasValue)
                suppQuery = suppQuery.Where(s => s.Id == request.PartyId.Value);
            if (request.AreaId.HasValue)
                suppQuery = suppQuery.Where(s => s.AreaId == request.AreaId.Value);
            if (request.CityId.HasValue)
                suppQuery = suppQuery.Where(s => s.Area.CityId == request.CityId.Value);

            var suppliers = await suppQuery.OrderBy(s => s.Code).ToListAsync(ct);
            var suppIds = suppliers.Select(s => s.Id).ToList();

            var currentBalances = await dbContext.SupplierBalances.AsNoTracking()
                .Where(b => suppIds.Contains(b.SupplierId))
                .ToDictionaryAsync(b => b.SupplierId, b => b.PayableBalance, ct);

            var txQuery = dbContext.SupplierTransactions.AsNoTracking()
                .Where(tx => suppIds.Contains(tx.SupplierId));

            var txList = await txQuery
                .Select(tx => new { tx.SupplierId, tx.TransactionDateUtc, tx.PayableDelta })
                .ToListAsync(ct);

            foreach (var s in suppliers)
            {
                currentBalances.TryGetValue(s.Id, out var curBal);
                var sTx = txList.Where(x => x.SupplierId == s.Id).ToList();

                decimal periodDebits = 0m;
                decimal periodCredits = 0m;

                foreach (var tx in sTx)
                {
                    var txDate = BusinessTimeZoneResolver.ToBusinessDate(tx.TransactionDateUtc, businessTimeZoneId);
                    var inPeriod = (!request.FromDate.HasValue || txDate >= request.FromDate.Value) &&
                                   (!request.ToDate.HasValue || txDate <= request.ToDate.Value);

                    if (inPeriod)
                    {
                        if (tx.PayableDelta > 0m) periodCredits += tx.PayableDelta;
                        else if (tx.PayableDelta < 0m) periodDebits += Math.Abs(tx.PayableDelta);
                    }
                }

                decimal creditsAfterFrom = 0m;
                decimal debitsAfterFrom = 0m;
                if (request.FromDate.HasValue)
                {
                    foreach (var tx in sTx)
                    {
                        var txDate = BusinessTimeZoneResolver.ToBusinessDate(tx.TransactionDateUtc, businessTimeZoneId);
                        if (txDate >= request.FromDate.Value)
                        {
                            if (tx.PayableDelta > 0m) creditsAfterFrom += tx.PayableDelta;
                            else if (tx.PayableDelta < 0m) debitsAfterFrom += Math.Abs(tx.PayableDelta);
                        }
                    }
                }

                var openingBal = request.FromDate.HasValue
                    ? RoundMoney(curBal - creditsAfterFrom + debitsAfterFrom)
                    : 0m;

                var netChange = RoundMoney(periodCredits - periodDebits);
                var closingBal = request.FromDate.HasValue
                    ? RoundMoney(openingBal + netChange)
                    : curBal;

                if (request.HasBalanceOnly == true && closingBal == 0m)
                    continue;

                allRows.Add(new PartyBalanceReportRowDto(
                    s.Id,
                    s.Code,
                    s.NameAr,
                    s.NameEn,
                    s.Phone,
                    s.Area.NameAr,
                    s.Area.NameEn,
                    openingBal,
                    RoundMoney(periodDebits),
                    RoundMoney(periodCredits),
                    netChange,
                    closingBal));
            }
        }

        var summary = new PartyBalanceReportSummaryDto(
            TotalParties: allRows.Count,
            TotalOpeningBalance: RoundMoney(allRows.Sum(r => r.OpeningBalance)),
            TotalPeriodDebits: RoundMoney(allRows.Sum(r => r.PeriodDebits)),
            TotalPeriodCredits: RoundMoney(allRows.Sum(r => r.PeriodCredits)),
            TotalClosingBalance: RoundMoney(allRows.Sum(r => r.ClosingBalance)));

        var sorted = allRows.OrderByDescending(r => r.ClosingBalance).ThenBy(r => r.PartyCode).ToList();
        var pagedRows = sorted.Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize).ToList();

        var pagedResult = new PagedResult<PartyBalanceReportRowDto>(
            pagedRows,
            allRows.Count,
            request.PageNumber,
            request.PageSize);

        return Result<PartyBalanceReportDto>.Success(new PartyBalanceReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportPartyBalancesExcelAsync(
        PartyBalancesReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetPartyBalancesReportCoreAsync(new PartyBalancesReportFilterRequest
        {
            PartyType = request.PartyType,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            PartyId = request.PartyId,
            AreaId = request.AreaId,
            CityId = request.CityId,
            HasBalanceOnly = request.HasBalanceOnly,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var isCust = request.PartyType == PartyType.Customer;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Total Opening Balance", report.Summary.TotalOpeningBalance.ToString("N2")),
            new("Total Debits", report.Summary.TotalPeriodDebits.ToString("N2")),
            new("Total Credits", report.Summary.TotalPeriodCredits.ToString("N2")),
            new("Total Closing Balance", report.Summary.TotalClosingBalance.ToString("N2"))
        };

        var titleAr = isCust ? "كشف أرصدة العملاء وحركاتهم" : "كشف أرصدة الموردين وحركاتهم";
        var titleEn = isCust ? "Customer Balances & Statement Report" : "Supplier Balances & Statement Report";
        var header = await BuildExportHeaderAsync(titleAr, titleEn, request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<PartyBalanceReportRowDto>>
        {
            new("Code", r => r.PartyCode),
            new("Name (Ar)", r => r.PartyNameAr),
            new("Name (En)", r => r.PartyNameEn),
            new("Phone", r => r.Phone ?? "-"),
            new("Area", r => r.AreaNameEn ?? "-"),
            new("Opening Balance", r => r.OpeningBalance),
            new("Period Debits", r => r.PeriodDebits),
            new("Period Credits", r => r.PeriodCredits),
            new("Net Change", r => r.PeriodNetChange),
            new("Closing Balance", r => r.ClosingBalance)
        };

        var file = excelExport.ExportReport(header, isCust ? "Customer_Balances" : "Supplier_Balances", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportPartyBalancesPdfAsync(
        PartyBalancesReportFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetPartyBalancesReportCoreAsync(new PartyBalancesReportFilterRequest
        {
            PartyType = request.PartyType,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            PartyId = request.PartyId,
            AreaId = request.AreaId,
            CityId = request.CityId,
            HasBalanceOnly = request.HasBalanceOnly,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var isCust = request.PartyType == PartyType.Customer;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "الرصيد الافتتاحي" : "Opening Balance", report.Summary.TotalOpeningBalance.ToString("N2")),
            new(isRtl ? "حركات المدين" : "Debits", report.Summary.TotalPeriodDebits.ToString("N2")),
            new(isRtl ? "حركات الدائن" : "Credits", report.Summary.TotalPeriodCredits.ToString("N2")),
            new(isRtl ? "الرصيد الختامي" : "Closing Balance", report.Summary.TotalClosingBalance.ToString("N2"))
        };

        var titleAr = isCust ? "كشف أرصدة العملاء وحركاتهم" : "كشف أرصدة الموردين وحركاتهم";
        var titleEn = isCust ? "Customer Balances & Statement Report" : "Supplier Balances & Statement Report";
        var header = await BuildExportHeaderAsync(titleAr, titleEn, request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<PartyBalanceReportRowDto>>
        {
            new(isRtl ? "الكود" : "Code", r => r.PartyCode),
            new(isRtl ? "الاسم" : "Name", r => isRtl ? r.PartyNameAr : r.PartyNameEn),
            new(isRtl ? "المنطقة" : "Area", r => isRtl ? r.AreaNameAr ?? "-" : r.AreaNameEn ?? "-"),
            new(isRtl ? "افتتاحي" : "Opening", r => r.OpeningBalance.ToString("N2")),
            new(isRtl ? "مدين" : "Debits", r => r.PeriodDebits.ToString("N2")),
            new(isRtl ? "دائن" : "Credits", r => r.PeriodCredits.ToString("N2")),
            new(isRtl ? "صافي الفترة" : "Net Change", r => r.PeriodNetChange.ToString("N2")),
            new(isRtl ? "الختامي" : "Closing", r => r.ClosingBalance.ToString("N2"))
        };

        var file = pdfExport.ExportReport(header, isCust ? "Customer_Balances" : "Supplier_Balances", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 8. Cash & Bank Report

    public async Task<Result<CashAndBankReportDto>> GetCashAndBankReportAsync(
        CashAndBankReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<CashAndBankReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetCashAndBankReportCoreAsync(request, ct);
    }

    private async Task<Result<CashAndBankReportDto>> GetCashAndBankReportCoreAsync(
        CashAndBankReportFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<CashAndBankReportFilterRequest, CashAndBankReportDto>(CashValidator, request);
        if (valErr is not null) return valErr;

        var accountCards = new List<CashAndBankAccountSummaryDto>();
        var treasury = await dbContext.CashTreasuries.AsNoTracking().FirstOrDefaultAsync(ct);
        if (treasury != null && (!request.AccountType.HasValue || request.AccountType.Value == PaymentAccountType.MainCashTreasury))
        {
            accountCards.Add(new CashAndBankAccountSummaryDto(
                treasury.NameAr, treasury.NameEn, PaymentAccountType.MainCashTreasury, null, RoundMoney(treasury.CurrentBalance)));
        }

        var bankAccounts = await dbContext.BankAccounts.AsNoTracking().Where(b => b.IsActive).ToListAsync(ct);
        foreach (var b in bankAccounts)
        {
            if (request.BankAccountId.HasValue && b.Id != request.BankAccountId.Value)
                continue;
            if (request.AccountType.HasValue && request.AccountType.Value != PaymentAccountType.BankAccount)
                continue;

            accountCards.Add(new CashAndBankAccountSummaryDto(
                $"{b.BankNameAr} - {b.AccountNumber}",
                $"{b.BankNameEn} - {b.AccountNumber}",
                PaymentAccountType.BankAccount,
                b.Id,
                RoundMoney(b.CurrentBalance)));
        }

        var baseAccountQuery = dbContext.FinancialTransactions.AsNoTracking();

        if (request.AccountType.HasValue)
            baseAccountQuery = baseAccountQuery.Where(t => t.AccountType == request.AccountType.Value);
        if (request.BankAccountId.HasValue)
            baseAccountQuery = baseAccountQuery.Where(t => t.BankAccountId == request.BankAccountId.Value);

        var txQuery = baseAccountQuery;
        if (request.FromDate.HasValue)
            txQuery = txQuery.Where(t => t.TransactionDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            txQuery = txQuery.Where(t => t.TransactionDate <= request.ToDate.Value);

        var totalCount = await txQuery.CountAsync(ct);

        var periodData = await txQuery.Select(t => new { t.SignedAmount }).ToListAsync(ct);
        var totalInflows = RoundMoney(periodData.Where(x => x.SignedAmount > 0m).Sum(x => x.SignedAmount));
        var totalOutflows = RoundMoney(periodData.Where(x => x.SignedAmount < 0m).Sum(x => Math.Abs(x.SignedAmount)));
        var netMovement = RoundMoney(totalInflows - totalOutflows);

        var netMovementAfterToDate = 0m;
        if (request.ToDate.HasValue)
        {
            netMovementAfterToDate = await baseAccountQuery
                .Where(t => t.TransactionDate > request.ToDate.Value)
                .SumAsync(t => t.SignedAmount, ct);
        }

        var currentTotalClosing = accountCards.Sum(x => x.CurrentBalance);
        var periodClosingBalance = RoundMoney(currentTotalClosing - netMovementAfterToDate);
        var openingBalance = RoundMoney(periodClosingBalance - netMovement);

        var summary = new CashAndBankReportSummaryDto(
            TotalOpeningBalance: openingBalance,
            TotalInflows: totalInflows,
            TotalOutflows: totalOutflows,
            NetMovement: netMovement,
            TotalClosingBalance: periodClosingBalance,
            AccountBalances: accountCards);

        var pagedTx = await txQuery
            .OrderByDescending(t => t.TransactionDate)
            .ThenByDescending(t => t.Id)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(t => new CashAndBankTransactionRowDto(
                t.Id,
                t.TransactionDate,
                t.AccountNameAr,
                t.AccountNameEn,
                t.TransactionType,
                t.Direction,
                t.Amount,
                t.SignedAmount,
                t.BalanceAfter,
                t.ReferenceNumber,
                t.RelatedPartyNameAr,
                t.RelatedPartyNameEn,
                t.Notes))
            .ToListAsync(ct);

        var pagedResult = new PagedResult<CashAndBankTransactionRowDto>(
            pagedTx,
            totalCount,
            request.PageNumber,
            request.PageSize);

        return Result<CashAndBankReportDto>.Success(new CashAndBankReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportCashAndBankExcelAsync(
        CashAndBankReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetCashAndBankReportCoreAsync(new CashAndBankReportFilterRequest
        {
            AccountType = request.AccountType,
            BankAccountId = request.BankAccountId,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Total Inflows", report.Summary.TotalInflows.ToString("N2")),
            new("Total Outflows", report.Summary.TotalOutflows.ToString("N2")),
            new("Net Movement", report.Summary.NetMovement.ToString("N2")),
            new("Closing Balance", report.Summary.TotalClosingBalance.ToString("N2"))
        };

        var header = await BuildExportHeaderAsync("تقرير حركة الخزينة والبنوك", "Cash & Bank Statement Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<CashAndBankTransactionRowDto>>
        {
            new("Date", r => r.TransactionDate.ToString("yyyy-MM-dd")),
            new("Account", r => r.AccountNameEn),
            new("Type", r => r.TransactionType.ToString()),
            new("Direction", r => r.Direction.ToString()),
            new("Amount", r => r.Amount),
            new("Signed Amount", r => r.SignedAmount),
            new("Balance After", r => r.BalanceAfter),
            new("Reference #", r => r.ReferenceNumber),
            new("Related Party", r => r.RelatedPartyNameEn ?? "-"),
            new("Notes", r => r.Notes ?? "-")
        };

        var file = excelExport.ExportReport(header, "Cash_Bank_Statement", report.PagedTransactions.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportCashAndBankPdfAsync(
        CashAndBankReportFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetCashAndBankReportCoreAsync(new CashAndBankReportFilterRequest
        {
            AccountType = request.AccountType,
            BankAccountId = request.BankAccountId,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "إجمالي المقبوضات" : "Inflows", report.Summary.TotalInflows.ToString("N2")),
            new(isRtl ? "إجمالي المدفوعات" : "Outflows", report.Summary.TotalOutflows.ToString("N2")),
            new(isRtl ? "صافي الحركة" : "Net Flow", report.Summary.NetMovement.ToString("N2")),
            new(isRtl ? "الرصيد الختامي" : "Closing Balance", report.Summary.TotalClosingBalance.ToString("N2"))
        };

        var header = await BuildExportHeaderAsync("تقرير حركة الخزينة والبنوك", "Cash & Bank Statement Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<CashAndBankTransactionRowDto>>
        {
            new(isRtl ? "التاريخ" : "Date", r => r.TransactionDate.ToString("yyyy-MM-dd")),
            new(isRtl ? "الحساب" : "Account", r => isRtl ? r.AccountNameAr : r.AccountNameEn),
            new(isRtl ? "الاتجاه" : "Direction", r => r.Direction.ToString()),
            new(isRtl ? "المبلغ" : "Amount", r => r.Amount.ToString("N2")),
            new(isRtl ? "الرصيد بعد" : "Balance After", r => r.BalanceAfter.ToString("N2")),
            new(isRtl ? "المرجع" : "Ref #", r => r.ReferenceNumber),
            new(isRtl ? "الطرف المرتبط" : "Party", r => isRtl ? r.RelatedPartyNameAr ?? "-" : r.RelatedPartyNameEn ?? "-")
        };

        var file = pdfExport.ExportReport(header, "Cash_Bank_Statement", isRtl, report.PagedTransactions.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 9. Expenses Report

    public async Task<Result<ExpensesReportResponseDto>> GetExpensesReportAsync(
        ExpensesReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpensesReportResponseDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetExpensesReportCoreAsync(request, ct);
    }

    private async Task<Result<ExpensesReportResponseDto>> GetExpensesReportCoreAsync(
        ExpensesReportFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<ExpensesReportFilterRequest, ExpensesReportResponseDto>(ExpValidator, request);
        if (valErr is not null) return valErr;

        var canonicalItems = await CanonicalOperatingExpenseQuery.GetApprovedAsync(
            dbContext,
            new CanonicalOperatingExpenseFilter(
                FromDate: request.FromDate,
                ToDate: request.ToDate,
                CategoryId: request.ExpenseCategoryId,
                SourceType: request.SourceType,
                PaymentMethod: request.PaymentMethod,
                AccountType: request.AccountType,
                BankAccountId: request.BankAccountId,
                Classification: request.Classification,
                Search: request.Search,
                SortBy: request.SortBy,
                SortDescending: request.SortDescending),
            ct);

        var totalCount = canonicalItems.Count;
        var totalOperating = RoundMoney(canonicalItems.Sum(x => x.Amount));
        var cashAmount = RoundMoney(canonicalItems.Where(x => x.AccountType == PaymentAccountType.MainCashTreasury).Sum(x => x.Amount));
        var bankAmount = RoundMoney(canonicalItems.Where(x => x.AccountType == PaymentAccountType.BankAccount).Sum(x => x.Amount));
        var otherSourceAmount = RoundMoney(canonicalItems.Where(x => !x.AccountType.HasValue).Sum(x => x.Amount));

        var operatingExpensesCount = canonicalItems.Count(x => x.SourceType == OperatingExpenseSourceType.Expense);
        var expenseVouchersCount = canonicalItems.Count(x => x.SourceType == OperatingExpenseSourceType.ExpenseVoucher);
        var vehicleExpensesCount = canonicalItems.Count(x => x.SourceType == OperatingExpenseSourceType.VehicleExpense);

        var purchaseExpQuery = dbContext.PurchaseInvoiceExpenses.AsNoTracking()
            .Where(pe => pe.PurchaseInvoice.Status == DocumentStatus.Approved && pe.IncludeInInventoryCost);

        if (request.FromDate.HasValue)
            purchaseExpQuery = purchaseExpQuery.Where(pe => pe.PurchaseInvoice.InvoiceDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            purchaseExpQuery = purchaseExpQuery.Where(pe => pe.PurchaseInvoice.InvoiceDate <= request.ToDate.Value);

        var totalPurchaseExp = RoundMoney(await purchaseExpQuery.SumAsync(pe => (decimal?)pe.Amount, ct) ?? 0m);
        var totalAllExpenses = RoundMoney(totalOperating + totalPurchaseExp);

        var breakdown = canonicalItems
            .GroupBy(e => new { e.SourceType, e.CategoryId, e.CategoryNameAr, e.CategoryNameEn })
            .Select(g => new
            {
                g.Key.SourceType,
                g.Key.CategoryId,
                NameAr = g.Key.CategoryNameAr,
                NameEn = g.Key.CategoryNameEn,
                Count = g.Count(),
                Total = g.Sum(x => x.Amount)
            })
            .OrderByDescending(b => b.Total)
            .Select(b => new ExpenseCategorySummaryDto(
                b.CategoryId,
                b.NameAr,
                b.NameEn,
                b.Count,
                RoundMoney(b.Total),
                totalOperating > 0m ? RoundPercentage((b.Total / totalOperating) * 100m) : 0m,
                b.SourceType))
            .ToList();

        var summary = new ExpensesReportSummaryDto(
            TotalCount: totalCount,
            TotalOperatingExpenses: totalOperating,
            TotalPurchaseInventoryExpenses: totalPurchaseExp,
            TotalExpenses: totalAllExpenses,
            CategoryBreakdown: breakdown,
            CashAmount: cashAmount,
            BankAmount: bankAmount,
            OtherSourceAmount: otherSourceAmount,
            OperatingExpensesCount: operatingExpensesCount,
            ExpenseVouchersCount: expenseVouchersCount,
            VehicleExpensesCount: vehicleExpensesCount);

        var pagedExpenses = canonicalItems
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(e => new ExpensesReportRowDto(
                ExpenseId: e.SourceId,
                ExpenseNumber: e.DocumentNumber,
                ExpenseDate: e.ExpenseDate,
                CategoryId: e.CategoryId,
                CategoryNameAr: e.CategoryNameAr,
                CategoryNameEn: e.CategoryNameEn,
                Classification: e.Classification,
                Amount: RoundMoney(e.Amount),
                PaymentMethod: e.PaymentMethod,
                AccountNameAr: e.AccountNameAr,
                AccountNameEn: e.AccountNameEn,
                Beneficiary: e.Beneficiary,
                Notes: e.Notes,
                SourceType: e.SourceType,
                SourceId: e.SourceId,
                AccountType: e.AccountType,
                VehicleId: e.VehicleId,
                VehiclePlateNumber: e.VehiclePlateNumber,
                Status: e.Status))
            .ToList();

        var pagedResult = new PagedResult<ExpensesReportRowDto>(
            pagedExpenses,
            totalCount,
            request.PageNumber,
            request.PageSize);

        return Result<ExpensesReportResponseDto>.Success(new ExpensesReportResponseDto(summary, pagedResult));
    }

    private static ExpensesReportFilterRequest CreateExpensesExportRequest(ExpensesReportFilterRequest request) => new()
    {
        FromDate = request.FromDate,
        ToDate = request.ToDate,
        ExpenseCategoryId = request.ExpenseCategoryId,
        SourceType = request.SourceType,
        PaymentMethod = request.PaymentMethod,
        AccountType = request.AccountType,
        BankAccountId = request.BankAccountId,
        Classification = request.Classification,
        Search = request.Search,
        SortBy = request.SortBy,
        SortDescending = request.SortDescending,
        PageNumber = 1,
        PageSize = 10000
    };

    public async Task<Result<ExportFileResponse>> ExportExpensesExcelAsync(
        ExpensesReportFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetExpensesReportCoreAsync(CreateExpensesExportRequest(request), ct);
        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Operating Expenses", report.Summary.TotalOperatingExpenses.ToString("N2")),
            new("Purchase Inventory Costs (Separate)", report.Summary.TotalPurchaseInventoryExpenses.ToString("N2")),
            new("Combined Total (OpEx + Purchase Inv.)", report.Summary.TotalExpenses.ToString("N2")),
            new("Operating Rows Count", report.Summary.TotalCount.ToString()),
            new("Cash Treasury", report.Summary.CashAmount.ToString("N2")),
            new("Bank Accounts", report.Summary.BankAmount.ToString("N2")),
            new("Vehicle / Custody Source", report.Summary.OtherSourceAmount.ToString("N2"))
        };

        var header = await BuildExportHeaderAsync("تقرير المصروفات والبنود", "Expenses & Cost Breakdown Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<ExpensesReportRowDto>>
        {
            new("Source", r => CanonicalOperatingExpenseQuery.GetSourceTypeLabel(r.SourceType).NameEn),
            new("Document #", r => r.ExpenseNumber),
            new("Date", r => r.ExpenseDate.ToString("yyyy-MM-dd")),
            new("Category", r => r.CategoryNameEn),
            new("Classification", r => r.Classification.ToString()),
            new("Amount", r => r.Amount),
            new("Payment Method", r => r.PaymentMethod?.ToString() ?? "-"),
            new("Account / Source", r => r.AccountNameEn),
            new("Beneficiary", r => r.Beneficiary),
            new("Notes", r => r.Notes ?? "-")
        };

        var file = excelExport.ExportReport(header, "Expenses_Report", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportExpensesPdfAsync(
        ExpensesReportFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetExpensesReportCoreAsync(CreateExpensesExportRequest(request), ct);
        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "المصاريف التشغيلية" : "Operating Expenses", report.Summary.TotalOperatingExpenses.ToString("N2")),
            new(isRtl ? "مصاريف المشتريات (منفصلة)" : "Purchase Inv. Costs (Sep.)", report.Summary.TotalPurchaseInventoryExpenses.ToString("N2")),
            new(isRtl ? "الإجمالي الكلي" : "Combined Total", report.Summary.TotalExpenses.ToString("N2")),
            new(isRtl ? "عدد السندات" : "Rows Count", report.Summary.TotalCount.ToString()),
            new(isRtl ? "الخزينة النقدية" : "Cash Treasury", report.Summary.CashAmount.ToString("N2")),
            new(isRtl ? "الحسابات البنكية" : "Bank Accounts", report.Summary.BankAmount.ToString("N2"))
        };

        var header = await BuildExportHeaderAsync("تقرير المصروفات والبنود", "Expenses & Cost Breakdown Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<ExpensesReportRowDto>>
        {
            new(isRtl ? "المصدر" : "Source", r => isRtl ? CanonicalOperatingExpenseQuery.GetSourceTypeLabel(r.SourceType).NameAr : CanonicalOperatingExpenseQuery.GetSourceTypeLabel(r.SourceType).NameEn),
            new(isRtl ? "رقم المستند" : "Doc #", r => r.ExpenseNumber),
            new(isRtl ? "التاريخ" : "Date", r => r.ExpenseDate.ToString("yyyy-MM-dd")),
            new(isRtl ? "البند" : "Category", r => isRtl ? r.CategoryNameAr : r.CategoryNameEn),
            new(isRtl ? "المبلغ" : "Amount", r => r.Amount.ToString("N2")),
            new(isRtl ? "الطريقة" : "Method", r => r.PaymentMethod?.ToString() ?? "-"),
            new(isRtl ? "الحساب / المصدر" : "Account / Source", r => isRtl ? r.AccountNameAr : r.AccountNameEn),
            new(isRtl ? "المستفيد" : "Beneficiary", r => r.Beneficiary)
        };

        var file = pdfExport.ExportReport(header, "Expenses_Report", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 10. Master Data Summaries

    public async Task<Result<MasterDataSummaryReportDto>> GetMasterDataSummaryAsync(
        MasterDataSummaryFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<MasterDataSummaryReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetMasterDataSummaryCoreAsync(request, ct);
    }

    private async Task<Result<MasterDataSummaryReportDto>> GetMasterDataSummaryCoreAsync(
        MasterDataSummaryFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<MasterDataSummaryFilterRequest, MasterDataSummaryReportDto>(MasterValidator, request);
        if (valErr is not null) return valErr;

        var metricCards = new List<MasterDataSummaryMetricCardDto>();
        var rows = new List<MasterDataSummaryRowDto>();

        switch (request.SummaryType)
        {
            case MasterDataSummaryType.Customer:
            {
                var q = dbContext.Customers.AsNoTracking().Include(c => c.Area).AsQueryable();
                if (request.EntityId.HasValue) q = q.Where(c => c.Id == request.EntityId.Value);
                if (request.AreaId.HasValue) q = q.Where(c => c.AreaId == request.AreaId.Value);
                if (request.CityId.HasValue) q = q.Where(c => c.Area.CityId == request.CityId.Value);
                if (request.IsActive.HasValue) q = q.Where(c => c.IsActive == request.IsActive.Value);

                var list = await q.OrderBy(c => c.Code).ToListAsync(ct);
                var ids = list.Select(c => c.Id).ToList();

                var balances = await dbContext.CustomerBalances.AsNoTracking()
                    .Where(b => ids.Contains(b.CustomerId))
                    .ToDictionaryAsync(b => b.CustomerId, b => b.ReceivableBalance, ct);

                var invoiceCounts = await dbContext.SalesInvoices.AsNoTracking()
                    .Where(i => i.Status == DocumentStatus.Approved && ids.Contains(i.CustomerId))
                    .GroupBy(i => i.CustomerId)
                    .Select(g => new { CustomerId = g.Key, Count = g.Count(), Total = g.Sum(x => x.GrandTotal) })
                    .ToDictionaryAsync(x => x.CustomerId, ct);

                metricCards.Add(new("إجمالي العملاء", "Total Customers", list.Count.ToString()));
                metricCards.Add(new("العملاء النشطون", "Active Customers", list.Count(c => c.IsActive).ToString()));
                metricCards.Add(new("العملاء غير النشطين", "Inactive Customers", list.Count(c => !c.IsActive).ToString()));
                metricCards.Add(new("إجمالي المديونيات", "Total Receivables", RoundMoney(balances.Values.Sum()).ToString("N2")));
                metricCards.Add(new("فواتير المبيعات", "Total Invoiced", RoundMoney(invoiceCounts.Values.Sum(x => x.Total)).ToString("N2")));

                foreach (var c in list)
                {
                    balances.TryGetValue(c.Id, out var b);
                    invoiceCounts.TryGetValue(c.Id, out var inv);

                    rows.Add(new MasterDataSummaryRowDto(
                        c.Id,
                        c.Code,
                        c.NameAr,
                        c.NameEn,
                        c.Phone ?? "-",
                        c.Area.NameEn,
                        $"Credit Limit: {c.CreditLimit:N2}",
                        inv?.Count ?? 0,
                        RoundMoney(b),
                        c.IsActive));
                }
                break;
            }

            case MasterDataSummaryType.Supplier:
            {
                var q = dbContext.Suppliers.AsNoTracking().Include(s => s.Area).AsQueryable();
                if (request.EntityId.HasValue) q = q.Where(s => s.Id == request.EntityId.Value);
                if (request.AreaId.HasValue) q = q.Where(s => s.AreaId == request.AreaId.Value);
                if (request.CityId.HasValue) q = q.Where(s => s.Area.CityId == request.CityId.Value);
                if (request.IsActive.HasValue) q = q.Where(s => s.IsActive == request.IsActive.Value);

                var list = await q.OrderBy(s => s.Code).ToListAsync(ct);
                var ids = list.Select(s => s.Id).ToList();

                var balances = await dbContext.SupplierBalances.AsNoTracking()
                    .Where(b => ids.Contains(b.SupplierId))
                    .ToDictionaryAsync(b => b.SupplierId, b => b.PayableBalance, ct);

                var purchaseCounts = await dbContext.PurchaseInvoices.AsNoTracking()
                    .Where(p => p.Status == DocumentStatus.Approved && ids.Contains(p.SupplierId))
                    .GroupBy(p => p.SupplierId)
                    .Select(g => new { SupplierId = g.Key, Count = g.Count(), Total = g.Sum(x => x.GrandTotal) })
                    .ToDictionaryAsync(x => x.SupplierId, ct);

                metricCards.Add(new("إجمالي الموردين", "Total Suppliers", list.Count.ToString()));
                metricCards.Add(new("الموردون النشطون", "Active Suppliers", list.Count(s => s.IsActive).ToString()));
                metricCards.Add(new("إجمالي المستحقات للموردين", "Total Payables", RoundMoney(balances.Values.Sum()).ToString("N2")));
                metricCards.Add(new("فواتير المشتريات", "Total Purchased", RoundMoney(purchaseCounts.Values.Sum(x => x.Total)).ToString("N2")));

                foreach (var s in list)
                {
                    balances.TryGetValue(s.Id, out var b);
                    purchaseCounts.TryGetValue(s.Id, out var pur);

                    rows.Add(new MasterDataSummaryRowDto(
                        s.Id,
                        s.Code,
                        s.NameAr,
                        s.NameEn,
                        s.Phone ?? "-",
                        s.Area.NameEn,
                        s.Email ?? "-",
                        pur?.Count ?? 0,
                        RoundMoney(b),
                        s.IsActive));
                }
                break;
            }

            case MasterDataSummaryType.Representative:
            {
                var q = dbContext.SalesRepresentatives.AsNoTracking().Include(r => r.DedicatedWarehouse).AsQueryable();
                if (request.EntityId.HasValue) q = q.Where(r => r.Id == request.EntityId.Value);
                if (request.IsActive.HasValue) q = q.Where(r => r.IsActive == request.IsActive.Value);

                var list = await q.OrderBy(r => r.Code).ToListAsync(ct);
                var ids = list.Select(r => r.Id).ToList();

                var sales = await dbContext.SalesInvoices.AsNoTracking()
                    .Where(i => i.Status == DocumentStatus.Approved && i.SalesRepresentativeId.HasValue && ids.Contains(i.SalesRepresentativeId.Value))
                    .GroupBy(i => i.SalesRepresentativeId!.Value)
                    .Select(g => new { RepId = g.Key, Total = g.Sum(x => x.GrandTotal), Invoices = g.Count() })
                    .ToDictionaryAsync(x => x.RepId, ct);

                metricCards.Add(new("إجمالي المناديب", "Total Representatives", list.Count.ToString()));
                metricCards.Add(new("المناديب النشطون", "Active Representatives", list.Count(r => r.IsActive).ToString()));
                metricCards.Add(new("إجمالي مبيعات المناديب", "Total Rep Sales", RoundMoney(sales.Values.Sum(x => x.Total)).ToString("N2")));
                metricCards.Add(new("إجمالي فواتير المناديب", "Total Invoices", sales.Values.Sum(x => x.Invoices).ToString()));

                foreach (var r in list)
                {
                    sales.TryGetValue(r.Id, out var s);

                    rows.Add(new MasterDataSummaryRowDto(
                        r.Id,
                        r.Code,
                        r.NameAr,
                        r.NameEn,
                        r.Phone ?? "-",
                        r.DedicatedWarehouse?.NameEn ?? "No Van Assigned",
                        $"Invoices: {s?.Invoices ?? 0}",
                        s?.Invoices ?? 0,
                        RoundMoney(s?.Total ?? 0m),
                        r.IsActive));
                }
                break;
            }

            case MasterDataSummaryType.Product:
            {
                var q = dbContext.Products.AsNoTracking().Include(p => p.Category).Include(p => p.BaseUnit).AsQueryable();
                if (request.EntityId.HasValue) q = q.Where(p => p.Id == request.EntityId.Value);
                if (request.IsActive.HasValue) q = q.Where(p => p.IsActive == request.IsActive.Value);

                var list = await q.OrderBy(p => p.Code).ToListAsync(ct);
                var ids = list.Select(p => p.Id).ToList();

                var stocks = await dbContext.StockBalances.AsNoTracking()
                    .Where(b => ids.Contains(b.ProductId))
                    .GroupBy(b => b.ProductId)
                    .Select(g => new { ProductId = g.Key, Available = g.Where(x => x.StockStatus == StockStatus.Available).Sum(x => x.QuantityOnHand) })
                    .ToDictionaryAsync(x => x.ProductId, ct);

                var costs = await dbContext.ProductCosts.AsNoTracking()
                    .Where(c => ids.Contains(c.ProductId))
                    .ToDictionaryAsync(x => x.ProductId, x => x.AverageCost, ct);

                decimal totalVal = 0m;
                foreach (var p in list)
                {
                    stocks.TryGetValue(p.Id, out var st);
                    costs.TryGetValue(p.Id, out var co);
                    totalVal += (st?.Available ?? 0m) * co;
                }

                metricCards.Add(new("إجمالي الأصناف", "Total Products", list.Count.ToString()));
                metricCards.Add(new("الأصناف النشطة", "Active Products", list.Count(p => p.IsActive).ToString()));
                metricCards.Add(new("إجمالي رصيد المخزون", "Total Stock Units", QuantityFormatting.Format(RoundMoney(stocks.Values.Sum(x => x.Available)))));
                metricCards.Add(new("قيمة المخزون الإجمالية", "Total Inventory Value", RoundMoney(totalVal).ToString("N2")));

                foreach (var p in list)
                {
                    stocks.TryGetValue(p.Id, out var st);
                    costs.TryGetValue(p.Id, out var co);
                    var qty = st?.Available ?? 0m;
                    var cost = co;

                    rows.Add(new MasterDataSummaryRowDto(
                        p.Id,
                        p.Code,
                        p.NameAr,
                        p.NameEn,
                        p.Category.NameEn,
                        p.BaseUnit.NameEn,
                        $"Price: {p.DefaultSellingPrice:N2}",
                        RoundMoney(qty),
                        RoundMoney(qty * cost),
                        p.IsActive));
                }
                break;
            }

            case MasterDataSummaryType.Warehouse:
            {
                var q = dbContext.Warehouses.AsNoTracking().Include(w => w.SalesRepresentative).AsQueryable();
                if (request.EntityId.HasValue) q = q.Where(w => w.Id == request.EntityId.Value);
                if (request.IsActive.HasValue) q = q.Where(w => w.IsActive == request.IsActive.Value);

                var list = await q.OrderBy(w => w.Code).ToListAsync(ct);
                var ids = list.Select(w => w.Id).ToList();

                var warehouseStockStats = await dbContext.WarehouseProductCosts.AsNoTracking()
                    .Where(c => ids.Contains(c.WarehouseId))
                    .GroupBy(c => c.WarehouseId)
                    .Select(g => new { WarehouseId = g.Key, ItemCount = g.Count(), TotalValue = g.Sum(x => x.TotalQuantityOnHand * x.AverageCost) })
                    .ToDictionaryAsync(x => x.WarehouseId, ct);

                metricCards.Add(new("إجمالي المستودعات", "Total Warehouses", list.Count.ToString()));
                metricCards.Add(new("المستودعات الرئيسية", "Main Warehouses", list.Count(w => w.Type == WarehouseType.Main).ToString()));
                metricCards.Add(new("سيارات المناديب", "Mobile Vans", list.Count(w => w.Type == WarehouseType.SubWarehouse).ToString()));
                metricCards.Add(new("قيمة البضاعة الكلية", "Total Stored Value", RoundMoney(warehouseStockStats.Values.Sum(x => x.TotalValue)).ToString("N2")));

                foreach (var w in list)
                {
                    warehouseStockStats.TryGetValue(w.Id, out var ws);

                    rows.Add(new MasterDataSummaryRowDto(
                        w.Id,
                        w.Code,
                        w.NameAr,
                        w.NameEn,
                        w.Type == WarehouseType.Main ? "Main Central Warehouse" : "Mobile Distribution Van",
                        w.SalesRepresentative != null ? w.SalesRepresentative.NameEn : "Central",
                        $"Items: {ws?.ItemCount ?? 0}",
                        ws?.ItemCount ?? 0,
                        RoundMoney(ws?.TotalValue ?? 0m),
                        w.IsActive));
                }
                break;
            }
        }

        var pagedRows = rows.Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize).ToList();
        var pagedResult = new PagedResult<MasterDataSummaryRowDto>(pagedRows, rows.Count, request.PageNumber, request.PageSize);

        return Result<MasterDataSummaryReportDto>.Success(new MasterDataSummaryReportDto(request.SummaryType, metricCards, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportMasterDataSummaryExcelAsync(
        MasterDataSummaryFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetMasterDataSummaryCoreAsync(new MasterDataSummaryFilterRequest
        {
            SummaryType = request.SummaryType,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            EntityId = request.EntityId,
            RepresentativeId = request.RepresentativeId,
            AreaId = request.AreaId,
            CityId = request.CityId,
            IsActive = request.IsActive,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = report.MetricCards.Select(m => new ReportSummaryCard(m.LabelEn, m.Value)).ToList();
        var typeName = request.SummaryType.ToString();

        var header = await BuildExportHeaderAsync($"ملخص البيانات الأساسية - {typeName}", $"Master Data Summary - {typeName}", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<MasterDataSummaryRowDto>>
        {
            new("Code", r => r.Code),
            new("Name (Ar)", r => r.NameAr),
            new("Name (En)", r => r.NameEn),
            new("Detail 1", r => r.Detail1),
            new("Detail 2", r => r.Detail2),
            new("Detail 3", r => r.Detail3),
            new("Metric 1", r => r.MetricValue1),
            new("Metric 2", r => r.MetricValue2),
            new("Active", r => r.IsActive ? "Yes" : "No")
        };

        var file = excelExport.ExportReport(header, $"Master_Summary_{typeName}", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportMasterDataSummaryPdfAsync(
        MasterDataSummaryFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetMasterDataSummaryCoreAsync(new MasterDataSummaryFilterRequest
        {
            SummaryType = request.SummaryType,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            EntityId = request.EntityId,
            RepresentativeId = request.RepresentativeId,
            AreaId = request.AreaId,
            CityId = request.CityId,
            IsActive = request.IsActive,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = report.MetricCards.Select(m => new ReportSummaryCard(isRtl ? m.LabelAr : m.LabelEn, m.Value)).ToList();
        var typeName = request.SummaryType.ToString();

        var header = await BuildExportHeaderAsync($"ملخص البيانات الأساسية - {typeName}", $"Master Data Summary - {typeName}", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<MasterDataSummaryRowDto>>
        {
            new(isRtl ? "الكود" : "Code", r => r.Code),
            new(isRtl ? "الاسم" : "Name", r => isRtl ? r.NameAr : r.NameEn),
            new(isRtl ? "بيان 1" : "Detail 1", r => r.Detail1),
            new(isRtl ? "بيان 2" : "Detail 2", r => r.Detail2),
            new(isRtl ? "المؤشر 1" : "Count", r => QuantityFormatting.Format(r.MetricValue1)),
            new(isRtl ? "المؤشر 2" : "Value", r => r.MetricValue2.ToString("N2")),
            new(isRtl ? "الحالة" : "Active", r => r.IsActive ? (isRtl ? "نشط" : "Yes") : (isRtl ? "معطل" : "No"))
        };

        var file = pdfExport.ExportReport(header, $"Master_Summary_{typeName}", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 11. Non-Selling Products Report

    public async Task<Result<NonSellingProductsReportDto>> GetNonSellingProductsAsync(
        NonSellingProductsFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<NonSellingProductsReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetNonSellingProductsCoreAsync(request, ct);
    }

    private async Task<Result<NonSellingProductsReportDto>> GetNonSellingProductsCoreAsync(
        NonSellingProductsFilterRequest request, CancellationToken ct)
    {
        var valErr = Validate<NonSellingProductsFilterRequest, NonSellingProductsReportDto>(NonSellingValidator, request);
        if (valErr is not null) return valErr;

        var productQuery = dbContext.Products.AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.BaseUnit)
            .AsQueryable();

        if (request.CategoryId.HasValue)
            productQuery = productQuery.Where(p => p.CategoryId == request.CategoryId.Value);
        if (request.IsActive.HasValue)
            productQuery = productQuery.Where(p => p.IsActive == request.IsActive.Value);

        var allProducts = await productQuery.ToListAsync(ct);

        // Stock balances by product
        var stockQuery = dbContext.StockBalances.AsNoTracking().AsQueryable();
        if (request.WarehouseId.HasValue)
            stockQuery = stockQuery.Where(sb => sb.WarehouseId == request.WarehouseId.Value);

        var stockByProduct = await stockQuery
            .GroupBy(sb => sb.ProductId)
            .Select(g => new { ProductId = g.Key, Stock = g.Sum(x => x.QuantityOnHand) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Stock, ct);

        // All-time approved sales lines to determine last sale date & price
        var lastSaleQuery = dbContext.SalesInvoiceLines.AsNoTracking()
            .Include(l => l.SalesInvoice)
            .Where(l => l.SalesInvoice.Status == DocumentStatus.Approved);

        if (request.WarehouseId.HasValue)
            lastSaleQuery = lastSaleQuery.Where(l => l.SalesInvoice.WarehouseId == request.WarehouseId.Value);

        var allSalesLines = await lastSaleQuery
            .Select(l => new
            {
                l.ProductId,
                l.SalesInvoice.InvoiceDate,
                l.UnitPrice,
                LineId = l.Id
            })
            .ToListAsync(ct);

        var lastSaleByProduct = allSalesLines
            .GroupBy(l => l.ProductId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.InvoiceDate).ThenByDescending(x => x.LineId).First());

        // For period filtering in Mode 1 (NotSoldDuringPeriod)
        var periodLineQuery = dbContext.SalesInvoiceLines.AsNoTracking()
            .Include(l => l.SalesInvoice)
            .Where(l => l.SalesInvoice.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            periodLineQuery = periodLineQuery.Where(l => l.SalesInvoice.InvoiceDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            periodLineQuery = periodLineQuery.Where(l => l.SalesInvoice.InvoiceDate <= request.ToDate.Value);
        if (request.WarehouseId.HasValue)
            periodLineQuery = periodLineQuery.Where(l => l.SalesInvoice.WarehouseId == request.WarehouseId.Value);

        var periodSales = await periodLineQuery
            .GroupBy(l => l.ProductId)
            .Select(g => new { ProductId = g.Key, Qty = g.Sum(x => x.BaseQuantity) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Qty, ct);

        var periodReturnLineQuery = dbContext.SalesReturnLines.AsNoTracking()
            .Include(rl => rl.SalesReturn)
            .Where(rl => rl.SalesReturn.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            periodReturnLineQuery = periodReturnLineQuery.Where(rl => rl.SalesReturn.ReturnDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            periodReturnLineQuery = periodReturnLineQuery.Where(rl => rl.SalesReturn.ReturnDate <= request.ToDate.Value);
        if (request.WarehouseId.HasValue)
            periodReturnLineQuery = periodReturnLineQuery.Where(rl => rl.SalesReturn.WarehouseId == request.WarehouseId.Value);

        var periodReturns = await periodReturnLineQuery
            .GroupBy(rl => rl.ProductId)
            .Select(g => new { ProductId = g.Key, Qty = g.Sum(x => x.BaseQuantity) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Qty, ct);

        var qualifyingRows = new List<NonSellingProductRowDto>();

        foreach (var p in allProducts)
        {
            if (request.ReportType == NonSellingReportType.NeverSold)
            {
                if (lastSaleByProduct.ContainsKey(p.Id))
                    continue;
            }
            else
            {
                var grossSold = periodSales.TryGetValue(p.Id, out var gq) ? gq : 0m;
                var returned = periodReturns.TryGetValue(p.Id, out var rq) ? rq : 0m;
                var netSold = grossSold - returned;
                if (netSold > 0m)
                    continue;
            }

            var currentStock = stockByProduct.TryGetValue(p.Id, out var cs) ? RoundMoney(cs) : 0m;
            lastSaleByProduct.TryGetValue(p.Id, out var ls);
            var lastSaleDate = ls?.InvoiceDate;
            var lastSalePrice = ls != null ? (decimal?)RoundMoney(ls.UnitPrice) : null;

            qualifyingRows.Add(new NonSellingProductRowDto(
                p.Id,
                p.Code,
                p.NameAr,
                p.NameEn,
                p.Category.NameAr,
                p.Category.NameEn,
                p.BaseUnit.NameAr,
                p.BaseUnit.NameEn,
                currentStock,
                lastSaleDate,
                lastSalePrice));
        }

        var sortedRows = qualifyingRows
            .OrderByDescending(r => r.CurrentStock)
            .ThenBy(r => r.ProductCode)
            .ToList();

        var summary = new NonSellingProductsSummaryDto(
            TotalNonSellingProducts: sortedRows.Count,
            TotalCurrentStock: RoundMoney(sortedRows.Sum(r => r.CurrentStock)));

        var pagedRows = sortedRows
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToList();

        var pagedResult = new PagedResult<NonSellingProductRowDto>(
            pagedRows,
            sortedRows.Count,
            request.PageNumber,
            request.PageSize);

        return Result<NonSellingProductsReportDto>.Success(new NonSellingProductsReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportNonSellingProductsExcelAsync(
        NonSellingProductsFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetNonSellingProductsCoreAsync(new NonSellingProductsFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            CategoryId = request.CategoryId,
            WarehouseId = request.WarehouseId,
            IsActive = request.IsActive,
            ReportType = request.ReportType,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Total Non-Selling Products", report.Summary.TotalNonSellingProducts.ToString()),
            new("Total Stagnant Stock", QuantityFormatting.Format(report.Summary.TotalCurrentStock))
        };

        var modeTitleAr = request.ReportType == NonSellingReportType.NeverSold ? "الأصناف التي لم تُبَع نهائياً" : "الأصناف غير المباعة خلال الفترة";
        var modeTitleEn = request.ReportType == NonSellingReportType.NeverSold ? "Never Sold Products" : "Products Not Sold During Period";

        var header = await BuildExportHeaderAsync($"تقرير {modeTitleAr}", $"{modeTitleEn} Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<NonSellingProductRowDto>>
        {
            new("Code", r => r.ProductCode),
            new("Product Name (Ar)", r => r.ProductNameAr),
            new("Product Name (En)", r => r.ProductNameEn),
            new("Category", r => r.CategoryNameEn),
            new("Unit", r => r.BaseUnitNameEn),
            new("Current Stock", r => r.CurrentStock),
            new("Last Sale Date", r => r.LastSaleDate.HasValue ? r.LastSaleDate.Value.ToString("yyyy-MM-dd") : "-"),
            new("Last Sale Price", r => r.LastSalePrice.HasValue ? r.LastSalePrice.Value.ToString("N2") : "-")
        };

        var file = excelExport.ExportReport(header, "Non_Selling_Products", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportNonSellingProductsPdfAsync(
        NonSellingProductsFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetNonSellingProductsCoreAsync(new NonSellingProductsFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            CategoryId = request.CategoryId,
            WarehouseId = request.WarehouseId,
            IsActive = request.IsActive,
            ReportType = request.ReportType,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "إجمالي الأصناف غير المباعة" : "Total Non-Selling Products", report.Summary.TotalNonSellingProducts.ToString()),
            new(isRtl ? "إجمالي المخزون الراكد" : "Total Stagnant Stock", QuantityFormatting.Format(report.Summary.TotalCurrentStock))
        };

        var modeTitleAr = request.ReportType == NonSellingReportType.NeverSold ? "الأصناف التي لم تُبَع نهائياً" : "الأصناف غير المباعة خلال الفترة";
        var modeTitleEn = request.ReportType == NonSellingReportType.NeverSold ? "Never Sold Products" : "Products Not Sold During Period";

        var header = await BuildExportHeaderAsync($"تقرير {modeTitleAr}", $"{modeTitleEn} Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<NonSellingProductRowDto>>
        {
            new(isRtl ? "الكود" : "Code", r => r.ProductCode),
            new(isRtl ? "المنتج" : "Product", r => isRtl ? r.ProductNameAr : r.ProductNameEn),
            new(isRtl ? "التصنيف" : "Category", r => isRtl ? (r.CategoryNameAr ?? "-") : (r.CategoryNameEn ?? "-")),
            new(isRtl ? "الوحدة" : "Unit", r => isRtl ? (r.BaseUnitNameAr ?? "-") : (r.BaseUnitNameEn ?? "-")),
            new(isRtl ? "الرصيد الحالي" : "Current Stock", r => QuantityFormatting.Format(r.CurrentStock)),
            new(isRtl ? "تاريخ آخر بيع" : "Last Sale Date", r => r.LastSaleDate.HasValue ? r.LastSaleDate.Value.ToString("yyyy-MM-dd") : "-"),
            new(isRtl ? "سعر آخر بيع" : "Last Sale Price", r => r.LastSalePrice.HasValue ? r.LastSalePrice.Value.ToString("N2") : "-")
        };

        var file = pdfExport.ExportReport(header, "Non_Selling_Products", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 12. Vehicle Performance Report

    private static (string NameAr, string NameEn) GetVehicleCategoryName(VehicleExpenseCategoryType category) =>
        category switch
        {
            VehicleExpenseCategoryType.Fuel => ("وقود", "Fuel"),
            VehicleExpenseCategoryType.OilsAndFilters => ("زيوت وفلاتر", "Oils & Filters"),
            VehicleExpenseCategoryType.MaintenanceAndRepairs => ("صيانة وإصلاحات", "Maintenance & Repairs"),
            VehicleExpenseCategoryType.Tires => ("إطارات", "Tires"),
            VehicleExpenseCategoryType.WashingAndCleaning => ("غسيل وتنظيف", "Washing & Cleaning"),
            VehicleExpenseCategoryType.LicensingAndInsurance => ("تراخيص وتأمين", "Licensing & Insurance"),
            VehicleExpenseCategoryType.TrafficFines => ("مخالفات مرورية", "Traffic Fines"),
            VehicleExpenseCategoryType.Other => ("أخرى", "Other"),
            _ => (category.ToString(), category.ToString())
        };

    public async Task<Result<VehiclePerformanceReportDto>> GetVehiclePerformanceAsync(
        VehiclePerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<VehiclePerformanceReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetVehiclePerformanceCoreAsync(request, ct);
    }

    private async Task<Result<VehiclePerformanceReportDto>> GetVehiclePerformanceCoreAsync(
        VehiclePerformanceFilterRequest request, CancellationToken ct)
    {
        var validation = Validate<VehiclePerformanceFilterRequest, VehiclePerformanceReportDto>(VehicleValidator, request);
        if (validation is not null) return validation;

        var vehicle = await dbContext.Vehicles
            .AsNoTracking()
            .Include(v => v.CurrentAssignment)
                .ThenInclude(a => a!.SalesRepresentative)
            .Include(v => v.CurrentAssignment)
                .ThenInclude(a => a!.Employee)
            .FirstOrDefaultAsync(v => v.Id == request.VehicleId, ct);

        if (vehicle is null)
        {
            return Result<VehiclePerformanceReportDto>.Failure(
                "NotFound", $"Vehicle with ID {request.VehicleId} was not found.", ErrorType.NotFound);
        }

        // Responsible person(s) during period
        var assignmentsQuery = dbContext.VehicleAssignments
            .AsNoTracking()
            .Include(a => a.SalesRepresentative)
            .Include(a => a.Employee)
            .Where(a => a.VehicleId == request.VehicleId);

        if (request.FromDate.HasValue)
            assignmentsQuery = assignmentsQuery.Where(a => !a.AssignmentEndDate.HasValue || a.AssignmentEndDate.Value >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            assignmentsQuery = assignmentsQuery.Where(a => a.AssignmentStartDate <= request.ToDate.Value);

        var periodAssignments = await assignmentsQuery
            .OrderBy(a => a.AssignmentStartDate)
            .ToListAsync(ct);

        // Current responsible person details
        string? currentRepNameAr = null;
        string? currentRepNameEn = null;
        string? currentRepCode = null;
        ResponsiblePersonType? currentRepType = null;

        if (vehicle.CurrentAssignment is not null)
        {
            currentRepType = vehicle.CurrentAssignment.ResponsiblePersonType;
            if (currentRepType == ResponsiblePersonType.SalesRepresentative && vehicle.CurrentAssignment.SalesRepresentative is not null)
            {
                currentRepCode = vehicle.CurrentAssignment.SalesRepresentative.Code;
                currentRepNameAr = vehicle.CurrentAssignment.SalesRepresentative.NameAr;
                currentRepNameEn = vehicle.CurrentAssignment.SalesRepresentative.NameEn;
            }
            else if (currentRepType == ResponsiblePersonType.Employee && vehicle.CurrentAssignment.Employee is not null)
            {
                currentRepCode = vehicle.CurrentAssignment.Employee.Code;
                currentRepNameAr = vehicle.CurrentAssignment.Employee.NameAr;
                currentRepNameEn = vehicle.CurrentAssignment.Employee.NameEn;
            }
        }
        else
        {
            var activeAssignment = periodAssignments.FirstOrDefault(a => a.IsActive);
            if (activeAssignment is not null)
            {
                currentRepType = activeAssignment.ResponsiblePersonType;
                if (currentRepType == ResponsiblePersonType.SalesRepresentative && activeAssignment.SalesRepresentative is not null)
                {
                    currentRepCode = activeAssignment.SalesRepresentative.Code;
                    currentRepNameAr = activeAssignment.SalesRepresentative.NameAr;
                    currentRepNameEn = activeAssignment.SalesRepresentative.NameEn;
                }
                else if (currentRepType == ResponsiblePersonType.Employee && activeAssignment.Employee is not null)
                {
                    currentRepCode = activeAssignment.Employee.Code;
                    currentRepNameAr = activeAssignment.Employee.NameAr;
                    currentRepNameEn = activeAssignment.Employee.NameEn;
                }
            }
        }

        var responsiblePersonsDuringPeriod = periodAssignments.Select(a =>
        {
            var isCurrent = a.IsActive || (vehicle.CurrentAssignmentId.HasValue && a.Id == vehicle.CurrentAssignmentId.Value);
            var code = a.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
                ? a.SalesRepresentative?.Code ?? string.Empty
                : a.Employee?.Code ?? string.Empty;
            var nameAr = a.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
                ? a.SalesRepresentative?.NameAr ?? string.Empty
                : a.Employee?.NameAr ?? string.Empty;
            var nameEn = a.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative
                ? a.SalesRepresentative?.NameEn ?? string.Empty
                : a.Employee?.NameEn ?? string.Empty;

            return new VehicleResponsiblePersonPeriodDto(
                a.Id,
                code,
                nameAr,
                nameEn,
                a.ResponsiblePersonType,
                a.AssignmentStartDate,
                a.AssignmentEndDate,
                isCurrent);
        }).ToList();

        var hasMultipleResponsible = periodAssignments
            .Select(a => (a.ResponsiblePersonType, a.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative ? a.SalesRepresentativeId : a.EmployeeId))
            .Distinct()
            .Count() > 1;

        // Query Approved expenses only
        var baseExpQuery = dbContext.VehicleExpenses
            .AsNoTracking()
            .Where(e => e.VehicleId == request.VehicleId && e.Status == DocumentStatus.Approved);

        if (request.FromDate.HasValue)
            baseExpQuery = baseExpQuery.Where(e => e.ExpenseDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            baseExpQuery = baseExpQuery.Where(e => e.ExpenseDate <= request.ToDate.Value);

        var filteredExpQuery = baseExpQuery;
        if (request.ExpenseType.HasValue)
            filteredExpQuery = filteredExpQuery.Where(e => e.CategoryType == request.ExpenseType.Value);

        // Category summaries
        var categoryStats = await filteredExpQuery
            .GroupBy(e => e.CategoryType)
            .Select(g => new
            {
                CategoryType = g.Key,
                TotalAmount = g.Sum(e => e.Amount),
                Count = g.Count()
            })
            .ToListAsync(ct);

        var totalExpenses = RoundMoney(categoryStats.Sum(c => c.TotalAmount));
        var totalExpenseCount = categoryStats.Sum(c => c.Count);

        var categorySummaries = new List<VehicleCategoryExpenseSummaryDto>();
        if (request.ExpenseType.HasValue)
        {
            var cat = request.ExpenseType.Value;
            var (cAr, cEn) = GetVehicleCategoryName(cat);
            var stat = categoryStats.FirstOrDefault(s => s.CategoryType == cat);
            var amount = stat is not null ? RoundMoney(stat.TotalAmount) : 0m;
            var count = stat?.Count ?? 0;
            var pct = totalExpenses > 0 ? 100m : 0m;
            categorySummaries.Add(new VehicleCategoryExpenseSummaryDto(cat, cAr, cEn, amount, count, pct));
        }
        else
        {
            foreach (var cat in Enum.GetValues<VehicleExpenseCategoryType>())
            {
                var (cAr, cEn) = GetVehicleCategoryName(cat);
                var stat = categoryStats.FirstOrDefault(s => s.CategoryType == cat);
                var amount = stat is not null ? RoundMoney(stat.TotalAmount) : 0m;
                var count = stat?.Count ?? 0;
                var pct = totalExpenses > 0 ? RoundPercentage(amount / totalExpenses * 100m) : 0m;
                categorySummaries.Add(new VehicleCategoryExpenseSummaryDto(cat, cAr, cEn, amount, count, pct));
            }
        }

        // Pagination of detailed rows
        var totalRows = await filteredExpQuery.CountAsync(ct);

        var pagedExpenses = await filteredExpQuery
            .OrderByDescending(e => e.ExpenseDate)
            .ThenByDescending(e => e.Id)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(ct);

        // Resolve Responsible Persons in batch to avoid N+1
        var repIds = pagedExpenses
            .Where(e => e.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative)
            .Select(e => e.ResponsiblePersonId)
            .Distinct()
            .ToList();

        var empIds = pagedExpenses
            .Where(e => e.ResponsiblePersonType == ResponsiblePersonType.Employee)
            .Select(e => e.ResponsiblePersonId)
            .Distinct()
            .ToList();

        var repDict = repIds.Count > 0
            ? await dbContext.SalesRepresentatives
                .AsNoTracking()
                .Where(r => repIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => (r.Code, r.NameAr, r.NameEn), ct)
            : new();

        var empDict = empIds.Count > 0
            ? await dbContext.Employees
                .AsNoTracking()
                .Where(e => empIds.Contains(e.Id))
                .ToDictionaryAsync(e => e.Id, e => (e.Code, e.NameAr, e.NameEn), ct)
            : new();

        var rows = pagedExpenses.Select(e =>
        {
            var (cAr, cEn) = GetVehicleCategoryName(e.CategoryType);
            string code = string.Empty;
            string nameAr = string.Empty;
            string nameEn = string.Empty;

            if (e.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative &&
                repDict.TryGetValue(e.ResponsiblePersonId, out var rep))
            {
                code = rep.Code;
                nameAr = rep.NameAr;
                nameEn = rep.NameEn;
            }
            else if (e.ResponsiblePersonType == ResponsiblePersonType.Employee &&
                     empDict.TryGetValue(e.ResponsiblePersonId, out var emp))
            {
                code = emp.Code;
                nameAr = emp.NameAr;
                nameEn = emp.NameEn;
            }

            return new VehicleExpenseDetailRowDto(
                e.Id,
                e.ExpenseNumber,
                e.ExpenseDate,
                e.CategoryType,
                cAr,
                cEn,
                e.Description,
                code,
                nameAr,
                nameEn,
                e.ResponsiblePersonType,
                RoundMoney(e.Amount),
                e.OdometerReading,
                e.FuelLiters,
                e.PricePerLiter,
                e.ReceiptNumber,
                e.SupplierName);
        }).ToList();

        var summary = new VehiclePerformanceSummaryDto(
            vehicle.Id,
            vehicle.PlateNumber,
            vehicle.Make,
            vehicle.Model,
            vehicle.ManufacturingYear,
            vehicle.CurrentOdometerReading,
            vehicle.Status.ToString(),
            currentRepNameAr,
            currentRepNameEn,
            currentRepCode,
            currentRepType,
            hasMultipleResponsible,
            responsiblePersonsDuringPeriod,
            totalExpenses,
            totalExpenseCount,
            categorySummaries);

        var pagedResult = new PagedResult<VehicleExpenseDetailRowDto>(
            rows, totalRows, request.PageNumber, request.PageSize);

        return Result<VehiclePerformanceReportDto>.Success(
            new VehiclePerformanceReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportVehiclePerformanceExcelAsync(
        VehiclePerformanceFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetVehiclePerformanceCoreAsync(new VehiclePerformanceFilterRequest
        {
            VehicleId = request.VehicleId,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            ExpenseType = request.ExpenseType,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new("Vehicle", $"{report.Summary.PlateNumber} ({report.Summary.Make} {report.Summary.Model})"),
            new("Current Responsible", report.Summary.CurrentResponsiblePersonNameEn ?? "-"),
            new("Total Expenses", report.Summary.TotalExpenses.ToString("N2")),
            new("Total Expense Count", report.Summary.TotalExpenseCount.ToString())
        };

        var header = await BuildExportHeaderAsync("تقرير أداء السيارة", "Vehicle Performance Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<VehicleExpenseDetailRowDto>>
        {
            new("Date", r => r.ExpenseDate.ToString("yyyy-MM-dd")),
            new("Expense #", r => r.ExpenseNumber),
            new("Category", r => r.CategoryNameEn),
            new("Description", r => r.Description),
            new("Responsible Person", r => $"{r.ResponsiblePersonCode} - {r.ResponsiblePersonNameEn}"),
            new("Amount", r => r.Amount),
            new("Odometer", r => r.OdometerReading),
            new("Fuel Liters", r => r.FuelLiters.HasValue ? r.FuelLiters.Value.ToString("N2") : "-"),
            new("Price/Liter", r => r.PricePerLiter.HasValue ? r.PricePerLiter.Value.ToString("N2") : "-"),
            new("Receipt #", r => r.ReceiptNumber ?? "-"),
            new("Supplier", r => r.SupplierName ?? "-")
        };

        var file = excelExport.ExportReport(header, "Vehicle_Performance", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportVehiclePerformancePdfAsync(
        VehiclePerformanceFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetVehiclePerformanceCoreAsync(new VehiclePerformanceFilterRequest
        {
            VehicleId = request.VehicleId,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            ExpenseType = request.ExpenseType,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "السيارة" : "Vehicle", $"{report.Summary.PlateNumber} ({report.Summary.Make} {report.Summary.Model})"),
            new(isRtl ? "المسؤول الحالي" : "Current Responsible", isRtl ? (report.Summary.CurrentResponsiblePersonNameAr ?? "-") : (report.Summary.CurrentResponsiblePersonNameEn ?? "-")),
            new(isRtl ? "إجمالي المصروفات" : "Total Expenses", report.Summary.TotalExpenses.ToString("N2")),
            new(isRtl ? "عدد المصروفات" : "Total Expense Count", report.Summary.TotalExpenseCount.ToString())
        };

        var header = await BuildExportHeaderAsync("تقرير أداء السيارة", "Vehicle Performance Report", request.FromDate, request.ToDate, summaryCards, ct);

        var columns = new List<ExportColumn<VehicleExpenseDetailRowDto>>
        {
            new(isRtl ? "التاريخ" : "Date", r => r.ExpenseDate.ToString("yyyy-MM-dd")),
            new(isRtl ? "رقم المصروف" : "Expense #", r => r.ExpenseNumber),
            new(isRtl ? "النوع" : "Category", r => isRtl ? r.CategoryNameAr : r.CategoryNameEn),
            new(isRtl ? "البيان" : "Description", r => r.Description),
            new(isRtl ? "المسؤول" : "Responsible Person", r => $"{r.ResponsiblePersonCode} - {(isRtl ? r.ResponsiblePersonNameAr : r.ResponsiblePersonNameEn)}"),
            new(isRtl ? "المبلغ" : "Amount", r => r.Amount.ToString("N2")),
            new(isRtl ? "قراءة العداد" : "Odometer", r => r.OdometerReading.ToString("N0")),
            new(isRtl ? "لترات الوقود" : "Fuel Liters", r => r.FuelLiters.HasValue ? r.FuelLiters.Value.ToString("N2") : "-"),
            new(isRtl ? "سعر اللتر" : "Price/L", r => r.PricePerLiter.HasValue ? r.PricePerLiter.Value.ToString("N2") : "-"),
            new(isRtl ? "رقم الإيصال" : "Receipt #", r => r.ReceiptNumber ?? "-"),
            new(isRtl ? "المورد" : "Supplier", r => r.SupplierName ?? "-")
        };

        var file = pdfExport.ExportReport(header, "Vehicle_Performance", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 13. Customers Without Collections Report

    public async Task<Result<CustomersWithoutCollectionsReportDto>> GetCustomersWithoutCollectionsAsync(
        CustomersWithoutCollectionsFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<CustomersWithoutCollectionsReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetCustomersWithoutCollectionsCoreAsync(request, ct);
    }

    private async Task<Result<CustomersWithoutCollectionsReportDto>> GetCustomersWithoutCollectionsCoreAsync(
        CustomersWithoutCollectionsFilterRequest request, CancellationToken ct)
    {
        var validation = Validate<CustomersWithoutCollectionsFilterRequest, CustomersWithoutCollectionsReportDto>(CustNoCollectionValidator, request);
        if (validation is not null) return validation;

        string? repCode = null;
        string? repNameAr = null;
        string? repNameEn = null;
        if (request.RepresentativeId.HasValue)
        {
            var rep = await dbContext.SalesRepresentatives
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == request.RepresentativeId.Value, ct);

            if (rep is not null)
            {
                repCode = rep.Code;
                repNameAr = rep.NameAr;
                repNameEn = rep.NameEn;
            }
        }

        // Subquery 1: Customer IDs that had approved collections via FinancialVouchers in period
        var voucherQuery = dbContext.FinancialVouchers
            .AsNoTracking()
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.CustomerCollection &&
                        v.CustomerId.HasValue);

        if (request.FromDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate <= request.ToDate.Value);

        var voucherCustIdsInPeriod = voucherQuery
            .Select(v => v.CustomerId!.Value)
            .Distinct();

        // Subquery 2: Customer IDs that had cash/partial down-payments at invoice approval time (FinancialTransactions.SalesReceipt) in period
        var invoicePaidQuery =
            from ft in dbContext.FinancialTransactions.AsNoTracking()
            join i in dbContext.SalesInvoices.AsNoTracking() on ft.ReferenceId equals i.Id
            where ft.ReferenceType == "SalesInvoice" &&
                  ft.TransactionType == FinancialTransactionType.SalesReceipt &&
                  !ft.IsReversal &&
                  i.Status == DocumentStatus.Approved
            select new { i.CustomerId, ft.TransactionDate };

        if (request.FromDate.HasValue)
            invoicePaidQuery = invoicePaidQuery.Where(x => x.TransactionDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            invoicePaidQuery = invoicePaidQuery.Where(x => x.TransactionDate <= request.ToDate.Value);

        var invoiceCustIdsInPeriod = invoicePaidQuery
            .Select(x => x.CustomerId)
            .Distinct();

        // Base target customers: customers matching representative filter, with positive outstanding balance, and with NO collections in period
        var custQuery = dbContext.Customers.AsNoTracking().AsQueryable();

        if (request.RepresentativeId.HasValue)
            custQuery = custQuery.Where(c => c.SalesRepresentativeId == request.RepresentativeId.Value);

        var targetCustomersQuery = from c in custQuery
                                   join b in dbContext.CustomerBalances.AsNoTracking()
                                       on c.Id equals b.CustomerId into cb
                                   from b in cb.DefaultIfEmpty()
                                   let currentBalance = (b != null ? b.ReceivableBalance : 0m) - (b != null ? b.RefundPayableBalance : 0m)
                                   where currentBalance > 0m
                                   where !voucherCustIdsInPeriod.Contains(c.Id) &&
                                         !invoiceCustIdsInPeriod.Contains(c.Id)
                                   select new { c, b, currentBalance };

        var totalCount = await targetCustomersQuery.CountAsync(ct);

        var totalOutstandingBalance = RoundMoney(await targetCustomersQuery
            .SumAsync(x => (decimal?)x.currentBalance, ct) ?? 0m);

        // Projected query to compute LastCollectionDate and CurrentOutstandingBalance
        var projectedQuery = from x in targetCustomersQuery
                             join r in dbContext.SalesRepresentatives.AsNoTracking()
                                 on x.c.SalesRepresentativeId equals r.Id into cr
                             from r in cr.DefaultIfEmpty()
                             let maxVoucherDate = dbContext.FinancialVouchers
                                 .Where(v => v.CustomerId == x.c.Id &&
                                             v.Status == DocumentStatus.Approved &&
                                             v.VoucherType == FinancialVoucherType.CustomerCollection)
                                 .Select(v => (DateOnly?)v.VoucherDate)
                                 .Max()
                             let maxInvoiceDate = (
                                 from ft in dbContext.FinancialTransactions
                                 join i in dbContext.SalesInvoices on ft.ReferenceId equals i.Id
                                 where ft.ReferenceType == "SalesInvoice" &&
                                       ft.TransactionType == FinancialTransactionType.SalesReceipt &&
                                       !ft.IsReversal &&
                                       i.Status == DocumentStatus.Approved &&
                                       i.CustomerId == x.c.Id
                                 select (DateOnly?)ft.TransactionDate
                             ).Max()
                             let lastCollectionDate = maxVoucherDate == null
                                 ? maxInvoiceDate
                                 : maxInvoiceDate == null
                                     ? maxVoucherDate
                                     : (maxVoucherDate > maxInvoiceDate ? maxVoucherDate : maxInvoiceDate)
                             select new
                             {
                                 CustomerId = x.c.Id,
                                 CustomerCode = x.c.Code,
                                 CustomerNameAr = x.c.NameAr,
                                 CustomerNameEn = x.c.NameEn,
                                 SalesRepresentativeId = x.c.SalesRepresentativeId,
                                 SalesRepresentativeCode = r != null ? r.Code : null,
                                 SalesRepresentativeNameAr = r != null ? r.NameAr : null,
                                 SalesRepresentativeNameEn = r != null ? r.NameEn : null,
                                 CurrentOutstandingBalance = x.currentBalance,
                                 LastCollectionDate = lastCollectionDate
                             };

        var orderedQuery = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("customer" or "name" or "namear", true) => projectedQuery.OrderByDescending(x => x.CustomerNameAr).ThenBy(x => x.CustomerCode),
            ("customer" or "name" or "namear", false) => projectedQuery.OrderBy(x => x.CustomerNameAr).ThenBy(x => x.CustomerCode),
            ("nameen", true) => projectedQuery.OrderByDescending(x => x.CustomerNameEn).ThenBy(x => x.CustomerCode),
            ("nameen", false) => projectedQuery.OrderBy(x => x.CustomerNameEn).ThenBy(x => x.CustomerCode),
            ("rep" or "representative", true) => projectedQuery.OrderByDescending(x => x.SalesRepresentativeNameAr).ThenBy(x => x.CustomerCode),
            ("rep" or "representative", false) => projectedQuery.OrderBy(x => x.SalesRepresentativeNameAr).ThenBy(x => x.CustomerCode),
            ("balance" or "currentoutstandingbalance", true) => projectedQuery.OrderByDescending(x => x.CurrentOutstandingBalance).ThenBy(x => x.CustomerCode),
            ("balance" or "currentoutstandingbalance", false) => projectedQuery.OrderBy(x => x.CurrentOutstandingBalance).ThenBy(x => x.CustomerCode),
            ("lastcollection" or "lastcollectiondate" or "date", true) => projectedQuery.OrderByDescending(x => x.LastCollectionDate).ThenBy(x => x.CustomerCode),
            ("lastcollection" or "lastcollectiondate" or "date", false) => projectedQuery.OrderBy(x => x.LastCollectionDate).ThenBy(x => x.CustomerCode),
            _ => projectedQuery.OrderBy(x => x.CustomerCode)
        };

        var items = await orderedQuery
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(ct);

        var rows = items.Select(x => new CustomerWithoutCollectionRowDto(
            x.CustomerId,
            x.CustomerCode,
            x.CustomerNameAr,
            x.CustomerNameEn,
            x.SalesRepresentativeId,
            x.SalesRepresentativeCode,
            x.SalesRepresentativeNameAr,
            x.SalesRepresentativeNameEn,
            x.LastCollectionDate,
            RoundMoney(x.CurrentOutstandingBalance))).ToList();

        var summary = new CustomersWithoutCollectionsSummaryDto(
            totalCount,
            totalOutstandingBalance,
            repCode,
            repNameAr,
            repNameEn);

        var pagedResult = new PagedResult<CustomerWithoutCollectionRowDto>(
            rows, totalCount, request.PageNumber, request.PageSize);

        return Result<CustomersWithoutCollectionsReportDto>.Success(
            new CustomersWithoutCollectionsReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportCustomersWithoutCollectionsExcelAsync(
        CustomersWithoutCollectionsFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetCustomersWithoutCollectionsCoreAsync(new CustomersWithoutCollectionsFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            RepresentativeId = request.RepresentativeId,
            SortBy = request.SortBy,
            SortDescending = request.SortDescending,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var repDisplay = !string.IsNullOrEmpty(report.Summary.RepresentativeCode)
            ? $"{report.Summary.RepresentativeCode} - {report.Summary.RepresentativeNameEn}"
            : "All Representatives";

        var summaryCards = new List<ReportSummaryCard>
        {
            new("Sales Representative", repDisplay),
            new("Customers Without Collections", report.Summary.TotalCustomersCount.ToString()),
            new("Total Outstanding Balance", report.Summary.TotalOutstandingBalance.ToString("N2"))
        };

        var header = await BuildExportHeaderAsync(
            "العملاء الذين عليهم مديونية ولم يسددوا خلال الفترة",
            "Customers Without Collections Report",
            request.FromDate,
            request.ToDate,
            summaryCards,
            ct);

        var columns = new List<ExportColumn<CustomerWithoutCollectionRowDto>>
        {
            new("Code", r => r.CustomerCode),
            new("Customer Name (Ar)", r => r.CustomerNameAr),
            new("Customer Name (En)", r => r.CustomerNameEn),
            new("Sales Representative", r => !string.IsNullOrEmpty(r.SalesRepresentativeCode)
                ? $"{r.SalesRepresentativeCode} - {r.SalesRepresentativeNameEn}"
                : "No Representative"),
            new("Last Collection Date", r => r.LastCollectionDate.HasValue ? r.LastCollectionDate.Value.ToString("yyyy-MM-dd") : "Never Collected"),
            new("Outstanding Balance", r => r.CurrentOutstandingBalance)
        };

        var file = excelExport.ExportReport(header, "Customers_Without_Collections", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportCustomersWithoutCollectionsPdfAsync(
        CustomersWithoutCollectionsFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetCustomersWithoutCollectionsCoreAsync(new CustomersWithoutCollectionsFilterRequest
        {
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            RepresentativeId = request.RepresentativeId,
            SortBy = request.SortBy,
            SortDescending = request.SortDescending,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var repDisplay = !string.IsNullOrEmpty(report.Summary.RepresentativeCode)
            ? $"{report.Summary.RepresentativeCode} - {(isRtl ? report.Summary.RepresentativeNameAr : report.Summary.RepresentativeNameEn)}"
            : (isRtl ? "جميع المندوبين" : "All Representatives");

        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "المندوب" : "Sales Representative", repDisplay),
            new(isRtl ? "عدد العملاء" : "Customers Count", report.Summary.TotalCustomersCount.ToString()),
            new(isRtl ? "إجمالي المديونية الحالية" : "Total Outstanding", report.Summary.TotalOutstandingBalance.ToString("N2"))
        };

        var header = await BuildExportHeaderAsync(
            "العملاء الذين عليهم مديونية ولم يسددوا خلال الفترة",
            "Customers Without Collections Report",
            request.FromDate,
            request.ToDate,
            summaryCards,
            ct);

        var columns = new List<ExportColumn<CustomerWithoutCollectionRowDto>>
        {
            new(isRtl ? "الكود" : "Code", r => r.CustomerCode),
            new(isRtl ? "العميل" : "Customer", r => isRtl ? r.CustomerNameAr : r.CustomerNameEn),
            new(isRtl ? "المندوب المسؤول" : "Sales Representative", r => !string.IsNullOrEmpty(r.SalesRepresentativeCode)
                ? $"{r.SalesRepresentativeCode} - {(isRtl ? r.SalesRepresentativeNameAr : r.SalesRepresentativeNameEn)}"
                : (isRtl ? "بدون مندوب" : "No Representative")),
            new(isRtl ? "تاريخ آخر تحصيل" : "Last Collection Date", r => r.LastCollectionDate.HasValue ? r.LastCollectionDate.Value.ToString("yyyy-MM-dd") : (isRtl ? "لم يتم التحصيل سابقاً" : "Never Collected")),
            new(isRtl ? "المديونية الحالية" : "Outstanding Balance", r => r.CurrentOutstandingBalance.ToString("N2"))
        };

        var file = pdfExport.ExportReport(header, "Customers_Without_Collections", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 14. Inactive Customers Report

    public async Task<Result<InactiveCustomersReportDto>> GetInactiveCustomersAsync(
        InactiveCustomersFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<InactiveCustomersReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetInactiveCustomersCoreAsync(request, ct);
    }

    private async Task<Result<InactiveCustomersReportDto>> GetInactiveCustomersCoreAsync(
        InactiveCustomersFilterRequest request, CancellationToken ct)
    {
        var validation = Validate<InactiveCustomersFilterRequest, InactiveCustomersReportDto>(InactiveCustValidator, request);
        if (validation is not null) return validation;

        var runtimeSettings = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var today = BusinessTimeZoneResolver.ToBusinessDate(DateTimeOffset.UtcNow, runtimeSettings.BusinessTimeZoneId);
        var cutoffDate = today.AddDays(-request.InactivityDays);
        var cutoffUtcStart = new DateTimeOffset(cutoffDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        string? repCode = null;
        string? repNameAr = null;
        string? repNameEn = null;
        if (request.RepresentativeId.HasValue)
        {
            var rep = await dbContext.SalesRepresentatives
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == request.RepresentativeId.Value, ct);

            if (rep is not null)
            {
                repCode = rep.Code;
                repNameAr = rep.NameAr;
                repNameEn = rep.NameEn;
            }
        }

        // Unified boundary rule: Activity date >= cutoffDate is Active; < cutoffDate is Inactive.
        // Subquery 1: Customer IDs that had recent approved sales invoices (InvoiceDate >= cutoffDate)
        var recentInvoiceCustIds = dbContext.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Status == DocumentStatus.Approved && i.InvoiceDate >= cutoffDate)
            .Select(i => i.CustomerId)
            .Distinct();

        // Subquery 2: Customer IDs that had recent approved collections or refunds (VoucherDate >= cutoffDate)
        var recentVoucherCustIds = dbContext.FinancialVouchers
            .AsNoTracking()
            .Where(v => v.Status == DocumentStatus.Approved &&
                        (v.VoucherType == FinancialVoucherType.CustomerCollection || v.VoucherType == FinancialVoucherType.CustomerRefund) &&
                        v.CustomerId.HasValue &&
                        v.VoucherDate >= cutoffDate)
            .Select(v => v.CustomerId!.Value)
            .Distinct();

        // Subquery 3: Customer IDs that had recent approved sales returns (ReturnDate >= cutoffDate)
        var recentReturnCustIds = dbContext.SalesReturns
            .AsNoTracking()
            .Where(r => r.Status == DocumentStatus.Approved && r.ReturnDate >= cutoffDate)
            .Select(r => r.CustomerId)
            .Distinct();

        var baseCustQuery = dbContext.Customers.AsNoTracking().AsQueryable();

        if (request.RepresentativeId.HasValue)
            baseCustQuery = baseCustQuery.Where(c => c.SalesRepresentativeId == request.RepresentativeId.Value);

        var candidateCustQuery = baseCustQuery
            .Where(c => !recentInvoiceCustIds.Contains(c.Id) &&
                        !recentVoucherCustIds.Contains(c.Id) &&
                        !recentReturnCustIds.Contains(c.Id));

        var projectedCandidateQuery = from c in candidateCustQuery
                                      join r in dbContext.SalesRepresentatives.AsNoTracking()
                                          on c.SalesRepresentativeId equals r.Id into cr
                                      from r in cr.DefaultIfEmpty()
                                      join b in dbContext.CustomerBalances.AsNoTracking()
                                          on c.Id equals b.CustomerId into cb
                                      from b in cb.DefaultIfEmpty()
                                      let lastSaleDate = dbContext.SalesInvoices
                                          .Where(i => i.CustomerId == c.Id && i.Status == DocumentStatus.Approved)
                                          .Select(i => (DateOnly?)i.InvoiceDate)
                                          .Max()
                                      let maxVoucherCollection = dbContext.FinancialVouchers
                                          .Where(v => v.CustomerId == c.Id &&
                                                      v.Status == DocumentStatus.Approved &&
                                                      v.VoucherType == FinancialVoucherType.CustomerCollection)
                                          .Select(v => (DateOnly?)v.VoucherDate)
                                          .Max()
                                      let maxPaidInvoice = (
                                          from ft in dbContext.FinancialTransactions
                                          join i in dbContext.SalesInvoices on ft.ReferenceId equals i.Id
                                          where ft.ReferenceType == "SalesInvoice" &&
                                                ft.TransactionType == FinancialTransactionType.SalesReceipt &&
                                                !ft.IsReversal &&
                                                i.Status == DocumentStatus.Approved &&
                                                i.CustomerId == c.Id
                                          select (DateOnly?)ft.TransactionDate
                                      ).Max()
                                      let lastReturnDate = dbContext.SalesReturns
                                          .Where(ret => ret.CustomerId == c.Id && ret.Status == DocumentStatus.Approved)
                                          .Select(ret => (DateOnly?)ret.ReturnDate)
                                          .Max()
                                      let lastRefundDate = dbContext.FinancialVouchers
                                          .Where(v => v.CustomerId == c.Id &&
                                                      v.Status == DocumentStatus.Approved &&
                                                      v.VoucherType == FinancialVoucherType.CustomerRefund)
                                          .Select(v => (DateOnly?)v.VoucherDate)
                                          .Max()
                                      let lastCollectionDate = maxVoucherCollection == null
                                          ? maxPaidInvoice
                                          : maxPaidInvoice == null
                                              ? maxVoucherCollection
                                              : (maxVoucherCollection > maxPaidInvoice ? maxVoucherCollection : maxPaidInvoice)
                                      let maxSaleOrCollection = lastSaleDate == null
                                          ? lastCollectionDate
                                          : lastCollectionDate == null
                                              ? lastSaleDate
                                              : (lastSaleDate > lastCollectionDate ? lastSaleDate : lastCollectionDate)
                                      let maxReturnOrRefund = lastReturnDate == null
                                          ? lastRefundDate
                                          : lastRefundDate == null
                                              ? lastReturnDate
                                              : (lastReturnDate > lastRefundDate ? lastReturnDate : lastRefundDate)
                                      let lastActivityDate = maxSaleOrCollection == null
                                          ? maxReturnOrRefund
                                          : maxReturnOrRefund == null
                                              ? maxSaleOrCollection
                                              : (maxSaleOrCollection > maxReturnOrRefund ? maxSaleOrCollection : maxReturnOrRefund)
                                      let currentBalance = (b != null ? b.ReceivableBalance : 0m) - (b != null ? b.RefundPayableBalance : 0m)
                                      select new
                                      {
                                          CustomerId = c.Id,
                                          CustomerCode = c.Code,
                                          CustomerNameAr = c.NameAr,
                                          CustomerNameEn = c.NameEn,
                                          CreatedAtUtc = c.CreatedAtUtc,
                                          SalesRepresentativeId = c.SalesRepresentativeId,
                                          SalesRepresentativeCode = r != null ? r.Code : null,
                                          SalesRepresentativeNameAr = r != null ? r.NameAr : null,
                                          SalesRepresentativeNameEn = r != null ? r.NameEn : null,
                                          LastSaleDate = lastSaleDate,
                                          LastCollectionDate = lastCollectionDate,
                                          LastActivityDate = lastActivityDate,
                                          CurrentOutstandingBalance = currentBalance
                                      };

        var filteredQuery = projectedCandidateQuery.Where(x =>
            x.LastActivityDate != null || x.CreatedAtUtc < cutoffUtcStart);

        var totalCount = await filteredQuery.CountAsync(ct);

        var totalOutstandingBalance = RoundMoney(await filteredQuery
            .SumAsync(x => (decimal?)x.CurrentOutstandingBalance, ct) ?? 0m);

        var orderedQuery = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("customer" or "name" or "namear", true) => filteredQuery.OrderByDescending(x => x.CustomerNameAr).ThenBy(x => x.CustomerCode),
            ("customer" or "name" or "namear", false) => filteredQuery.OrderBy(x => x.CustomerNameAr).ThenBy(x => x.CustomerCode),
            ("nameen", true) => filteredQuery.OrderByDescending(x => x.CustomerNameEn).ThenBy(x => x.CustomerCode),
            ("nameen", false) => filteredQuery.OrderBy(x => x.CustomerNameEn).ThenBy(x => x.CustomerCode),
            ("rep" or "representative", true) => filteredQuery.OrderByDescending(x => x.SalesRepresentativeNameAr).ThenBy(x => x.CustomerCode),
            ("rep" or "representative", false) => filteredQuery.OrderBy(x => x.SalesRepresentativeNameAr).ThenBy(x => x.CustomerCode),
            ("balance" or "currentoutstandingbalance", true) => filteredQuery.OrderByDescending(x => x.CurrentOutstandingBalance).ThenBy(x => x.CustomerCode),
            ("balance" or "currentoutstandingbalance", false) => filteredQuery.OrderBy(x => x.CurrentOutstandingBalance).ThenBy(x => x.CustomerCode),
            ("sale" or "lastsale" or "lastsaledate", true) => filteredQuery.OrderByDescending(x => x.LastSaleDate).ThenBy(x => x.CustomerCode),
            ("sale" or "lastsale" or "lastsaledate", false) => filteredQuery.OrderBy(x => x.LastSaleDate).ThenBy(x => x.CustomerCode),
            ("collection" or "lastcollection" or "lastcollectiondate", true) => filteredQuery.OrderByDescending(x => x.LastCollectionDate).ThenBy(x => x.CustomerCode),
            ("collection" or "lastcollection" or "lastcollectiondate", false) => filteredQuery.OrderBy(x => x.LastCollectionDate).ThenBy(x => x.CustomerCode),
            ("activity" or "lastactivity" or "lastactivitydate", true) => filteredQuery.OrderByDescending(x => x.LastActivityDate).ThenBy(x => x.CustomerCode),
            ("activity" or "lastactivity" or "lastactivitydate", false) => filteredQuery.OrderBy(x => x.LastActivityDate).ThenBy(x => x.CustomerCode),
            _ => filteredQuery.OrderBy(x => x.CustomerCode)
        };

        var items = await orderedQuery
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(ct);

        var rows = items.Select(x =>
        {
            int? daysSince = null;
            if (x.LastActivityDate.HasValue)
            {
                daysSince = today.DayNumber - x.LastActivityDate.Value.DayNumber;
            }
            else if (x.CreatedAtUtc != default)
            {
                var createdDate = DateOnly.FromDateTime(x.CreatedAtUtc.UtcDateTime);
                daysSince = today.DayNumber - createdDate.DayNumber;
            }

            return new InactiveCustomerRowDto(
                x.CustomerId,
                x.CustomerCode,
                x.CustomerNameAr,
                x.CustomerNameEn,
                x.SalesRepresentativeId,
                x.SalesRepresentativeCode,
                x.SalesRepresentativeNameAr,
                x.SalesRepresentativeNameEn,
                x.LastSaleDate,
                x.LastCollectionDate,
                x.LastActivityDate,
                daysSince,
                RoundMoney(x.CurrentOutstandingBalance));
        }).ToList();

        var summary = new InactiveCustomersSummaryDto(
            totalCount,
            totalOutstandingBalance,
            request.InactivityDays,
            repCode,
            repNameAr,
            repNameEn);

        var pagedResult = new PagedResult<InactiveCustomerRowDto>(
            rows, totalCount, request.PageNumber, request.PageSize);

        return Result<InactiveCustomersReportDto>.Success(
            new InactiveCustomersReportDto(summary, pagedResult));
    }

    public async Task<Result<ExportFileResponse>> ExportInactiveCustomersExcelAsync(
        InactiveCustomersFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetInactiveCustomersCoreAsync(new InactiveCustomersFilterRequest
        {
            InactivityDays = request.InactivityDays,
            RepresentativeId = request.RepresentativeId,
            SortBy = request.SortBy,
            SortDescending = request.SortDescending,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var repDisplay = !string.IsNullOrEmpty(report.Summary.RepresentativeCode)
            ? $"{report.Summary.RepresentativeCode} - {report.Summary.RepresentativeNameEn}"
            : "All Representatives";

        var summaryCards = new List<ReportSummaryCard>
        {
            new("Sales Representative", repDisplay),
            new("Inactivity Period", $"{report.Summary.InactivityDays} Days"),
            new("Inactive Customers Count", report.Summary.TotalCustomersCount.ToString()),
            new("Total Outstanding Balance", report.Summary.TotalOutstandingBalance.ToString("N2"))
        };

        var header = await BuildExportHeaderAsync(
            "تقرير العملاء غير النشطين",
            "Inactive Customers Report",
            null,
            null,
            summaryCards,
            ct);

        var columns = new List<ExportColumn<InactiveCustomerRowDto>>
        {
            new("Code", r => r.CustomerCode),
            new("Customer Name (Ar)", r => r.CustomerNameAr),
            new("Customer Name (En)", r => r.CustomerNameEn),
            new("Sales Representative", r => !string.IsNullOrEmpty(r.SalesRepresentativeCode)
                ? $"{r.SalesRepresentativeCode} - {r.SalesRepresentativeNameEn}"
                : "No Representative"),
            new("Last Sale Date", r => r.LastSaleDate.HasValue ? r.LastSaleDate.Value.ToString("yyyy-MM-dd") : "-"),
            new("Last Collection Date", r => r.LastCollectionDate.HasValue ? r.LastCollectionDate.Value.ToString("yyyy-MM-dd") : "-"),
            new("Last Activity Date", r => r.LastActivityDate.HasValue ? r.LastActivityDate.Value.ToString("yyyy-MM-dd") : "-"),
            new("Days Since Last Activity", r => r.DaysSinceLastActivity.HasValue ? r.DaysSinceLastActivity.Value.ToString() : "-"),
            new("Outstanding Balance", r => r.CurrentOutstandingBalance)
        };

        var file = excelExport.ExportReport(header, "Inactive_Customers", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportInactiveCustomersPdfAsync(
        InactiveCustomersFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetInactiveCustomersCoreAsync(new InactiveCustomersFilterRequest
        {
            InactivityDays = request.InactivityDays,
            RepresentativeId = request.RepresentativeId,
            SortBy = request.SortBy,
            SortDescending = request.SortDescending,
            PageNumber = 1,
            PageSize = 10000
        }, ct);

        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var repDisplay = !string.IsNullOrEmpty(report.Summary.RepresentativeCode)
            ? $"{report.Summary.RepresentativeCode} - {(isRtl ? report.Summary.RepresentativeNameAr : report.Summary.RepresentativeNameEn)}"
            : (isRtl ? "جميع المندوبين" : "All Representatives");

        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "المندوب" : "Sales Representative", repDisplay),
            new(isRtl ? "فترة الركود" : "Inactivity Period", $"{report.Summary.InactivityDays} {(isRtl ? "يوماً" : "Days")}"),
            new(isRtl ? "عدد العملاء" : "Customers Count", report.Summary.TotalCustomersCount.ToString()),
            new(isRtl ? "إجمالي المديونية الحالية" : "Total Outstanding", report.Summary.TotalOutstandingBalance.ToString("N2"))
        };

        var header = await BuildExportHeaderAsync(
            "تقرير العملاء غير النشطين",
            "Inactive Customers Report",
            null,
            null,
            summaryCards,
            ct);

        var columns = new List<ExportColumn<InactiveCustomerRowDto>>
        {
            new(isRtl ? "كود العميل" : "Code", r => r.CustomerCode),
            new(isRtl ? "العميل" : "Customer", r => isRtl ? r.CustomerNameAr : r.CustomerNameEn),
            new(isRtl ? "المندوب المسؤول" : "Sales Representative", r => !string.IsNullOrEmpty(r.SalesRepresentativeCode)
                ? $"{r.SalesRepresentativeCode} - {(isRtl ? r.SalesRepresentativeNameAr : r.SalesRepresentativeNameEn)}"
                : (isRtl ? "بدون مندوب" : "No Representative")),
            new(isRtl ? "تاريخ آخر بيع" : "Last Sale Date", r => r.LastSaleDate.HasValue ? r.LastSaleDate.Value.ToString("yyyy-MM-dd") : "-"),
            new(isRtl ? "تاريخ آخر تحصيل" : "Last Collection Date", r => r.LastCollectionDate.HasValue ? r.LastCollectionDate.Value.ToString("yyyy-MM-dd") : "-"),
            new(isRtl ? "تاريخ آخر حركة" : "Last Activity Date", r => r.LastActivityDate.HasValue ? r.LastActivityDate.Value.ToString("yyyy-MM-dd") : "-"),
            new(isRtl ? "أيام منذ آخر حركة" : "Days Inactive", r => r.DaysSinceLastActivity.HasValue ? r.DaysSinceLastActivity.Value.ToString() : "-"),
            new(isRtl ? "المديونية الحالية" : "Outstanding Balance", r => r.CurrentOutstandingBalance.ToString("N2"))
        };

        var file = pdfExport.ExportReport(header, "Inactive_Customers", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion

    #region 15. New Customers by Representative Report

    public async Task<Result<NewCustomersByRepresentativeReportDto>> GetNewCustomersByRepresentativeAsync(
        NewCustomersByRepresentativeFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<NewCustomersByRepresentativeReportDto>(Permissions.Reports.View) is { } authError)
            return authError;

        return await GetNewCustomersByRepresentativeCoreAsync(request, ct);
    }

    private async Task<Result<NewCustomersByRepresentativeReportDto>> GetNewCustomersByRepresentativeCoreAsync(
        NewCustomersByRepresentativeFilterRequest request, CancellationToken ct)
    {
        var validation = Validate<NewCustomersByRepresentativeFilterRequest, NewCustomersByRepresentativeReportDto>(
            NewCustomersByRepValidator, request);
        if (validation is not null) return validation;

        var activeFy = await settingsAccessor.GetActiveFinancialYearPeriodAsync(ct);
        var (periodStart, periodEnd, resolvedYear) = ResolveNewCustomersPeriod(activeFy, request);

        var fromUtc = new DateTimeOffset(periodStart.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toUtcExclusive = new DateTimeOffset(periodEnd.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        string? repCode = null;
        string? repNameAr = null;
        string? repNameEn = null;
        if (request.RepresentativeId.HasValue)
        {
            var rep = await dbContext.SalesRepresentatives
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == request.RepresentativeId.Value, ct);
            if (rep is not null)
            {
                repCode = rep.Code;
                repNameAr = rep.NameAr;
                repNameEn = rep.NameEn;
            }
        }

        // Attribute each customer strictly to their earliest historical SalesRepresentative assignment.
        // Never overwrite original acquisition attribution after a customer is reassigned.
        var earliestAssignmentsQuery = dbContext.CustomerSalesRepresentativeAssignments.AsNoTracking()
            .Where(a =>
                a.Customer.CreatedAtUtc >= fromUtc &&
                a.Customer.CreatedAtUtc < toUtcExclusive &&
                !dbContext.CustomerSalesRepresentativeAssignments.Any(prev =>
                    prev.CustomerId == a.CustomerId &&
                    (prev.AssignedAtUtc < a.AssignedAtUtc ||
                     (prev.AssignedAtUtc == a.AssignedAtUtc && prev.Id < a.Id))));

        if (request.RepresentativeId.HasValue)
        {
            earliestAssignmentsQuery = earliestAssignmentsQuery
                .Where(a => a.SalesRepresentativeId == request.RepresentativeId.Value);
        }

        var rawBreakdown = await earliestAssignmentsQuery
            .GroupBy(a => new
            {
                a.SalesRepresentativeId,
                a.SalesRepresentative.Code,
                a.SalesRepresentative.NameAr,
                a.SalesRepresentative.NameEn
            })
            .Select(g => new
            {
                g.Key.SalesRepresentativeId,
                g.Key.Code,
                g.Key.NameAr,
                g.Key.NameEn,
                NewCustomersCount = g.Count()
            })
            .OrderByDescending(x => x.NewCustomersCount)
            .ThenBy(x => x.Code)
            .ToListAsync(ct);

        var breakdown = rawBreakdown
            .Select(x => new NewCustomersByRepresentativeSummaryItemDto(
                x.SalesRepresentativeId,
                x.Code,
                x.NameAr,
                x.NameEn,
                x.NewCustomersCount))
            .ToList();

        var totalCount = breakdown.Sum(b => b.NewCustomersCount);

        var rawItems = await earliestAssignmentsQuery
            .OrderByDescending(a => a.Customer.CreatedAtUtc)
            .ThenBy(a => a.CustomerId)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(a => new
            {
                a.CustomerId,
                CustomerCode = a.Customer.Code,
                CustomerNameAr = a.Customer.NameAr,
                CustomerNameEn = a.Customer.NameEn,
                AcquisitionRepId = a.SalesRepresentativeId,
                AcquisitionRepCode = a.SalesRepresentative.Code,
                AcquisitionRepNameAr = a.SalesRepresentative.NameAr,
                AcquisitionRepNameEn = a.SalesRepresentative.NameEn,
                CurrentRepId = (int?)a.Customer.SalesRepresentativeId,
                CurrentRepNameAr = a.Customer.SalesRepresentative != null ? a.Customer.SalesRepresentative.NameAr : null,
                CurrentRepNameEn = a.Customer.SalesRepresentative != null ? a.Customer.SalesRepresentative.NameEn : null,
                a.Customer.CreatedAtUtc
            })
            .ToListAsync(ct);

        var rows = rawItems.Select(x => new NewCustomersByRepresentativeRowDto(
            x.CustomerId,
            x.CustomerCode,
            x.CustomerNameAr,
            x.CustomerNameEn,
            x.AcquisitionRepId,
            x.AcquisitionRepCode,
            x.AcquisitionRepNameAr,
            x.AcquisitionRepNameEn,
            x.CurrentRepId,
            x.CurrentRepNameAr,
            x.CurrentRepNameEn,
            x.CreatedAtUtc,
            DateOnly.FromDateTime(x.CreatedAtUtc.UtcDateTime))).ToList();

        var summary = new NewCustomersByRepresentativeSummaryDto(
            totalCount,
            resolvedYear,
            periodStart,
            periodEnd,
            request.RepresentativeId,
            repCode,
            repNameAr,
            repNameEn,
            breakdown);

        return Result<NewCustomersByRepresentativeReportDto>.Success(
            new NewCustomersByRepresentativeReportDto(
                summary,
                new PagedResult<NewCustomersByRepresentativeRowDto>(rows, totalCount, request.PageNumber, request.PageSize)));
    }

    private static (DateOnly Start, DateOnly End, int Year) ResolveNewCustomersPeriod(
        Contracts.Settings.FinancialYearPeriodDto fy,
        NewCustomersByRepresentativeFilterRequest request)
    {
        if (request.FromDate.HasValue && request.ToDate.HasValue)
        {
            return (request.FromDate.Value, request.ToDate.Value, request.FinancialYear ?? request.FromDate.Value.Year);
        }

        var selectedYear = request.FinancialYear ?? fy.StartDate.Year;
        DateOnly defaultStart;
        DateOnly defaultEnd;

        if (fy.Mode == FinancialYearMode.Custom)
        {
            var yearDelta = selectedYear - fy.StartDate.Year;
            if (yearDelta == 0)
            {
                defaultStart = fy.StartDate;
                defaultEnd = fy.EndDate;
            }
            else
            {
                var targetStartMonthDay = Math.Min(fy.StartDate.Day, DateTime.DaysInMonth(selectedYear, fy.StartDate.Month));
                defaultStart = new DateOnly(selectedYear, fy.StartDate.Month, targetStartMonthDay);
                var spanDays = fy.EndDate.DayNumber - fy.StartDate.DayNumber;
                defaultEnd = fy.StartDate.AddYears(1).AddDays(-1) == fy.EndDate || (spanDays >= 364 && spanDays <= 366)
                    ? defaultStart.AddYears(1).AddDays(-1)
                    : defaultStart.AddDays(Math.Max(1, spanDays));
            }
        }
        else
        {
            defaultStart = new DateOnly(selectedYear, 1, 1);
            defaultEnd = new DateOnly(selectedYear, 12, 31);
        }

        var start = request.FromDate ?? (request.ToDate.HasValue && request.ToDate.Value < defaultStart
            ? new DateOnly(request.ToDate.Value.Year, 1, 1)
            : defaultStart);
        var end = request.ToDate ?? (request.FromDate.HasValue && request.FromDate.Value > defaultEnd
            ? new DateOnly(request.FromDate.Value.Year, 12, 31)
            : defaultEnd);

        return (start, end, selectedYear);
    }

    public async Task<Result<ExportFileResponse>> ExportNewCustomersByRepresentativeExcelAsync(
        NewCustomersByRepresentativeFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetNewCustomersByRepresentativeCoreAsync(new NewCustomersByRepresentativeFilterRequest
        {
            FinancialYear = request.FinancialYear,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            RepresentativeId = request.RepresentativeId,
            PageNumber = 1,
            PageSize = 10000
        }, ct);
        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var repDisplay = !string.IsNullOrEmpty(report.Summary.RepresentativeCode)
            ? $"{report.Summary.RepresentativeCode} - {report.Summary.RepresentativeNameEn}"
            : "All Representatives";

        var summaryCards = new List<ReportSummaryCard>
        {
            new("Financial Year", report.Summary.FinancialYear.ToString()),
            new("Period", $"{report.Summary.PeriodStartDate:yyyy-MM-dd} -> {report.Summary.PeriodEndDate:yyyy-MM-dd}"),
            new("Sales Representative", repDisplay),
            new("Total New Customers", report.Summary.TotalNewCustomersCount.ToString())
        };
        foreach (var b in report.Summary.RepresentativeBreakdown)
        {
            summaryCards.Add(new ReportSummaryCard($"{b.RepresentativeCode} - {b.RepresentativeNameEn}", b.NewCustomersCount.ToString()));
        }

        var header = await BuildExportHeaderAsync(
            "تقرير العملاء الجدد حسب المندوب",
            "New Customers by Representative Report",
            report.Summary.PeriodStartDate,
            report.Summary.PeriodEndDate,
            summaryCards,
            ct);

        var columns = new List<ExportColumn<NewCustomersByRepresentativeRowDto>>
        {
            new("Customer ID", r => r.CustomerId),
            new("Code", r => r.CustomerCode),
            new("Customer Name (Ar)", r => r.CustomerNameAr),
            new("Customer Name (En)", r => r.CustomerNameEn),
            new("Sales Representative (Acquisition)", r => $"{r.AcquisitionRepresentativeCode} - {r.AcquisitionRepresentativeNameEn}"),
            new("Creation Date", r => r.AcquisitionDate.ToString("yyyy-MM-dd"))
        };

        var file = excelExport.ExportReport(header, "New_Customers_By_Rep", report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportNewCustomersByRepresentativePdfAsync(
        NewCustomersByRepresentativeFilterRequest request, bool isRtl = false, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Reports.Export) is { } authError)
            return authError;

        var res = await GetNewCustomersByRepresentativeCoreAsync(new NewCustomersByRepresentativeFilterRequest
        {
            FinancialYear = request.FinancialYear,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            RepresentativeId = request.RepresentativeId,
            PageNumber = 1,
            PageSize = 10000
        }, ct);
        if (res.IsFailure) return Result<ExportFileResponse>.Failure(res.Error!);

        var report = res.Value!;
        var repDisplay = !string.IsNullOrEmpty(report.Summary.RepresentativeCode)
            ? $"{report.Summary.RepresentativeCode} - {(isRtl ? report.Summary.RepresentativeNameAr : report.Summary.RepresentativeNameEn)}"
            : (isRtl ? "جميع المناديب" : "All Representatives");

        var summaryCards = new List<ReportSummaryCard>
        {
            new(isRtl ? "السنة المالية" : "Financial Year", report.Summary.FinancialYear.ToString()),
            new(isRtl ? "الفترة" : "Period", $"{report.Summary.PeriodStartDate:yyyy-MM-dd} -> {report.Summary.PeriodEndDate:yyyy-MM-dd}"),
            new(isRtl ? "المندوب" : "Sales Representative", repDisplay),
            new(isRtl ? "إجمالي العملاء الجدد" : "Total New Customers", report.Summary.TotalNewCustomersCount.ToString())
        };
        foreach (var b in report.Summary.RepresentativeBreakdown)
        {
            var rName = isRtl ? b.RepresentativeNameAr : b.RepresentativeNameEn;
            summaryCards.Add(new ReportSummaryCard($"{b.RepresentativeCode} - {rName}", b.NewCustomersCount.ToString()));
        }

        var header = await BuildExportHeaderAsync(
            "تقرير العملاء الجدد حسب المندوب",
            "New Customers by Representative Report",
            report.Summary.PeriodStartDate,
            report.Summary.PeriodEndDate,
            summaryCards,
            ct);

        var columns = new List<ExportColumn<NewCustomersByRepresentativeRowDto>>
        {
            new(isRtl ? "رقم العميل" : "Customer ID", r => r.CustomerId),
            new(isRtl ? "الكود" : "Code", r => r.CustomerCode),
            new(isRtl ? "اسم العميل" : "Customer Name", r => isRtl ? r.CustomerNameAr : r.CustomerNameEn),
            new(isRtl ? "المندوب" : "Sales Representative", r => $"{r.AcquisitionRepresentativeCode} - {(isRtl ? r.AcquisitionRepresentativeNameAr : r.AcquisitionRepresentativeNameEn)}"),
            new(isRtl ? "تاريخ الإنشاء" : "Creation Date", r => r.AcquisitionDate.ToString("yyyy-MM-dd"))
        };

        var file = pdfExport.ExportReport(header, "New_Customers_By_Rep", isRtl, report.PagedRows.Items, columns);
        return Result<ExportFileResponse>.Success(file);
    }

    #endregion
}
