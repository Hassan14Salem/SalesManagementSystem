using SalesSystem.Application.Modules.Expenses;
using SalesSystem.Contracts.Enums;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class CanonicalOperatingExpenseTests
{
    [Fact]
    public void CategoryIds_NeverCollideAcrossExpenseVouchersAndVehicleExpenses()
    {
        var usedIds = new HashSet<int>();

        // 1. Simulate standard ExpenseCategories IDs 1..100
        for (var i = 1; i <= 100; i++)
            Assert.True(usedIds.Add(i));

        // 2. All 9 FinancialExpenseCategory enum values
        var voucherCats = Enum.GetValues<FinancialExpenseCategory>();
        Assert.Equal(9, voucherCats.Length);
        foreach (var cat in voucherCats)
        {
            var id = CanonicalOperatingExpenseQuery.GetVoucherCategoryId(cat);
            Assert.True(id >= CanonicalOperatingExpenseQuery.VoucherCategoryIdOffset);
            Assert.True(usedIds.Add(id), $"Collision for voucher category {cat}");

            var info = CanonicalOperatingExpenseQuery.GetVoucherCategoryInfo(cat);
            Assert.False(string.IsNullOrWhiteSpace(info.Code));
            Assert.False(string.IsNullOrWhiteSpace(info.NameAr));
            Assert.False(string.IsNullOrWhiteSpace(info.NameEn));
        }

        // 3. All 8 VehicleExpenseCategoryType enum values
        var vehicleCats = Enum.GetValues<VehicleExpenseCategoryType>();
        Assert.Equal(8, vehicleCats.Length);
        foreach (var cat in vehicleCats)
        {
            var id = CanonicalOperatingExpenseQuery.GetVehicleCategoryId(cat);
            Assert.True(id >= CanonicalOperatingExpenseQuery.VehicleCategoryIdOffset);
            Assert.True(usedIds.Add(id), $"Collision for vehicle category {cat}");

            var info = CanonicalOperatingExpenseQuery.GetVehicleCategoryInfo(cat);
            Assert.False(string.IsNullOrWhiteSpace(info.Code));
            Assert.False(string.IsNullOrWhiteSpace(info.NameAr));
            Assert.False(string.IsNullOrWhiteSpace(info.NameEn));
        }
    }

    [Fact]
    public void ApplyTextFiltersAndSort_FiltersCaseInsensitively_AndSortsDeterministically()
    {
        var items = new[]
        {
            BuildItem(OperatingExpenseSourceType.Expense, 1, "EXP-001", new DateOnly(2026, 12, 1), 1000.1234m, "Office Landlord", "Rent dec"),
            BuildItem(OperatingExpenseSourceType.ExpenseVoucher, 2, "PAY-001", new DateOnly(2026, 12, 1), 15000.50m, "Ramy Rep", "Salary Dec"),
            BuildItem(OperatingExpenseSourceType.VehicleExpense, 3, "VEXP-001", new DateOnly(2026, 11, 29), 500.25m, "Gas Station", "Fuel van", plate: "أ ب ج 123")
        };

        // 1. Default sort: ExpenseDate DESC, then SourceType ASC, SourceId DESC
        var sorted = CanonicalOperatingExpenseQuery.ApplyTextFiltersAndSort(items, new CanonicalOperatingExpenseFilter());
        Assert.Equal(3, sorted.Count);
        Assert.Equal("EXP-001", sorted[0].DocumentNumber);
        Assert.Equal("PAY-001", sorted[1].DocumentNumber);
        Assert.Equal("VEXP-001", sorted[2].DocumentNumber);

        // 2. Sort by Amount DESC
        var byAmt = CanonicalOperatingExpenseQuery.ApplyTextFiltersAndSort(items, new CanonicalOperatingExpenseFilter(SortBy: "amount", SortDescending: true));
        Assert.Equal("PAY-001", byAmt[0].DocumentNumber);
        Assert.Equal(15000.50m, byAmt[0].Amount);

        // 3. Beneficiary filter matches vehicle plate or beneficiary name
        var byPlate = CanonicalOperatingExpenseQuery.ApplyTextFiltersAndSort(items, new CanonicalOperatingExpenseFilter(Beneficiary: "أ ب ج"));
        Assert.Single(byPlate);
        Assert.Equal("VEXP-001", byPlate[0].DocumentNumber);

        // 4. Search filter matches Notes
        var bySearch = CanonicalOperatingExpenseQuery.ApplyTextFiltersAndSort(items, new CanonicalOperatingExpenseFilter(Search: "salary"));
        Assert.Single(bySearch);
        Assert.Equal("PAY-001", bySearch[0].DocumentNumber);
    }

    private static CanonicalOperatingExpenseItem BuildItem(
        OperatingExpenseSourceType src,
        int id,
        string docNum,
        DateOnly dt,
        decimal amt,
        string ben,
        string notes,
        string? plate = null) =>
        new(
            SourceType: src,
            SourceId: id,
            DocumentNumber: docNum,
            ExpenseDate: dt,
            CategoryId: 1,
            CategoryCode: "CAT",
            CategoryNameAr: "فئة",
            CategoryNameEn: "Category",
            Classification: ExpenseClassification.Operating,
            Status: DocumentStatus.Approved,
            Amount: amt,
            PaymentMethod: src == OperatingExpenseSourceType.VehicleExpense ? null : PaymentMethod.Cash,
            AccountType: src == OperatingExpenseSourceType.VehicleExpense ? null : PaymentAccountType.MainCashTreasury,
            BankAccountId: null,
            BankAccountNameAr: null,
            BankAccountNameEn: null,
            AccountNameAr: "حساب",
            AccountNameEn: "Account",
            Beneficiary: ben,
            ReferenceNumber: null,
            Notes: notes,
            VehicleId: plate is null ? null : 1,
            VehiclePlateNumber: plate,
            ResponsiblePersonType: null,
            ResponsiblePersonId: null,
            CreatedAtUtc: DateTimeOffset.UtcNow,
            CreatedBy: "admin",
            ApprovedAtUtc: DateTimeOffset.UtcNow,
            ApprovedBy: "admin",
            RowVersion: []);
}
