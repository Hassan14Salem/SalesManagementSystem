using System.Net.Http.Json;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class AccountStatementUnifiedIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record Fixtures(
        int MainWarehouseId,
        int CustomerId,
        int SupplierId,
        int ProductId,
        int BaseUnitId,
        int RepId);

    private async Task<Fixtures> SetupTestDataAsync(HttpClient admin)
    {
        var country = await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "الجيزة", "Giza", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "الدقي", "Dokki", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-STMT-1", "مندوب كشف الحساب", "Statement Rep", "01055555555", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-STMT-1", "عميل كشف الحساب", "Statement Customer", "01011122233", null, area!.Id, "Dokki St", 0m, true, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-STMT-1", "مورد كشف الحساب", "Statement Supplier", "01099988877", null, area.Id, "Dokki St", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("أجهزة", "Electronics", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-STMT-1", "صنف تجريبي", "Test Product", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var mainWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-STMT-MAIN", "المستودع الرئيسي", "Main Wh", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Fund Main Cash Treasury with 100,000 for purchasing and payments
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fundResp = await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 100_000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, "OB-100K", "Fund treasury for tests", null));
        fundResp.EnsureSuccessStatusCode();
        var fundVoucher = (await fundResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        var appFund = await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{fundVoucher.Id}/approve",
            new ApproveDocumentRequest(fundVoucher.RowVersion));
        appFund.EnsureSuccessStatusCode();

        return new Fixtures(mainWh!.Id, customer!.Id, supplier!.Id, prod!.Id, unit.Id, rep!.Id);
    }

    [Fact]
    public async Task CustomerAccountStatement_Section5BusinessExample_ProducesExactFiguresAcrossEndpoints()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SetupTestDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // First stock the warehouse with inventory so we can sell:
        // Purchase 100 units @ 500 Cash = 50,000
        var stockPurchResp = await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Cash, 50_000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 100m, 500m, 0m, null)],
            []));
        stockPurchResp.EnsureSuccessStatusCode();
        var stockPurch = (await stockPurchResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        var appStock = await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{stockPurch.Id}/approve",
            new ApproveDocumentRequest(stockPurch.RowVersion));
        appStock.EnsureSuccessStatusCode();

        // SECTION 5 BUSINESS EXAMPLE:
        // 1. Cash Invoice = 10,000 (10 units @ 1000, Paid = 10,000)
        var cashInvResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Cash, 10_000m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 10m, 1000m, DiscountType.FixedAmount, 0m, null)],
            []));
        cashInvResp.EnsureSuccessStatusCode();
        var cashInv = (await cashInvResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{cashInv.Id}/approve", new ApproveDocumentRequest(cashInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // 2. Credit Invoice = 2,000 (2 units @ 1000, Paid = 0)
        var credInvResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 2m, 1000m, DiscountType.FixedAmount, 0m, null)],
            []));
        credInvResp.EnsureSuccessStatusCode();
        var credInv = (await credInvResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{credInv.Id}/approve", new ApproveDocumentRequest(credInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Partial Payment Invoice = 3,000 (3 units @ 1000, Paid at invoice = 1,500)
        var partInvResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Partial, 1_500m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 3m, 1000m, DiscountType.FixedAmount, 0m, null)],
            []));
        partInvResp.EnsureSuccessStatusCode();
        var partInv = (await partInvResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{partInv.Id}/approve", new ApproveDocumentRequest(partInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // VERIFICATION:
        // A. Sales Management Summary Endpoint
        var salesSummary = (await admin.GetFromJsonAsync<AccountStatementSummaryDto>(
            $"api/v1/sales/customers/statement-summary?partyId={fx.CustomerId}"))!;

        Assert.Equal(0m, salesSummary.OpeningBalance);
        Assert.Equal(15_000m, salesSummary.TotalDebit);
        Assert.Equal(11_500m, salesSummary.TotalCredit);
        Assert.Equal(0m, salesSummary.TotalReturns);
        Assert.Equal(3_500m, salesSummary.ClosingBalance);

        // B. Financial Management Summary Endpoint (Must match exactly)
        var finSummary = (await admin.GetFromJsonAsync<AccountStatementSummaryDto>(
            $"api/v1/financial/statements/customer/summary?partyId={fx.CustomerId}"))!;

        Assert.Equal(salesSummary.OpeningBalance, finSummary.OpeningBalance);
        Assert.Equal(salesSummary.TotalDebit, finSummary.TotalDebit);
        Assert.Equal(salesSummary.TotalCredit, finSummary.TotalCredit);
        Assert.Equal(salesSummary.TotalReturns, finSummary.TotalReturns);
        Assert.Equal(salesSummary.ClosingBalance, finSummary.ClosingBalance);

        // C. Detailed Account Statement Endpoint
        var detailedStmt = (await admin.GetFromJsonAsync<AccountStatementDto>(
            $"api/v1/financial/statements/customer?partyId={fx.CustomerId}&pageSize=50"))!;

        Assert.Equal(0m, detailedStmt.OpeningBalance);
        Assert.Equal(15_000m, detailedStmt.TotalDebits);
        Assert.Equal(11_500m, detailedStmt.TotalCredits);
        Assert.Equal(0m, detailedStmt.TotalReturns);
        Assert.Equal(3_500m, detailedStmt.ClosingBalance);
        Assert.Equal(3_500m, detailedStmt.Lines.Items[^1].RunningBalance);
    }

    [Fact]
    public async Task SupplierAccountStatement_Section6BusinessExample_ProducesExactFiguresAcrossEndpoints()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SetupTestDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Create a dedicated supplier for Section 6 clean test
        var area = (await admin.GetFromJsonAsync<PagedResult<AreaDto>>("api/v1/areas"))!.Items[0];
        var supplier = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-SEC6", "مورد المثال", "Sec6 Supplier", "0100000000", null, area.Id, "St", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        // SECTION 6 BUSINESS EXAMPLE:
        // 1. Cash Purchase = 10,000 (10 units @ 1000, Paid = 10,000)
        var cashPurchResp = await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Cash, 10_000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 10m, 1000m, 0m, null)],
            []));
        cashPurchResp.EnsureSuccessStatusCode();
        var cashPurch = (await cashPurchResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{cashPurch.Id}/approve", new ApproveDocumentRequest(cashPurch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 2. Credit Purchase = 2,000 (2 units @ 1000, Paid = 0)
        var credPurchResp = await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 2m, 1000m, 0m, null)],
            []));
        credPurchResp.EnsureSuccessStatusCode();
        var credPurch = (await credPurchResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{credPurch.Id}/approve", new ApproveDocumentRequest(credPurch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Partial Payment Purchase = 3,000 (3 units @ 1000, Paid at invoice = 1,500)
        var partPurchResp = await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Partial, 1_500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 3m, 1000m, 0m, null)],
            []));
        partPurchResp.EnsureSuccessStatusCode();
        var partPurch = (await partPurchResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{partPurch.Id}/approve", new ApproveDocumentRequest(partPurch.RowVersion)))
            .EnsureSuccessStatusCode();

        // VERIFICATION:
        // A. Purchasing Management Summary Endpoint
        var purchSummary = (await admin.GetFromJsonAsync<AccountStatementSummaryDto>(
            $"api/v1/purchasing/suppliers/statement-summary?partyId={supplier.Id}"))!;

        Assert.Equal(0m, purchSummary.OpeningBalance);
        Assert.Equal(15_000m, purchSummary.TotalCredit);
        Assert.Equal(11_500m, purchSummary.TotalDebit);
        Assert.Equal(0m, purchSummary.TotalReturns);
        Assert.Equal(3_500m, purchSummary.ClosingBalance);

        // B. Financial Management Summary Endpoint (Must match exactly)
        var finSummary = (await admin.GetFromJsonAsync<AccountStatementSummaryDto>(
            $"api/v1/financial/statements/supplier/summary?partyId={supplier.Id}"))!;

        Assert.Equal(purchSummary.OpeningBalance, finSummary.OpeningBalance);
        Assert.Equal(purchSummary.TotalCredit, finSummary.TotalCredit);
        Assert.Equal(purchSummary.TotalDebit, finSummary.TotalDebit);
        Assert.Equal(purchSummary.TotalReturns, finSummary.TotalReturns);
        Assert.Equal(purchSummary.ClosingBalance, finSummary.ClosingBalance);

        // C. Detailed Account Statement Endpoint
        var detailedStmt = (await admin.GetFromJsonAsync<AccountStatementDto>(
            $"api/v1/financial/statements/supplier?partyId={supplier.Id}&pageSize=50"))!;

        Assert.Equal(0m, detailedStmt.OpeningBalance);
        Assert.Equal(15_000m, detailedStmt.TotalCredits);
        Assert.Equal(11_500m, detailedStmt.TotalDebits);
        Assert.Equal(0m, detailedStmt.TotalReturns);
        Assert.Equal(3_500m, detailedStmt.ClosingBalance);
        Assert.Equal(3_500m, detailedStmt.Lines.Items[^1].RunningBalance);
    }

    [Fact]
    public async Task SupplierReturn_ThreeCases_Section4_FollowExactAccountingRules()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SetupTestDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var area = (await admin.GetFromJsonAsync<PagedResult<AreaDto>>("api/v1/areas"))!.Items[0];

        // --- CASE 1: Return on credit purchase reduces payable debt ---
        var supCase1 = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-CASE1", "مورد حالة 1", "Case 1 Supplier", "0101111111", null, area.Id, "St", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        // Credit purchase 10,000 (10 units @ 1000)
        var inv1 = await (await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supCase1!.Id, null, today, fx.MainWarehouseId, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 10m, 1000m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{inv1!.Id}/approve", new ApproveDocumentRequest(inv1.RowVersion)))
            .EnsureSuccessStatusCode();

        // Return 2 units @ 1000 = 2,000
        var ret1 = await (await admin.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            inv1.Id, null, today, "Return 2 units", null,
            [new PurchaseReturnLineRequest(inv1.Lines[0].Id, 2m, StockStatus.Available, null, null)])))
            .Content.ReadFromJsonAsync<PurchaseReturnDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/purchasing/returns/{ret1!.Id}/approve", new ApproveDocumentRequest(ret1.RowVersion)))
            .EnsureSuccessStatusCode();

        var sumCase1 = (await admin.GetFromJsonAsync<AccountStatementSummaryDto>(
            $"api/v1/purchasing/suppliers/statement-summary?partyId={supCase1.Id}"))!;

        // Rule: Return is in Total Returns AND Total Debit; Closing = Opening(0) + TotalCredit(10,000) - TotalDebit(2,000) = 8,000
        Assert.Equal(10_000m, sumCase1.TotalCredit);
        Assert.Equal(2_000m, sumCase1.TotalDebit);
        Assert.Equal(2_000m, sumCase1.TotalReturns);
        Assert.Equal(8_000m, sumCase1.ClosingBalance);

        // --- CASE 2: Return on fully paid purchase creates refund receivable (negative balance) ---
        var supCase2 = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-CASE2", "مورد حالة 2", "Case 2 Supplier", "0102222222", null, area.Id, "St", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        // Cash purchase 5,000 (5 units @ 1000, paid 5,000)
        var inv2 = await (await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supCase2!.Id, null, today, fx.MainWarehouseId, 0m, 0m, PurchasePaymentType.Cash, 5_000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 5m, 1000m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{inv2!.Id}/approve", new ApproveDocumentRequest(inv2.RowVersion)))
            .EnsureSuccessStatusCode();

        // Return 2 units @ 1000 = 2,000
        var ret2 = await (await admin.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            inv2.Id, null, today, "Return on cash invoice", null,
            [new PurchaseReturnLineRequest(inv2.Lines[0].Id, 2m, StockStatus.Available, null, null)])))
            .Content.ReadFromJsonAsync<PurchaseReturnDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/purchasing/returns/{ret2!.Id}/approve", new ApproveDocumentRequest(ret2.RowVersion)))
            .EnsureSuccessStatusCode();

        var sumCase2 = (await admin.GetFromJsonAsync<AccountStatementSummaryDto>(
            $"api/v1/purchasing/suppliers/statement-summary?partyId={supCase2.Id}"))!;

        // Rule: Credit = 5,000, Debit = 5,000 (payment) + 2,000 (return) = 7,000; Closing = 5,000 - 7,000 = -2,000 (Debit balance/Refund receivable)
        Assert.Equal(5_000m, sumCase2.TotalCredit);
        Assert.Equal(7_000m, sumCase2.TotalDebit);
        Assert.Equal(2_000m, sumCase2.TotalReturns);
        Assert.Equal(-2_000m, sumCase2.ClosingBalance);

        // --- CASE 3: Supplier refund received restores debit balance ---
        // Supplier pays back the 2,000 refund to company treasury
        var voucherCreateResp = await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.SupplierRefund, null, today, 2_000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, supCase2.Id, "SR-2K", "Received supplier refund", null));
        if (!voucherCreateResp.IsSuccessStatusCode)
        {
            var err = await voucherCreateResp.Content.ReadAsStringAsync();
            Assert.Fail($"Create refund voucher failed with {voucherCreateResp.StatusCode}: {err}");
        }
        var refundVoucher = (await voucherCreateResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        var appRefundResp = await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{refundVoucher.Id}/approve", new ApproveDocumentRequest(refundVoucher.RowVersion));
        if (!appRefundResp.IsSuccessStatusCode)
        {
            var err = await appRefundResp.Content.ReadAsStringAsync();
            Assert.Fail($"Approve refund failed with {appRefundResp.StatusCode}: {err}");
        }

        var sumCase3 = (await admin.GetFromJsonAsync<AccountStatementSummaryDto>(
            $"api/v1/purchasing/suppliers/statement-summary?partyId={supCase2.Id}"))!;

        // Rule: Supplier refund increases Total Credit to 7,000; Total Debit is 7,000; Closing = 0
        Assert.Equal(7_000m, sumCase3.TotalCredit);
        Assert.Equal(7_000m, sumCase3.TotalDebit);
        Assert.Equal(2_000m, sumCase3.TotalReturns);
        Assert.Equal(0m, sumCase3.ClosingBalance);
    }

    [Fact]
    public async Task CustomerAccountStatement_SalesReturnAndRefund_CalculatesCorrectDebitAndReturns()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SetupTestDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var area = (await admin.GetFromJsonAsync<PagedResult<AreaDto>>("api/v1/areas"))!.Items[0];
        var rep = (await admin.GetFromJsonAsync<PagedResult<SalesRepresentativeDto>>("api/v1/sales-representatives"))!.Items[0];

        var cust = await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-RET-1", "عميل مرتجع", "Return Customer", "0103333333", null, area.Id, "St", 0m, true, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // 1. Stock inventory
        var stockPurchResp = await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Cash, 20_000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 20m, 500m, 0m, null)], []));
        var stockPurch = (await stockPurchResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{stockPurch.Id}/approve", new ApproveDocumentRequest(stockPurch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 2. Cash Sale 5 units @ 1000 = 5,000 (Paid 5,000)
        var cashSale = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust!.Id, rep.Id, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Cash, 5_000m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 5m, 1000m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{cashSale!.Id}/approve", new ApproveDocumentRequest(cashSale.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Credit Sale 3 units @ 1000 = 3,000 (Paid 0)
        var credSale = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, rep.Id, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 3m, 1000m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{credSale!.Id}/approve", new ApproveDocumentRequest(credSale.RowVersion)))
            .EnsureSuccessStatusCode();

        // 4. Sales Return 1 unit from cash sale = 1,000 (creates RefundPayable 1,000)
        var sret = await (await admin.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            cashSale.Id, null, null, today, "Customer return", null,
            [new SalesReturnLineRequest(cashSale.Lines[0].Id, 1m, StockStatus.Available, null, null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/sales/returns/{sret!.Id}/approve", new ApproveDocumentRequest(sret.RowVersion)))
            .EnsureSuccessStatusCode();

        // 5. Customer Refund voucher 400 paid to customer
        var refundVoucher = await (await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerRefund, null, today, 400m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            cust.Id, null, null, "CRF-400", "Refund partial cash return", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>();
        (await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{refundVoucher!.Id}/approve", new ApproveDocumentRequest(refundVoucher.RowVersion)))
            .EnsureSuccessStatusCode();

        // Verification:
        // Total Debit = Invoices (5,000 + 3,000 = 8,000) + Customer Refund (400) = 8,400
        // Total Credit = Actual collections (5,000 from cash invoice) = 5,000
        // Total Returns = 1,000
        // Closing Balance = Opening(0) + Debit(8,400) - Credit(5,000) - Returns(1,000) = 2,400
        var summary = (await admin.GetFromJsonAsync<AccountStatementSummaryDto>(
            $"api/v1/sales/customers/statement-summary?partyId={cust.Id}"))!;

        Assert.Equal(0m, summary.OpeningBalance);
        Assert.Equal(8_400m, summary.TotalDebit);
        Assert.Equal(5_000m, summary.TotalCredit);
        Assert.Equal(1_000m, summary.TotalReturns);
        Assert.Equal(2_400m, summary.ClosingBalance);
    }
}
