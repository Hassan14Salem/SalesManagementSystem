using System.Net;
using System.Net.Http.Json;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Analytics;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Expenses;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Reports;
using SalesSystem.Contracts.Vehicles;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class ExpensesIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ExpenseCategories_Crud_SeededDefaults_AndDeleteProtection_Work()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // Seeded defaults include Rent, Salaries, Electricity, Water, Fuel, Vehicle Maintenance, Administrative Expenses
        var seeded = (await admin.GetFromJsonAsync<PagedResult<ExpenseCategoryDto>>("api/v1/expenses/categories?pageSize=50"))!;
        Assert.True(seeded.TotalCount >= 7);
        Assert.Contains(seeded.Items, c => c.Code == "EXP-RENT");
        Assert.Contains(seeded.Items, c => c.Code == "EXP-SAL");

        // Create & Update unused category -> Delete succeeds
        var createResp = await admin.PostAsJsonAsync("api/v1/expenses/categories", new CreateExpenseCategoryRequest(
            "EXP-TRV", "مصاريف سفر", "Travel Expenses", true));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = (await createResp.Content.ReadFromJsonAsync<ExpenseCategoryDto>())!;

        var updResp = await admin.PutAsJsonAsync($"api/v1/expenses/categories/{created.Id}", new UpdateExpenseCategoryRequest(
            "EXP-TRV", "سفر وانتقالات", "Business Travel", false, created.RowVersion));
        updResp.EnsureSuccessStatusCode();
        var updated = (await updResp.Content.ReadFromJsonAsync<ExpenseCategoryDto>())!;
        Assert.False(updated.IsActive);

        var delUnused = await admin.DeleteAsync($"api/v1/expenses/categories/{updated.Id}");
        delUnused.EnsureSuccessStatusCode();

        // Reactivate/use Rent category in a Draft Expense -> Delete category must fail 422
        var rentCat = seeded.Items.First(c => c.Code == "EXP-RENT");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var expCreate = await admin.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, today, 500m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury,
            null, "Building Owner", "INV-R1", "Monthly rent"));
        expCreate.EnsureSuccessStatusCode();

        var delUsed = await admin.DeleteAsync($"api/v1/expenses/categories/{rentCat.Id}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, delUsed.StatusCode);
    }

    [Fact]
    public async Task Expense_Approval_TreasuryAndBankPostings_Reversal_AndPermissions_Work()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var categories = (await admin.GetFromJsonAsync<PagedResult<ExpenseCategoryDto>>("api/v1/expenses/categories?pageSize=20"))!;
        var elecCat = categories.Items.First(c => c.Code == "EXP-ELEC");
        var fuelCat = categories.Items.First(c => c.Code == "EXP-FUEL");

        var bank = await (await admin.PostAsJsonAsync("api/v1/financial/bank-accounts", new CreateBankAccountRequest(
            "BNK-EXP", "بنك المصروفات", "Expense Bank", "999000999", null, "Main")))
            .Content.ReadFromJsonAsync<BankAccountDto>();

        // 1. Draft cash expense cannot be approved when MainCashTreasury is zero
        var cashDraft = await (await admin.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            elecCat.Id, null, today, 450m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury,
            null, "Power Authority", "EL-100", "January bill")))
            .Content.ReadFromJsonAsync<ExpenseDto>();

        var blockedApp = await admin.PostAsJsonAsync($"api/v1/expenses/{cashDraft!.Id}/approve",
            new ApproveDocumentRequest(cashDraft.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, blockedApp.StatusCode);

        // 2. Seed Main Cash Treasury opening balance (2000), then approve cash expense -> 1550
        var openV = await (await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 2000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Initial Cash", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>();
        (await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{openV!.Id}/approve", new ApproveDocumentRequest(openV.RowVersion)))
            .EnsureSuccessStatusCode();

        // Creator without Expenses.Approve gets 403 Forbidden
        var clerkClient = await factory.CreateUserClientAsync("expclerk", "Clerk@123",
            [Permissions.Expenses.View, Permissions.Expenses.Create], []);
        var forbiddenApp = await clerkClient.PostAsJsonAsync($"api/v1/expenses/{cashDraft.Id}/approve",
            new ApproveDocumentRequest(cashDraft.RowVersion));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenApp.StatusCode);

        var appResp = await admin.PostAsJsonAsync($"api/v1/expenses/{cashDraft.Id}/approve",
            new ApproveDocumentRequest(cashDraft.RowVersion));
        appResp.EnsureSuccessStatusCode();
        var approvedCash = (await appResp.Content.ReadFromJsonAsync<ExpenseDto>())!;
        Assert.Equal(DocumentStatus.Approved, approvedCash.Status);

        var treasuryMid = (await admin.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(1550m, treasuryMid.CurrentBalance);

        // Immutable once approved: Edit & Delete rejected
        var editBlocked = await admin.PutAsJsonAsync($"api/v1/expenses/{approvedCash.Id}", new UpdateExpenseRequest(
            elecCat.Id, today, 460m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null,
            "Power Authority", null, null, approvedCash.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, editBlocked.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"api/v1/expenses/{approvedCash.Id}")).StatusCode);

        // 3. Cancel approved expense reverses Treasury back to 2000 & creates Reversal FinancialTransaction
        var cancelResp = await admin.PostAsJsonAsync($"api/v1/expenses/{approvedCash.Id}/cancel",
            new CancelDocumentRequest(approvedCash.RowVersion, "Billed twice"));
        cancelResp.EnsureSuccessStatusCode();

        var treasuryRestored = (await admin.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(2000m, treasuryRestored.CurrentBalance);

        // 4. Bank expense works & guards BankAccount against delete (422)
        var bankExp = await (await admin.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            fuelCat.Id, null, today, 700m, PaymentMethod.BankTransfer, PaymentAccountType.BankAccount,
            bank!.Id, "Fleet Fuel Co", "FL-77", "Van fleet fuel")))
            .Content.ReadFromJsonAsync<ExpenseDto>();
        (await admin.PostAsJsonAsync($"api/v1/expenses/{bankExp!.Id}/approve", new ApproveDocumentRequest(bankExp.RowVersion)))
            .EnsureSuccessStatusCode();

        var bankAfter = (await admin.GetFromJsonAsync<BankAccountDto>($"api/v1/financial/bank-accounts/{bank.Id}"))!;
        Assert.Equal(-700m, bankAfter.CurrentBalance);

        var delBankBlocked = await admin.DeleteAsync($"api/v1/financial/bank-accounts/{bank.Id}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, delBankBlocked.StatusCode);
    }

    [Fact]
    public async Task ExpenseReport_DistinguishesOperatingVsPurchaseInventoryCost_WithoutDoubleCounting_AndExports()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Seed opening cash + Rent & Salaries + Purchase invoice with Capitalized Inventory Expense
        var openV = await (await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 10000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Initial Cash", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>();
        (await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{openV!.Id}/approve", new ApproveDocumentRequest(openV.RowVersion)))
            .EnsureSuccessStatusCode();

        var categories = (await admin.GetFromJsonAsync<PagedResult<ExpenseCategoryDto>>("api/v1/expenses/categories?pageSize=20"))!;
        var rentCat = categories.Items.First(c => c.Code == "EXP-RENT");
        var salCat = categories.Items.First(c => c.Code == "EXP-SAL");

        var exp1 = await (await admin.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, today, 1200m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury,
            null, "Mall Landlord", "R-01", "Office rent"))).Content.ReadFromJsonAsync<ExpenseDto>();
        (await admin.PostAsJsonAsync($"api/v1/expenses/{exp1!.Id}/approve", new ApproveDocumentRequest(exp1.RowVersion))).EnsureSuccessStatusCode();

        var exp2 = await (await admin.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            salCat.Id, null, today, 3000m, PaymentMethod.Cheque, PaymentAccountType.MainCashTreasury,
            null, "Staff Payroll", "S-01", "Salaries"))).Content.ReadFromJsonAsync<ExpenseDto>();
        (await admin.PostAsJsonAsync($"api/v1/expenses/{exp2!.Id}/approve", new ApproveDocumentRequest(exp2.RowVersion))).EnsureSuccessStatusCode();

        // Seed MasterData + Approved PurchaseInvoice with 250 Inventory Cost Freight + 50 Non-Inventory Fee
        var country = await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true))).Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true))).Content.ReadFromJsonAsync<CityDto>();
        var area = await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true))).Content.ReadFromJsonAsync<AreaDto>();
        var supplier = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest("SUP-EX", "مورد", "Carrier Supplier", "0101122334", null, area!.Id, "Maadi", true))).Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("مواد", "Goods", true))).Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true))).Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest("PRD-EX", "صنف", "Item", null, cat!.Id, unit!.Id, 100m, true, []))).Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest("WH-EX", "رئيسي", "Main", WarehouseType.Main, null, true))).Content.ReadFromJsonAsync<WarehouseDto>();

        var pinv = await (await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 10m, 50m, 0m, null)],
            [
                new PurchaseInvoiceExpenseRequest(PurchaseExpenseType.Transportation, "Freight inward", 250m, true),
                new PurchaseInvoiceExpenseRequest(PurchaseExpenseType.Other, "Handling misc", 50m, false)
            ]))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{pinv!.Id}/approve", new ApproveDocumentRequest(pinv.RowVersion))).EnsureSuccessStatusCode();

        // Full Report: Operating = 4200, PurchaseInventoryCost = 250, PurchaseNonInventory = 50 (NO double counting!)
        var fullReport = (await admin.GetFromJsonAsync<ExpenseReportDto>("api/v1/expenses/report"))!;
        Assert.Equal(4200m, fullReport.TotalOperatingExpenses);
        Assert.Equal(250m, fullReport.TotalPurchaseInventoryCostExpenses);
        Assert.Equal(50m, fullReport.TotalPurchaseNonInventoryExpenses);
        Assert.Equal(2, fullReport.OperatingExpenses.TotalCount);
        Assert.Equal(2, fullReport.PurchaseInvoiceExpenses.Count);

        // Filter by Beneficiary + PaymentMethod
        var filtered = (await admin.GetFromJsonAsync<ExpenseReportDto>("api/v1/expenses/report?beneficiary=Landlord&paymentMethod=1"))!;
        Assert.Equal(1200m, filtered.TotalOperatingExpenses);
        Assert.Single(filtered.OperatingExpenses.Items);

        // Exports return 200 non-empty Excel & PDF
        foreach (var path in new[]
                 {
                     "api/v1/expenses/export/excel",
                     "api/v1/expenses/export/pdf",
                     "api/v1/expenses/report/export/excel",
                     "api/v1/expenses/report/export/pdf"
                 })
        {
            var resp = await admin.GetAsync(path);
            resp.EnsureSuccessStatusCode();
            Assert.NotEmpty(await resp.Content.ReadAsByteArrayAsync());
        }
    }

    [Fact]
    public async Task ExpenseReport_ReconcilesWithDashboardAndReportsExpenses_AcrossAllThreeCanonicalSources()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fromDate = new DateOnly(today.Year, 1, 1);
        var toDate = new DateOnly(today.Year, 12, 31);

        // 1. Fund treasury + create Rep + Vehicle + Assignment
        var openV = (await (await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 100_000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, null, null, null, null, "Initial Cash", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{openV.Id}/approve", new ApproveDocumentRequest(openV.RowVersion))).EnsureSuccessStatusCode();

        var rep = (await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-E7", "رامي", "Ramy", "0101112233", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var veh = (await (await admin.PostAsJsonAsync("api/v1/vehicles", new CreateVehicleRequest(
            "و هـ 7", "Toyota", "Hiace", 2023, fromDate, 500_000m, "CH-E7", "EN-E7", 1000m, 1000m))).Content.ReadFromJsonAsync<VehicleDto>())!;
        (await admin.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            veh.Id, ResponsiblePersonType.SalesRepresentative, rep.Id, fromDate, 1000m, "OK"))).EnsureSuccessStatusCode();

        // 2. One approved Expense (1,200), one Draft Expense (999 excluded), one approved ExpensePayment voucher (8,000), one approved VehicleExpense (500)
        var categories = (await admin.GetFromJsonAsync<PagedResult<ExpenseCategoryDto>>("api/v1/expenses/categories?pageSize=20"))!;
        var elecCat = categories.Items.First(c => c.Code == "EXP-ELEC");

        var exp = (await (await admin.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            elecCat.Id, null, today, 1200m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "Power Co", "E-1", "Power Bill"))).Content.ReadFromJsonAsync<ExpenseDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/expenses/{exp.Id}/approve", new ApproveDocumentRequest(exp.RowVersion))).EnsureSuccessStatusCode();

        await admin.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            elecCat.Id, null, today, 999m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "Draft Co", "D-1", "Draft"));

        var vch = (await (await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, today, 8000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Salaries, null, null, null, null, "Payroll", null, rep.Id))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{vch.Id}/approve", new ApproveDocumentRequest(vch.RowVersion))).EnsureSuccessStatusCode();

        var vExp = (await (await admin.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh.Id, today, VehicleExpenseCategoryType.OilsAndFilters, 500m, 1100m, null, null, "Oil Shop", "OIL-1", "Oil change"))).Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/vehicle-expenses/{vExp.Id}/approve", new ApproveDocumentRequest(vExp.RowVersion))).EnsureSuccessStatusCode();

        // 3. Verify identical totals across all three reporting endpoints!
        var expMgmtReport = (await admin.GetFromJsonAsync<ExpenseReportDto>($"api/v1/expenses/report?fromDate={fromDate:yyyy-MM-dd}&toDate={toDate:yyyy-MM-dd}"))!;
        var reportsExp = (await admin.GetFromJsonAsync<ExpensesReportResponseDto>($"api/v1/reports/expenses?fromDate={fromDate:yyyy-MM-dd}&toDate={toDate:yyyy-MM-dd}"))!;
        var dash = (await admin.GetFromJsonAsync<DashboardAnalyticsDto>($"api/v1/analytics/dashboard?fromDate={fromDate:yyyy-MM-dd}&toDate={toDate:yyyy-MM-dd}"))!;

        Assert.Equal(9700m, expMgmtReport.TotalOperatingExpenses);
        Assert.Equal(3, expMgmtReport.OperatingExpenses.TotalCount);
        Assert.Equal(9700m, reportsExp.Summary.TotalOperatingExpenses);
        Assert.Equal(3, reportsExp.Summary.TotalCount);
        Assert.Equal(9700m, dash.Kpis.OperatingExpenses);
        Assert.Equal(9700m, expMgmtReport.CategoryBreakdown.Sum(b => b.TotalAmount));

        var vExpDto = Assert.Single(expMgmtReport.OperatingExpenses.Items, i => i.SourceType == OperatingExpenseSourceType.VehicleExpense);
        Assert.Null(vExpDto.PaymentMethod);
        Assert.Null(vExpDto.AccountType);
        Assert.Equal("Vehicle Expense", vExpDto.SourceAccountLabelEn);

        // SourceType filter = ExpenseVoucher only -> 8,000
        var vchOnly = (await admin.GetFromJsonAsync<ExpenseReportDto>($"api/v1/expenses/report?fromDate={fromDate:yyyy-MM-dd}&toDate={toDate:yyyy-MM-dd}&sourceType=2"))!;
        Assert.Equal(8000m, vchOnly.TotalOperatingExpenses);
        Assert.Single(vchOnly.OperatingExpenses.Items);

        // Exports generate valid files
        var xl = await admin.GetAsync($"api/v1/expenses/report/export/excel?fromDate={fromDate:yyyy-MM-dd}&toDate={toDate:yyyy-MM-dd}&lang=en");
        xl.EnsureSuccessStatusCode();
        Assert.NotEmpty(await xl.Content.ReadAsByteArrayAsync());

        var pdf = await admin.GetAsync($"api/v1/expenses/report/export/pdf?fromDate={fromDate:yyyy-MM-dd}&toDate={toDate:yyyy-MM-dd}&lang=ar");
        pdf.EnsureSuccessStatusCode();
        Assert.NotEmpty(await pdf.Content.ReadAsByteArrayAsync());
    }
}
