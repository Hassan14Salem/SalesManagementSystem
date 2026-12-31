using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Application.Modules.Expenses;

public sealed record CanonicalOperatingExpenseFilter(
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? CategoryId = null,
    OperatingExpenseSourceType? SourceType = null,
    PaymentMethod? PaymentMethod = null,
    PaymentAccountType? AccountType = null,
    int? BankAccountId = null,
    ExpenseClassification? Classification = null,
    string? Beneficiary = null,
    string? Search = null,
    string? SortBy = null,
    bool SortDescending = true);

public sealed record CanonicalOperatingExpenseItem(
    OperatingExpenseSourceType SourceType,
    int SourceId,
    string DocumentNumber,
    DateOnly ExpenseDate,
    int CategoryId,
    string CategoryCode,
    string CategoryNameAr,
    string CategoryNameEn,
    ExpenseClassification Classification,
    DocumentStatus Status,
    decimal Amount,
    PaymentMethod? PaymentMethod,
    PaymentAccountType? AccountType,
    int? BankAccountId,
    string? BankAccountNameAr,
    string? BankAccountNameEn,
    string AccountNameAr,
    string AccountNameEn,
    string Beneficiary,
    string? ReferenceNumber,
    string? Notes,
    int? VehicleId,
    string? VehiclePlateNumber,
    ResponsiblePersonType? ResponsiblePersonType,
    int? ResponsiblePersonId,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    byte[] RowVersion);

/// <summary>
/// Canonical read-only projection combining all three mutually exclusive approved operating expense sources:
/// (1) Expenses (Approved + Operating), (2) FinancialVouchers (Approved + ExpensePayment), and (3) VehicleExpenses (Approved, all 8 categories).
/// Custody movements, PurchaseInvoiceExpenses, Compensation tables, Draft/Cancelled records, and FinancialTransactions ledger rows are excluded.
/// </summary>
public static class CanonicalOperatingExpenseQuery
{
    public const int VoucherCategoryIdOffset = 1_000_000;
    public const int VehicleCategoryIdOffset = 2_000_000;

    public static int GetVoucherCategoryId(FinancialExpenseCategory category) =>
        VoucherCategoryIdOffset + (int)category;

    public static int GetVehicleCategoryId(VehicleExpenseCategoryType category) =>
        VehicleCategoryIdOffset + (int)category;

    public static (string Code, string NameAr, string NameEn) GetVoucherCategoryInfo(FinancialExpenseCategory category) => category switch
    {
        FinancialExpenseCategory.Rent => ("VCH-RENT", "سندات صرف - إيجار", "Voucher - Rent"),
        FinancialExpenseCategory.Utilities => ("VCH-UTIL", "سندات صرف - مرافق", "Voucher - Utilities"),
        FinancialExpenseCategory.Salaries => ("VCH-SAL", "سندات صرف - رواتب", "Voucher - Salaries"),
        FinancialExpenseCategory.Marketing => ("VCH-MKT", "سندات صرف - تسويق", "Voucher - Marketing"),
        FinancialExpenseCategory.Maintenance => ("VCH-MAINT", "سندات صرف - صيانة", "Voucher - Maintenance"),
        FinancialExpenseCategory.Transportation => ("VCH-TRANS", "سندات صرف - انتقالات", "Voucher - Transportation"),
        FinancialExpenseCategory.Administrative => ("VCH-ADMIN", "سندات صرف - إدارية", "Voucher - Administrative"),
        FinancialExpenseCategory.Incentives => ("VCH-INC", "سندات صرف - حوافز وعمولات", "Voucher - Incentives"),
        _ => ("VCH-OTHER", "سندات صرف - أخرى", "Voucher - Other")
    };

    public static (string Code, string NameAr, string NameEn) GetVehicleCategoryInfo(VehicleExpenseCategoryType category) => category switch
    {
        VehicleExpenseCategoryType.Fuel => ("VEH-FUEL", "سيارات - وقود", "Vehicle - Fuel"),
        VehicleExpenseCategoryType.OilsAndFilters => ("VEH-OIL", "سيارات - زيوت وفلاتر", "Vehicle - Oils & Filters"),
        VehicleExpenseCategoryType.MaintenanceAndRepairs => ("VEH-MAINT", "سيارات - صيانة وإصلاحات", "Vehicle - Maintenance & Repairs"),
        VehicleExpenseCategoryType.Tires => ("VEH-TIRES", "سيارات - إطارات", "Vehicle - Tires"),
        VehicleExpenseCategoryType.WashingAndCleaning => ("VEH-WASH", "سيارات - غسيل وتنظيف", "Vehicle - Washing & Cleaning"),
        VehicleExpenseCategoryType.LicensingAndInsurance => ("VEH-LIC", "سيارات - ترخيص وتأمين", "Vehicle - Licensing & Insurance"),
        VehicleExpenseCategoryType.TrafficFines => ("VEH-FINES", "سيارات - مخالفات مرورية", "Vehicle - Traffic Fines"),
        _ => ("VEH-OTHER", "سيارات - أخرى", "Vehicle - Other")
    };

    public static (string NameAr, string NameEn) GetSourceTypeLabel(OperatingExpenseSourceType sourceType) => sourceType switch
    {
        OperatingExpenseSourceType.Expense => ("مصروف تشغيلي", "Operating Expense"),
        OperatingExpenseSourceType.ExpenseVoucher => ("سند صرف مصروف", "Expense Voucher"),
        OperatingExpenseSourceType.VehicleExpense => ("مصروف سيارة", "Vehicle Expense"),
        _ => ("مصروف", "Expense")
    };

    public static async Task<IReadOnlyList<CanonicalOperatingExpenseItem>> GetApprovedAsync(
        IApplicationDbContext db,
        CanonicalOperatingExpenseFilter filter,
        CancellationToken ct = default)
    {
        // All canonical sources have Classification == Operating. Filtering by PurchaseInventoryCost yields 0 operating rows.
        if (filter.Classification.HasValue && filter.Classification.Value != ExpenseClassification.Operating)
            return [];

        var results = new List<CanonicalOperatingExpenseItem>();

        var includeExpenses = !filter.SourceType.HasValue || filter.SourceType.Value == OperatingExpenseSourceType.Expense;
        if (filter.CategoryId.HasValue && filter.CategoryId.Value >= VoucherCategoryIdOffset)
            includeExpenses = false;

        var includeVouchers = !filter.SourceType.HasValue || filter.SourceType.Value == OperatingExpenseSourceType.ExpenseVoucher;
        if (filter.CategoryId.HasValue &&
            (filter.CategoryId.Value < VoucherCategoryIdOffset || filter.CategoryId.Value >= VehicleCategoryIdOffset))
            includeVouchers = false;

        var includeVehicleExpenses = !filter.SourceType.HasValue || filter.SourceType.Value == OperatingExpenseSourceType.VehicleExpense;
        // VehicleExpenses do not carry PaymentMethod, AccountType, or BankAccountId; exclude them when account/payment filters are requested.
        if (filter.PaymentMethod.HasValue || filter.AccountType.HasValue || filter.BankAccountId.HasValue)
            includeVehicleExpenses = false;
        if (filter.CategoryId.HasValue && filter.CategoryId.Value < VehicleCategoryIdOffset)
            includeVehicleExpenses = false;

        if (includeExpenses)
        {
            var expQuery = db.Expenses.AsNoTracking()
                .Where(e => e.Status == DocumentStatus.Approved &&
                            e.Classification == ExpenseClassification.Operating);

            if (filter.FromDate.HasValue)
                expQuery = expQuery.Where(e => e.ExpenseDate >= filter.FromDate.Value);
            if (filter.ToDate.HasValue)
                expQuery = expQuery.Where(e => e.ExpenseDate <= filter.ToDate.Value);
            if (filter.CategoryId.HasValue)
                expQuery = expQuery.Where(e => e.ExpenseCategoryId == filter.CategoryId.Value);
            if (filter.PaymentMethod.HasValue)
                expQuery = expQuery.Where(e => e.PaymentMethod == filter.PaymentMethod.Value);
            if (filter.AccountType.HasValue)
                expQuery = expQuery.Where(e => e.AccountType == filter.AccountType.Value);
            if (filter.BankAccountId.HasValue)
                expQuery = expQuery.Where(e => e.BankAccountId == filter.BankAccountId.Value);

            var expenses = await expQuery
                .Select(e => new
                {
                    e.Id,
                    e.ExpenseNumber,
                    e.ExpenseDate,
                    e.ExpenseCategoryId,
                    CategoryCode = e.ExpenseCategory.Code,
                    CategoryNameAr = e.ExpenseCategory.NameAr,
                    CategoryNameEn = e.ExpenseCategory.NameEn,
                    e.Amount,
                    e.PaymentMethod,
                    e.AccountType,
                    e.BankAccountId,
                    BankNameAr = e.BankAccount != null ? e.BankAccount.BankNameAr : null,
                    BankNameEn = e.BankAccount != null ? e.BankAccount.BankNameEn : null,
                    e.Beneficiary,
                    e.ReferenceNumber,
                    e.Notes,
                    e.CreatedAtUtc,
                    e.CreatedBy,
                    e.ApprovedAtUtc,
                    e.ApprovedBy,
                    e.RowVersion
                })
                .ToListAsync(ct);

            foreach (var e in expenses)
            {
                var accAr = e.AccountType == PaymentAccountType.MainCashTreasury
                    ? "الخزينة النقدية الرئيسية"
                    : (!string.IsNullOrWhiteSpace(e.BankNameAr) ? e.BankNameAr : "حساب بنكي");
                var accEn = e.AccountType == PaymentAccountType.MainCashTreasury
                    ? "Main Cash Treasury"
                    : (!string.IsNullOrWhiteSpace(e.BankNameEn) ? e.BankNameEn : "Bank Account");

                results.Add(new CanonicalOperatingExpenseItem(
                    SourceType: OperatingExpenseSourceType.Expense,
                    SourceId: e.Id,
                    DocumentNumber: e.ExpenseNumber,
                    ExpenseDate: e.ExpenseDate,
                    CategoryId: e.ExpenseCategoryId,
                    CategoryCode: e.CategoryCode,
                    CategoryNameAr: e.CategoryNameAr,
                    CategoryNameEn: e.CategoryNameEn,
                    Classification: ExpenseClassification.Operating,
                    Status: DocumentStatus.Approved,
                    Amount: RoundMoney(e.Amount),
                    PaymentMethod: e.PaymentMethod,
                    AccountType: e.AccountType,
                    BankAccountId: e.BankAccountId,
                    BankAccountNameAr: e.BankNameAr,
                    BankAccountNameEn: e.BankNameEn,
                    AccountNameAr: accAr,
                    AccountNameEn: accEn,
                    Beneficiary: e.Beneficiary,
                    ReferenceNumber: e.ReferenceNumber,
                    Notes: e.Notes,
                    VehicleId: null,
                    VehiclePlateNumber: null,
                    ResponsiblePersonType: null,
                    ResponsiblePersonId: null,
                    CreatedAtUtc: e.CreatedAtUtc,
                    CreatedBy: e.CreatedBy,
                    ApprovedAtUtc: e.ApprovedAtUtc,
                    ApprovedBy: e.ApprovedBy,
                    RowVersion: e.RowVersion));
            }
        }

        if (includeVouchers)
        {
            var vchQuery = db.FinancialVouchers.AsNoTracking()
                .Where(v => v.Status == DocumentStatus.Approved &&
                            v.VoucherType == FinancialVoucherType.ExpensePayment);

            if (filter.FromDate.HasValue)
                vchQuery = vchQuery.Where(v => v.VoucherDate >= filter.FromDate.Value);
            if (filter.ToDate.HasValue)
                vchQuery = vchQuery.Where(v => v.VoucherDate <= filter.ToDate.Value);
            if (filter.PaymentMethod.HasValue)
                vchQuery = vchQuery.Where(v => v.PaymentMethod == filter.PaymentMethod.Value);
            if (filter.AccountType.HasValue)
                vchQuery = vchQuery.Where(v => v.AccountType == filter.AccountType.Value);
            if (filter.BankAccountId.HasValue)
                vchQuery = vchQuery.Where(v => v.BankAccountId == filter.BankAccountId.Value);
            if (filter.CategoryId.HasValue)
            {
                var targetCat = (FinancialExpenseCategory)(filter.CategoryId.Value - VoucherCategoryIdOffset);
                vchQuery = targetCat == FinancialExpenseCategory.Other
                    ? vchQuery.Where(v => v.ExpenseCategory == FinancialExpenseCategory.Other || v.ExpenseCategory == null)
                    : vchQuery.Where(v => v.ExpenseCategory == targetCat);
            }

            var vouchers = await vchQuery
                .Select(v => new
                {
                    v.Id,
                    v.VoucherNumber,
                    v.VoucherDate,
                    v.ExpenseCategory,
                    v.Amount,
                    v.PaymentMethod,
                    v.AccountType,
                    v.BankAccountId,
                    BankNameAr = v.BankAccount != null ? v.BankAccount.BankNameAr : null,
                    BankNameEn = v.BankAccount != null ? v.BankAccount.BankNameEn : null,
                    RepNameAr = v.SalesRepresentative != null ? v.SalesRepresentative.NameAr : null,
                    RepNameEn = v.SalesRepresentative != null ? v.SalesRepresentative.NameEn : null,
                    EmpNameAr = v.Employee != null ? v.Employee.NameAr : null,
                    EmpNameEn = v.Employee != null ? v.Employee.NameEn : null,
                    v.SalesRepresentativeId,
                    v.EmployeeId,
                    v.Description,
                    v.Notes,
                    v.CreatedAtUtc,
                    v.CreatedBy,
                    v.ApprovedAtUtc,
                    v.ApprovedBy,
                    v.RowVersion
                })
                .ToListAsync(ct);

            foreach (var v in vouchers)
            {
                var cat = v.ExpenseCategory ?? FinancialExpenseCategory.Other;
                var catInfo = GetVoucherCategoryInfo(cat);

                var accAr = v.AccountType == PaymentAccountType.MainCashTreasury
                    ? "الخزينة النقدية الرئيسية"
                    : v.AccountType == PaymentAccountType.BankAccount
                        ? (!string.IsNullOrWhiteSpace(v.BankNameAr) ? v.BankNameAr : "حساب بنكي")
                        : "-";
                var accEn = v.AccountType == PaymentAccountType.MainCashTreasury
                    ? "Main Cash Treasury"
                    : v.AccountType == PaymentAccountType.BankAccount
                        ? (!string.IsNullOrWhiteSpace(v.BankNameEn) ? v.BankNameEn : "Bank Account")
                        : "-";

                var beneficiary = !string.IsNullOrWhiteSpace(v.RepNameAr)
                    ? v.RepNameAr!
                    : !string.IsNullOrWhiteSpace(v.EmpNameAr)
                        ? v.EmpNameAr!
                        : (!string.IsNullOrWhiteSpace(v.Description) ? v.Description : "-");

                var combinedNotes = !string.IsNullOrWhiteSpace(v.Description) && !string.IsNullOrWhiteSpace(v.Notes)
                    ? $"{v.Description} | {v.Notes}"
                    : (!string.IsNullOrWhiteSpace(v.Notes) ? v.Notes : v.Description);

                ResponsiblePersonType? personType = v.SalesRepresentativeId.HasValue
                    ? ResponsiblePersonType.SalesRepresentative
                    : v.EmployeeId.HasValue
                        ? ResponsiblePersonType.Employee
                        : null;
                int? personId = v.SalesRepresentativeId ?? v.EmployeeId;

                results.Add(new CanonicalOperatingExpenseItem(
                    SourceType: OperatingExpenseSourceType.ExpenseVoucher,
                    SourceId: v.Id,
                    DocumentNumber: v.VoucherNumber,
                    ExpenseDate: v.VoucherDate,
                    CategoryId: GetVoucherCategoryId(cat),
                    CategoryCode: catInfo.Code,
                    CategoryNameAr: catInfo.NameAr,
                    CategoryNameEn: catInfo.NameEn,
                    Classification: ExpenseClassification.Operating,
                    Status: DocumentStatus.Approved,
                    Amount: RoundMoney(v.Amount),
                    PaymentMethod: v.PaymentMethod,
                    AccountType: v.AccountType,
                    BankAccountId: v.BankAccountId,
                    BankAccountNameAr: v.BankNameAr,
                    BankAccountNameEn: v.BankNameEn,
                    AccountNameAr: accAr,
                    AccountNameEn: accEn,
                    Beneficiary: beneficiary,
                    ReferenceNumber: v.VoucherNumber,
                    Notes: combinedNotes,
                    VehicleId: null,
                    VehiclePlateNumber: null,
                    ResponsiblePersonType: personType,
                    ResponsiblePersonId: personId,
                    CreatedAtUtc: v.CreatedAtUtc,
                    CreatedBy: v.CreatedBy,
                    ApprovedAtUtc: v.ApprovedAtUtc,
                    ApprovedBy: v.ApprovedBy,
                    RowVersion: v.RowVersion));
            }
        }

        if (includeVehicleExpenses)
        {
            var vehQuery = db.VehicleExpenses.AsNoTracking()
                .Where(ve => ve.Status == DocumentStatus.Approved);

            if (filter.FromDate.HasValue)
                vehQuery = vehQuery.Where(ve => ve.ExpenseDate >= filter.FromDate.Value);
            if (filter.ToDate.HasValue)
                vehQuery = vehQuery.Where(ve => ve.ExpenseDate <= filter.ToDate.Value);
            if (filter.CategoryId.HasValue)
            {
                var targetCat = (VehicleExpenseCategoryType)(filter.CategoryId.Value - VehicleCategoryIdOffset);
                vehQuery = vehQuery.Where(ve => ve.CategoryType == targetCat);
            }

            var vehicleExpenses = await vehQuery
                .Select(ve => new
                {
                    ve.Id,
                    ve.ExpenseNumber,
                    ve.ExpenseDate,
                    ve.VehicleId,
                    PlateNumber = ve.Vehicle.PlateNumber,
                    ve.ResponsiblePersonType,
                    ve.ResponsiblePersonId,
                    ve.CategoryType,
                    ve.Amount,
                    ve.WeeklyCustodyId,
                    ve.SupplierName,
                    ve.ReceiptNumber,
                    ve.Description,
                    ve.Notes,
                    ve.CreatedAtUtc,
                    ve.CreatedBy,
                    ve.ApprovedAtUtc,
                    ve.ApprovedBy,
                    ve.RowVersion
                })
                .ToListAsync(ct);

            if (vehicleExpenses.Count > 0)
            {
                var repIds = vehicleExpenses
                    .Where(x => x.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative)
                    .Select(x => x.ResponsiblePersonId)
                    .Distinct()
                    .ToList();
                var empIds = vehicleExpenses
                    .Where(x => x.ResponsiblePersonType == ResponsiblePersonType.Employee)
                    .Select(x => x.ResponsiblePersonId)
                    .Distinct()
                    .ToList();

                var repLookup = repIds.Count > 0
                    ? await db.SalesRepresentatives.AsNoTracking()
                        .Where(r => repIds.Contains(r.Id))
                        .ToDictionaryAsync(r => r.Id, r => new { r.NameAr, r.NameEn }, ct)
                    : [];

                var empLookup = empIds.Count > 0
                    ? await db.Employees.AsNoTracking()
                        .Where(e => empIds.Contains(e.Id))
                        .ToDictionaryAsync(e => e.Id, e => new { e.NameAr, e.NameEn }, ct)
                    : [];

                foreach (var ve in vehicleExpenses)
                {
                    var catInfo = GetVehicleCategoryInfo(ve.CategoryType);

                    string? personName = null;
                    if (ve.ResponsiblePersonType == ResponsiblePersonType.SalesRepresentative &&
                        repLookup.TryGetValue(ve.ResponsiblePersonId, out var rep))
                    {
                        personName = rep.NameAr;
                    }
                    else if (ve.ResponsiblePersonType == ResponsiblePersonType.Employee &&
                             empLookup.TryGetValue(ve.ResponsiblePersonId, out var emp))
                    {
                        personName = emp.NameAr;
                    }

                    var beneficiary = !string.IsNullOrWhiteSpace(ve.SupplierName)
                        ? ve.SupplierName!
                        : !string.IsNullOrWhiteSpace(personName)
                            ? $"{personName} ({ve.PlateNumber})"
                            : ve.PlateNumber;

                    var accAr = ve.WeeklyCustodyId.HasValue ? "مصروف سيارة / عهدة" : "مصروف سيارة";
                    var accEn = ve.WeeklyCustodyId.HasValue ? "Vehicle Expense / Custody" : "Vehicle Expense";

                    var combinedNotes = !string.IsNullOrWhiteSpace(ve.Description) && !string.IsNullOrWhiteSpace(ve.Notes)
                        ? $"{ve.Description} | {ve.Notes}"
                        : (!string.IsNullOrWhiteSpace(ve.Notes) ? ve.Notes : ve.Description);

                    results.Add(new CanonicalOperatingExpenseItem(
                        SourceType: OperatingExpenseSourceType.VehicleExpense,
                        SourceId: ve.Id,
                        DocumentNumber: ve.ExpenseNumber,
                        ExpenseDate: ve.ExpenseDate,
                        CategoryId: GetVehicleCategoryId(ve.CategoryType),
                        CategoryCode: catInfo.Code,
                        CategoryNameAr: catInfo.NameAr,
                        CategoryNameEn: catInfo.NameEn,
                        Classification: ExpenseClassification.Operating,
                        Status: DocumentStatus.Approved,
                        Amount: RoundMoney(ve.Amount),
                        PaymentMethod: null,
                        AccountType: null,
                        BankAccountId: null,
                        BankAccountNameAr: null,
                        BankAccountNameEn: null,
                        AccountNameAr: accAr,
                        AccountNameEn: accEn,
                        Beneficiary: beneficiary,
                        ReferenceNumber: ve.ReceiptNumber,
                        Notes: combinedNotes,
                        VehicleId: ve.VehicleId,
                        VehiclePlateNumber: ve.PlateNumber,
                        ResponsiblePersonType: ve.ResponsiblePersonType,
                        ResponsiblePersonId: ve.ResponsiblePersonId,
                        CreatedAtUtc: ve.CreatedAtUtc,
                        CreatedBy: ve.CreatedBy,
                        ApprovedAtUtc: ve.ApprovedAtUtc,
                        ApprovedBy: ve.ApprovedBy,
                        RowVersion: ve.RowVersion));
                }
            }
        }

        return ApplyTextFiltersAndSort(results, filter);
    }

    public static IReadOnlyList<CanonicalOperatingExpenseItem> ApplyTextFiltersAndSort(
        IEnumerable<CanonicalOperatingExpenseItem> items,
        CanonicalOperatingExpenseFilter filter)
    {
        var query = items;

        if (!string.IsNullOrWhiteSpace(filter.Beneficiary))
        {
            var ben = filter.Beneficiary.Trim();
            query = query.Where(x =>
                x.Beneficiary.Contains(ben, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(x.VehiclePlateNumber) && x.VehiclePlateNumber.Contains(ben, StringComparison.OrdinalIgnoreCase)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(x =>
                x.DocumentNumber.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Beneficiary.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.CategoryNameAr.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.CategoryNameEn.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(x.ReferenceNumber) && x.ReferenceNumber.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(x.Notes) && x.Notes.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(x.VehiclePlateNumber) && x.VehiclePlateNumber.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var desc = filter.SortDescending;
        var ordered = (filter.SortBy ?? string.Empty).ToLowerInvariant() switch
        {
            "amount" => desc
                ? query.OrderByDescending(x => x.Amount).ThenByDescending(x => x.ExpenseDate).ThenBy(x => (int)x.SourceType).ThenByDescending(x => x.SourceId)
                : query.OrderBy(x => x.Amount).ThenBy(x => x.ExpenseDate).ThenBy(x => (int)x.SourceType).ThenBy(x => x.SourceId),
            "number" => desc
                ? query.OrderByDescending(x => x.DocumentNumber).ThenBy(x => (int)x.SourceType).ThenByDescending(x => x.SourceId)
                : query.OrderBy(x => x.DocumentNumber).ThenBy(x => (int)x.SourceType).ThenBy(x => x.SourceId),
            _ => desc
                ? query.OrderByDescending(x => x.ExpenseDate).ThenBy(x => (int)x.SourceType).ThenByDescending(x => x.SourceId)
                : query.OrderBy(x => x.ExpenseDate).ThenBy(x => (int)x.SourceType).ThenBy(x => x.SourceId)
        };

        return ordered.ToList();
    }

    private static decimal RoundMoney(decimal value) =>
        decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}
