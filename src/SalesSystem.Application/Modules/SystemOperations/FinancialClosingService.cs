using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.SystemOperations;
using SalesSystem.Domain.Entities.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public sealed class FinancialClosingService(
    IApplicationDbContext db,
    ISystemSettingsAccessor settingsAccessor,
    ISystemSettingsCache settingsCache,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IDateTimeProvider dateTime) : IFinancialClosingService
{
    public async Task<Result<PreCloseValidationResultDto>> PreCloseValidateAsync(
        int periodYear,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PreCloseValidationResultDto>(Permissions.SystemAdmin.FiscalYearClose) is { } authError)
            return authError;

        return await PreCloseValidateCoreAsync(periodYear, ct);
    }

    private async Task<Result<PreCloseValidationResultDto>> PreCloseValidateCoreAsync(
        int periodYear,
        CancellationToken ct)
    {
        var (startDate, endDate) = await ResolvePeriodDatesAsync(periodYear, ct);

        var pendingDocs = new List<PendingDocumentDto>();

        // 1. Check Draft Sales Invoices
        var draftSales = await db.SalesInvoices
            .AsNoTracking()
            .Where(x => x.InvoiceDate >= startDate && x.InvoiceDate <= endDate && x.Status == DocumentStatus.Draft)
            .Select(x => new PendingDocumentDto(
                "SalesInvoice",
                x.Id,
                x.InvoiceNumber,
                x.InvoiceDate,
                x.Status.ToString(),
                x.Customer.NameAr,
                x.GrandTotal))
            .ToListAsync(ct);
        pendingDocs.AddRange(draftSales);

        // 2. Check Draft Purchase Invoices
        var draftPurchases = await db.PurchaseInvoices
            .AsNoTracking()
            .Where(x => x.InvoiceDate >= startDate && x.InvoiceDate <= endDate && x.Status == DocumentStatus.Draft)
            .Select(x => new PendingDocumentDto(
                "PurchaseInvoice",
                x.Id,
                x.InvoiceNumber,
                x.InvoiceDate,
                x.Status.ToString(),
                x.Supplier.NameAr,
                x.GrandTotal))
            .ToListAsync(ct);
        pendingDocs.AddRange(draftPurchases);

        // 3. Check Draft Sales Returns
        var draftSalesReturns = await db.SalesReturns
            .AsNoTracking()
            .Where(x => x.ReturnDate >= startDate && x.ReturnDate <= endDate && x.Status == DocumentStatus.Draft)
            .Select(x => new PendingDocumentDto(
                "SalesReturn",
                x.Id,
                x.ReturnNumber,
                x.ReturnDate,
                x.Status.ToString(),
                x.Customer.NameAr,
                x.TotalReturnAmount))
            .ToListAsync(ct);
        pendingDocs.AddRange(draftSalesReturns);

        // 4. Check Draft Purchase Returns
        var draftPurchaseReturns = await db.PurchaseReturns
            .AsNoTracking()
            .Where(x => x.ReturnDate >= startDate && x.ReturnDate <= endDate && x.Status == DocumentStatus.Draft)
            .Select(x => new PendingDocumentDto(
                "PurchaseReturn",
                x.Id,
                x.ReturnNumber,
                x.ReturnDate,
                x.Status.ToString(),
                x.Supplier.NameAr,
                x.TotalReturnAmount))
            .ToListAsync(ct);
        pendingDocs.AddRange(draftPurchaseReturns);

        // 5. Check Draft Inventory Documents
        var draftInventory = await db.InventoryDocuments
            .AsNoTracking()
            .Where(x => x.DocumentDate >= startDate && x.DocumentDate <= endDate && x.Status == DocumentStatus.Draft)
            .Select(x => new PendingDocumentDto(
                x.DocumentType.ToString(),
                x.Id,
                x.DocumentNumber,
                x.DocumentDate,
                x.Status.ToString(),
                x.Warehouse.NameAr,
                0m))
            .ToListAsync(ct);
        pendingDocs.AddRange(draftInventory);

        // 6. Check Draft Expenses
        var draftExpenses = await db.Expenses
            .AsNoTracking()
            .Where(x => x.ExpenseDate >= startDate && x.ExpenseDate <= endDate && x.Status == DocumentStatus.Draft)
            .Select(x => new PendingDocumentDto(
                "Expense",
                x.Id,
                x.ExpenseNumber,
                x.ExpenseDate,
                x.Status.ToString(),
                x.ExpenseCategory.NameAr,
                x.Amount))
            .ToListAsync(ct);
        pendingDocs.AddRange(draftExpenses);

        // 7. Check Draft Financial Vouchers
        var draftVouchers = await db.FinancialVouchers
            .AsNoTracking()
            .Where(x => x.VoucherDate >= startDate && x.VoucherDate <= endDate && x.Status == DocumentStatus.Draft)
            .Select(x => new PendingDocumentDto(
                x.VoucherType.ToString(),
                x.Id,
                x.VoucherNumber,
                x.VoucherDate,
                x.Status.ToString(),
                x.Customer != null ? x.Customer.NameAr : x.Supplier != null ? x.Supplier.NameAr : "General",
                x.Amount))
            .ToListAsync(ct);
        pendingDocs.AddRange(draftVouchers);

        // Preview Calculations for approved operations in the period
        var approvedSales = await db.SalesInvoices
            .AsNoTracking()
            .Where(x => x.InvoiceDate >= startDate && x.InvoiceDate <= endDate && x.Status == DocumentStatus.Approved)
            .SumAsync(x => (decimal?)x.GrandTotal, ct) ?? 0m;

        var approvedSalesReturns = await db.SalesReturns
            .AsNoTracking()
            .Where(x => x.ReturnDate >= startDate && x.ReturnDate <= endDate && x.Status == DocumentStatus.Approved)
            .SumAsync(x => (decimal?)x.TotalReturnAmount, ct) ?? 0m;

        var approvedExpenses = await db.Expenses
            .AsNoTracking()
            .Where(x => x.ExpenseDate >= startDate && x.ExpenseDate <= endDate && x.Status == DocumentStatus.Approved)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;

        var endingReceivables = await db.CustomerBalances
            .AsNoTracking()
            .SumAsync(x => (decimal?)x.ReceivableBalance, ct) ?? 0m;

        var endingPayables = await db.SupplierBalances
            .AsNoTracking()
            .SumAsync(x => (decimal?)x.PayableBalance, ct) ?? 0m;

        var endingStockValue = await (
            from b in db.StockBalances.AsNoTracking()
            where b.QuantityOnHand > 0m
            join c in db.ProductCosts.AsNoTracking()
                on b.ProductId equals c.ProductId
            select (decimal?)(b.QuantityOnHand * c.AverageCost)
        ).SumAsync(ct) ?? 0m;

        var treasuryCash = await db.CashTreasuries
            .AsNoTracking()
            .SumAsync(x => (decimal?)x.CurrentBalance, ct) ?? 0m;

        var bankLiquidity = await db.BankAccounts
            .AsNoTracking()
            .SumAsync(x => (decimal?)x.CurrentBalance, ct) ?? 0m;

        var isEligible = pendingDocs.Count == 0;

        // Non-blocking warnings: Active unsettled vehicle custodies & Draft vehicle expenses
        var warnings = new List<ClosingWarningDto>();

        var activeCustodies = await db.VehicleWeeklyCustodies
            .AsNoTracking()
            .Include(c => c.Vehicle)
            .Where(c => c.Status == WeeklyCustodyStatus.Active)
            .OrderBy(c => c.DisbursedAtUtc)
            .ToListAsync(ct);

        if (activeCustodies.Count > 0)
        {
            var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
            var stats = await Modules.Vehicles.VehicleCustodyEligibility.ComputeActiveStatsLookupAsync(db, activeCustodies, runtime.BusinessTimeZoneId, ct);
            foreach (var c in activeCustodies)
            {
                var disbursedDate = dateTime.ToBusinessDate(c.DisbursedAtUtc, runtime.BusinessTimeZoneId);
                var remainingBalance = stats.TryGetValue(c.Id, out var s)
                    ? s.RemainingBalance
                    : c.TotalAvailableFunds;

                warnings.Add(new ClosingWarningDto(
                    WarningType: "ActiveVehicleCustody",
                    ReferenceNumber: $"CUST-{c.Vehicle.PlateNumber}-{c.Id}",
                    MessageAr: $"توجد عهدة سيارة نشطة غير مسواة للسيارة {c.Vehicle.PlateNumber} بصافي رصيد متبقٍ {remainingBalance:N2}.",
                    MessageEn: $"Active unsettled vehicle custody exists for {c.Vehicle.PlateNumber} with net remaining balance {remainingBalance:N2}.",
                    Date: disbursedDate,
                    Amount: remainingBalance));
            }
        }

        var draftVehicleExpenses = await db.VehicleExpenses
            .AsNoTracking()
            .Include(e => e.Vehicle)
            .Where(e => e.ExpenseDate >= startDate && e.ExpenseDate <= endDate && e.Status == DocumentStatus.Draft)
            .OrderBy(e => e.ExpenseDate)
            .ToListAsync(ct);

        foreach (var ve in draftVehicleExpenses)
        {
            warnings.Add(new ClosingWarningDto(
                WarningType: "DraftVehicleExpense",
                ReferenceNumber: ve.ExpenseNumber,
                MessageAr: $"مصروف سيارة مسودة غير معتمد ({ve.ExpenseNumber}) للسيارة {ve.Vehicle.PlateNumber} بمبلغ {ve.Amount:N2}.",
                MessageEn: $"Unapproved draft vehicle expense ({ve.ExpenseNumber}) for {ve.Vehicle.PlateNumber} of {ve.Amount:N2}.",
                Date: ve.ExpenseDate,
                Amount: ve.Amount));
        }

        return Result<PreCloseValidationResultDto>.Success(new PreCloseValidationResultDto(
            periodYear,
            startDate,
            endDate,
            isEligible,
            pendingDocs,
            approvedSales,
            approvedSalesReturns,
            approvedSales - approvedSalesReturns,
            approvedExpenses,
            endingReceivables,
            endingPayables,
            endingStockValue,
            treasuryCash,
            bankLiquidity,
            warnings));
    }

    public async Task<Result<FinancialPeriodDto>> ClosePeriodAsync(
        CloseFinancialPeriodRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<FinancialPeriodDto>(Permissions.SystemAdmin.FiscalYearClose) is { } authError)
            return authError;

        if (string.IsNullOrWhiteSpace(request.ConfirmationText) ||
            !string.Equals(request.ConfirmationText.Trim(), "CLOSE", StringComparison.Ordinal))
        {
            return Result<FinancialPeriodDto>.Failure(
                "FinancialPeriod.InvalidConfirmation",
                "Confirmation text must be exactly 'CLOSE' to close the period.",
                ErrorType.Validation);
        }

        var period = await db.FinancialPeriods.FirstOrDefaultAsync(x => x.Id == request.PeriodId, ct);
        if (period is null)
        {
            return Result<FinancialPeriodDto>.Failure(
                "FinancialPeriod.NotFound",
                $"Financial period with ID {request.PeriodId} was not found.",
                ErrorType.NotFound);
        }

        if (period.Status == FinancialPeriodStatus.Closed)
        {
            return Result<FinancialPeriodDto>.Failure(
                "FinancialPeriod.AlreadyClosed",
                $"Financial period {period.Year} is already closed.",
                ErrorType.Validation);
        }

        // Validate that there are no unapproved operations in the period
        var validation = await PreCloseValidateCoreAsync(period.Year, ct);
        if (validation.IsFailure)
            return Result<FinancialPeriodDto>.Failure(validation.Error!);

        if (!validation.Value!.IsEligibleToClose)
        {
            var count = validation.Value.PendingDocuments.Count;
            return Result<FinancialPeriodDto>.Failure(
                "FinancialPeriod.PendingDocumentsExist",
                $"Cannot close financial year {period.Year}. There are {count} unapproved/draft document(s) in the period that must be approved, cancelled, or settled first.",
                ErrorType.Validation);
        }

        var startDate = period.StartDate;
        var endDate = period.EndDate;

        // Compute snapshots
        var salesRev = await db.SalesInvoices
            .Where(x => x.InvoiceDate >= startDate && x.InvoiceDate <= endDate && x.Status == DocumentStatus.Approved)
            .SumAsync(x => (decimal?)x.GrandTotal, ct) ?? 0m;

        var salesReturns = await db.SalesReturns
            .Where(x => x.ReturnDate >= startDate && x.ReturnDate <= endDate && x.Status == DocumentStatus.Approved)
            .SumAsync(x => (decimal?)x.TotalReturnAmount, ct) ?? 0m;

        var netSales = salesRev - salesReturns;

        var salesCogs = await db.SalesInvoices
            .Where(x => x.InvoiceDate >= startDate && x.InvoiceDate <= endDate && x.Status == DocumentStatus.Approved)
            .SumAsync(x => (decimal?)x.TotalCostOfGoodsSold, ct) ?? 0m;

        var returnCogs = await db.SalesReturns
            .Where(x => x.ReturnDate >= startDate && x.ReturnDate <= endDate && x.Status == DocumentStatus.Approved)
            .SumAsync(x => (decimal?)x.ReturnedCostOfGoodsSold, ct) ?? 0m;

        var netCogs = Math.Max(0m, salesCogs - returnCogs);
        var grossProfit = netSales - netCogs;

        var expenses = await db.Expenses
            .Where(x => x.ExpenseDate >= startDate && x.ExpenseDate <= endDate && x.Status == DocumentStatus.Approved)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;

        var netProfit = grossProfit - expenses;

        var receivables = await db.CustomerBalances.SumAsync(x => (decimal?)x.ReceivableBalance, ct) ?? 0m;
        var payables = await db.SupplierBalances.SumAsync(x => (decimal?)x.PayableBalance, ct) ?? 0m;

        var stockVal = await (
            from b in db.StockBalances
            where b.QuantityOnHand > 0m
            join c in db.ProductCosts
                on b.ProductId equals c.ProductId
            select (decimal?)(b.QuantityOnHand * c.AverageCost)
        ).SumAsync(ct) ?? 0m;

        var treasuryBalance = await db.CashTreasuries.SumAsync(x => (decimal?)x.CurrentBalance, ct) ?? 0m;
        var bankBalance = await db.BankAccounts.SumAsync(x => (decimal?)x.CurrentBalance, ct) ?? 0m;

        // Apply closing snapshot to period
        period.Status = FinancialPeriodStatus.Closed;
        period.ClosedAtUtc = dateTime.UtcNow;
        period.ClosedBy = currentUser.Username ?? "System";
        period.ClosingNotes = request.ClosingNotes;

        period.TotalSalesRevenue = salesRev;
        period.TotalSalesReturns = salesReturns;
        period.NetSalesRevenue = netSales;
        period.TotalCostOfGoodsSold = netCogs;
        period.TotalGrossProfit = grossProfit;
        period.TotalExpenses = expenses;
        period.NetProfit = netProfit;

        period.EndingReceivablesBalance = receivables;
        period.EndingPayablesBalance = payables;
        period.EndingStockValuation = stockVal;
        period.EndingTreasuryBalance = treasuryBalance;
        period.EndingBankBalance = bankBalance;

        // Establish and open next financial period preserving Standard or Custom period span (Design B: does NOT overwrite SystemSettings)
        var nextYear = period.Year + 1;
        var (nextStart, nextEnd) = ComputeNextPeriodDates(period.StartDate, period.EndDate);
        var nextPeriod = await db.FinancialPeriods.FirstOrDefaultAsync(x => x.Year == nextYear, ct);
        if (nextPeriod is null)
        {
            nextPeriod = new FinancialPeriod
            {
                Year = nextYear,
                NameAr = $"السنة المالية {nextYear}",
                NameEn = $"Fiscal Year {nextYear}",
                StartDate = nextStart,
                EndDate = nextEnd,
                Status = FinancialPeriodStatus.Open
            };
            db.FinancialPeriods.Add(nextPeriod);
        }
        else
        {
            nextPeriod.StartDate = nextStart;
            nextPeriod.EndDate = nextEnd;
            nextPeriod.Status = FinancialPeriodStatus.Open;
        }

        await db.SaveChangesAsync(ct);

        await auditLogger.LogAsync(
            "CloseFinancialPeriod",
            "FinancialPeriod",
            period.Id.ToString(),
            null,
            new { ClosedYear = period.Year, NextYear = nextYear, NetProfit = period.NetProfit },
            ct);

        _ = settingsCache; // Design B: Closing advances FinancialPeriods only; SystemSettings reporting defaults stay untouched.
        return Result<FinancialPeriodDto>.Success(MapToDto(period));
    }

    public static (DateOnly NextStart, DateOnly NextEnd) ComputeNextPeriodDates(DateOnly currentStart, DateOnly currentEnd)
    {
        if (currentStart == new DateOnly(currentStart.Year, 1, 1) &&
            currentEnd == new DateOnly(currentStart.Year, 12, 31))
        {
            var ny = currentStart.Year + 1;
            return (new DateOnly(ny, 1, 1), new DateOnly(ny, 12, 31));
        }

        var nextStart = currentEnd.AddDays(1);
        var spanDays = currentEnd.DayNumber - currentStart.DayNumber;

        // Annual custom fiscal cycles (364-365 days, incl. Feb 29 leap boundaries) stay aligned to contiguous 12-month periods
        if (currentStart.AddYears(1).AddDays(-1) == currentEnd || (spanDays >= 364 && spanDays <= 366))
        {
            return (nextStart, nextStart.AddYears(1).AddDays(-1));
        }

        return (nextStart, nextStart.AddDays(Math.Max(1, spanDays)));
    }

    public async Task<IReadOnlyList<FinancialPeriodDto>> GetAllPeriodsAsync(CancellationToken ct = default)
    {
        await EnsureActivePeriodExistsAsync(ct);

        var periods = await db.FinancialPeriods
            .AsNoTracking()
            .OrderByDescending(x => x.Year)
            .ToListAsync(ct);

        return periods.Select(MapToDto).ToList();
    }

    public async Task<Result<FinancialPeriodDto>> GetActivePeriodAsync(CancellationToken ct = default)
    {
        var period = await EnsureActivePeriodExistsAsync(ct);
        return Result<FinancialPeriodDto>.Success(MapToDto(period));
    }

    public async Task<bool> IsDateInClosedPeriodAsync(DateOnly date, CancellationToken ct = default) =>
        await db.FinancialPeriods.AnyAsync(
            p => p.Status == FinancialPeriodStatus.Closed && date >= p.StartDate && date <= p.EndDate,
            ct);

    private async Task<FinancialPeriod> EnsureActivePeriodExistsAsync(CancellationToken ct)
    {
        var openPeriod = await db.FinancialPeriods
            .Where(x => x.Status == FinancialPeriodStatus.Open)
            .OrderBy(x => x.Year)
            .FirstOrDefaultAsync(ct);

        if (openPeriod != null)
            return openPeriod;

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var activeYear = runtime.FinancialYearStartDate.Year;

        var period = await db.FinancialPeriods.FirstOrDefaultAsync(x => x.Year == activeYear, ct);
        if (period is null)
        {
            period = new FinancialPeriod
            {
                Year = activeYear,
                NameAr = $"السنة المالية {activeYear}",
                NameEn = $"Fiscal Year {activeYear}",
                StartDate = runtime.FinancialYearStartDate,
                EndDate = runtime.FinancialYearEndDate,
                Status = FinancialPeriodStatus.Open
            };
            db.FinancialPeriods.Add(period);
            await db.SaveChangesAsync(ct);
        }

        return period;
    }

    private async Task<(DateOnly StartDate, DateOnly EndDate)> ResolvePeriodDatesAsync(int year, CancellationToken ct)
    {
        var period = await db.FinancialPeriods.AsNoTracking().FirstOrDefaultAsync(x => x.Year == year, ct);
        if (period != null)
            return (period.StartDate, period.EndDate);

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        if (runtime.FinancialYearStartDate.Year == year)
            return (runtime.FinancialYearStartDate, runtime.FinancialYearEndDate);

        return (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
    }

    private static FinancialPeriodDto MapToDto(FinancialPeriod p) =>
        new(
            p.Id,
            p.Year,
            p.NameAr,
            p.NameEn,
            p.StartDate,
            p.EndDate,
            (FinancialPeriodStatusContract)p.Status,
            p.ClosedAtUtc,
            p.ClosedBy,
            p.ClosingNotes,
            p.TotalSalesRevenue,
            p.TotalSalesReturns,
            p.NetSalesRevenue,
            p.TotalCostOfGoodsSold,
            p.TotalGrossProfit,
            p.TotalExpenses,
            p.NetProfit,
            p.EndingReceivablesBalance,
            p.EndingPayablesBalance,
            p.EndingStockValuation,
            p.EndingTreasuryBalance,
            p.EndingBankBalance,
            p.CreatedAtUtc);
}
