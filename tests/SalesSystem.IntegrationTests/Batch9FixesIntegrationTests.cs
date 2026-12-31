using System.Net;
using System.Net.Http.Json;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Reports;
using SalesSystem.Contracts.Sales;
using Xunit;
using Xunit.Abstractions;

namespace SalesSystem.IntegrationTests;

public sealed class Batch9FixesIntegrationTests(SalesWebApplicationFactory factory, ITestOutputHelper output)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        output.WriteLine($"[ISOLATED DB CONNECTION] {factory.ConnectionString}");
        Assert.DoesNotContain("SalesManagementSystemDb", factory.ConnectionString, StringComparison.OrdinalIgnoreCase);
        await factory.ResetDatabaseAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SupplierStatement_IncludesApprovedPayments_AndItemLines_AndMatchesPartyBalances()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var (areaId, repId, whId, unitId, prodId, customerId, supplierId) = await SeedBasicEntitiesAsync(client);

        // Seed treasury cash
        var openV = await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 20000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Treasury open", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>();
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{openV!.Id}/approve", new ApproveDocumentRequest(openV.RowVersion)))
            .EnsureSuccessStatusCode();

        // Partial purchase invoice (10 @ 500 = 5,000, paid 1,000 at invoice time -> payable 4,000)
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplierId, null, today, whId, 0m, 0m, PurchasePaymentType.Partial, 1000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, "B9 purchase",
            [new PurchaseInvoiceLineRequest(prodId, null, unitId, 10m, 500m, 0m, null)], []));
        purResp.EnsureSuccessStatusCode();
        var pur = (await purResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // Standalone supplier payment (1,500)
        var payResp = await client.PostAsJsonAsync("api/v1/purchasing/payments", new CreateSupplierPaymentRequest(
            supplierId, pur.Id, null, today, 1500m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, "B9 standalone supplier payment"));
        payResp.EnsureSuccessStatusCode();
        var pay = (await payResp.Content.ReadFromJsonAsync<SupplierPaymentDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/payments/{pay.Id}/approve", new ApproveDocumentRequest(pay.RowVersion)))
            .EnsureSuccessStatusCode();

        // Query supplier account statement
        var stResp = await client.GetAsync($"api/v1/financial/statements/supplier?partyId={supplierId}&pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, stResp.StatusCode);
        var st = (await stResp.Content.ReadFromJsonAsync<AccountStatementDto>())!;

        // Must contain the approved standalone payment AND the purchase invoice with item lines + linked auto payment number
        Assert.Contains(st.Lines.Items, l => l.TransactionTypeLabel == "SupplierPayment" && l.Debit == 1500m);
        var invLine = Assert.Single(st.Lines.Items, l => l.TransactionTypeLabel == "PurchaseInvoice");
        Assert.NotNull(invLine.ItemLines);
        Assert.Single(invLine.ItemLines!);
        Assert.Equal(10m, invLine.ItemLines[0].Quantity);
        Assert.False(string.IsNullOrWhiteSpace(invLine.LinkedPaymentNumbers));

        // Compare statement closing balance against Party Balances report
        var pbResp = await client.GetAsync($"api/v1/reports/party-balances?partyType=Supplier&partyId={supplierId}");
        pbResp.EnsureSuccessStatusCode();
        var pb = (await pbResp.Content.ReadFromJsonAsync<PartyBalanceReportDto>())!;
        var pbRow = Assert.Single(pb.PagedRows.Items);

        Assert.Equal(2500m, st.ClosingBalance);
        Assert.Equal(st.ClosingBalance, pbRow.ClosingBalance);

        // Also check PDF & Excel export endpoints return 200 non-empty bytes
        var excelResp = await client.GetAsync($"api/v1/financial/statements/supplier/export/excel?partyId={supplierId}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        Assert.True((await excelResp.Content.ReadAsByteArrayAsync()).Length > 500);

        var pdfResp = await client.GetAsync($"api/v1/financial/statements/supplier/export/pdf?partyId={supplierId}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.True((await pdfResp.Content.ReadAsByteArrayAsync()).Length > 500);
    }

    [Fact]
    public async Task InactiveCustomerAndSupplier_BlockNewInvoices_AllowPaymentsAndCollections()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var (areaId, repId, whId, unitId, prodId, customerId, supplierId) = await SeedBasicEntitiesAsync(client);

        // Create approved purchase & sales invoices while active
        var pur = await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplierId, null, today, whId, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prodId, null, unitId, 10m, 100m, 0m, null)], []))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur!.Id}/approve", new ApproveDocumentRequest(pur.RowVersion))).EnsureSuccessStatusCode();

        var sale = await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customerId, repId, whId, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prodId, null, unitId, 5m, 200m, DiscountType.Percentage, 0m, null)], []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{sale!.Id}/approve", new ApproveDocumentRequest(sale.RowVersion))).EnsureSuccessStatusCode();

        // Deactivate customer & supplier
        var cust = (await client.GetFromJsonAsync<CustomerDto>($"api/v1/customers/{customerId}"))!;
        (await client.PutAsJsonAsync($"api/v1/customers/{customerId}", new UpdateCustomerRequest(
            cust.Code, cust.NameAr, cust.NameEn, cust.Phone, cust.Email, cust.AreaId, cust.DetailedAddress,
            cust.CreditLimit, cust.HasUnlimitedCredit, cust.SalesRepresentativeId ?? repId, false, cust.RowVersion))).EnsureSuccessStatusCode();

        var supp = (await client.GetFromJsonAsync<SupplierDto>($"api/v1/suppliers/{supplierId}"))!;
        (await client.PutAsJsonAsync($"api/v1/suppliers/{supplierId}", new UpdateSupplierRequest(
            supp.Code, supp.NameAr, supp.NameEn, supp.Phone, supp.Email, supp.AreaId, supp.DetailedAddress,
            false, supp.RowVersion))).EnsureSuccessStatusCode();

        // 1. New invoices MUST be blocked (400)
        var blockedSale = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customerId, repId, whId, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prodId, null, unitId, 1m, 200m, DiscountType.Percentage, 0m, null)], []));
        Assert.Equal(HttpStatusCode.BadRequest, blockedSale.StatusCode);

        var blockedPur = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplierId, null, today, whId, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prodId, null, unitId, 1m, 100m, 0m, null)], []));
        Assert.Equal(HttpStatusCode.BadRequest, blockedPur.StatusCode);

        // 2. Collections & supplier payments MUST be allowed (201)
        var colResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 200m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            customerId, sale.Id, null, null, "Collection from inactive customer", null));
        Assert.Equal(HttpStatusCode.Created, colResp.StatusCode);

        var payResp = await client.PostAsJsonAsync("api/v1/purchasing/payments", new CreateSupplierPaymentRequest(
            supplierId, pur.Id, null, today, 200m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, "Payment to inactive supplier"));
        Assert.Equal(HttpStatusCode.Created, payResp.StatusCode);

        // 3. Master Data Summary Customer report MUST show Inactive Customers = 1
        var summaryResp = await client.GetAsync("api/v1/reports/master-data-summary?summaryType=Customer");
        summaryResp.EnsureSuccessStatusCode();
        var summary = (await summaryResp.Content.ReadFromJsonAsync<MasterDataSummaryReportDto>())!;
        Assert.Contains(summary.MetricCards, c => c.LabelEn == "Inactive Customers" && c.Value == "1");
    }

    [Fact]
    public async Task EgyptianPhoneValidation_AcceptsValid_RejectsInvalid()
    {
        Assert.True(EgyptianPhoneValidator.IsValidOrEmpty(null));
        Assert.True(EgyptianPhoneValidator.IsValidOrEmpty(""));
        Assert.True(EgyptianPhoneValidator.IsValidOrEmpty("01012345678"));
        Assert.True(EgyptianPhoneValidator.IsValidOrEmpty("+201112345678"));
        Assert.True(EgyptianPhoneValidator.IsValidOrEmpty("01212345678"));
        Assert.True(EgyptianPhoneValidator.IsValidOrEmpty("01512345678"));
        Assert.True(EgyptianPhoneValidator.IsValidOrEmpty("0227945678"));
        Assert.True(EgyptianPhoneValidator.IsValidOrEmpty("034812345"));

        Assert.False(EgyptianPhoneValidator.IsValidOrEmpty("015987444103"));
        Assert.False(EgyptianPhoneValidator.IsValidOrEmpty("0215"));
        Assert.False(EgyptianPhoneValidator.IsValidOrEmpty("01312345678"));

        var client = await factory.CreateAuthenticatedClientAsync();
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "الدقي", "Dokki", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var badRep = await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "BAD-REP", "مندوب خاطئ", "Bad Rep", "0215", null, true));
        Assert.Equal(HttpStatusCode.BadRequest, badRep.StatusCode);

        var badSupp = await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "BAD-SUP", "مورد خاطئ", "Bad Supp", "015987444103", null, area!.Id, null, true));
        Assert.Equal(HttpStatusCode.BadRequest, badSupp.StatusCode);

        var goodSupp = await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "GOOD-SUP", "مورد صحيح", "Good Supp", "+201012345678", null, area.Id, null, true));
        Assert.Equal(HttpStatusCode.Created, goodSupp.StatusCode);
    }

    [Fact]
    public async Task DuplicateSalesRepresentativeCode_ReturnsLocalizedMessage_InArabicAndEnglish()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var first = await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "DUP-REP-99", "مندوب مكرر", "Duplicate Rep", "01012345678", null, true));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // 1. Request in English
        using (var reqEn = new HttpRequestMessage(HttpMethod.Post, "api/v1/sales-representatives")
        {
            Content = JsonContent.Create(new CreateSalesRepresentativeRequest(
                "DUP-REP-99", "مندوب مكرر 2", "Duplicate Rep 2", "01112345678", null, true))
        })
        {
            reqEn.Headers.AcceptLanguage.ParseAdd("en");
            var respEn = await client.SendAsync(reqEn);
            Assert.Equal(HttpStatusCode.Conflict, respEn.StatusCode);
            var errEn = (await respEn.Content.ReadFromJsonAsync<ApiError>())!;
            Assert.Equal("SalesRep.DuplicateCode", errEn.Code);
            Assert.Contains("DUP-REP-99", errEn.Message);
            Assert.Contains("already exists", errEn.Message, StringComparison.OrdinalIgnoreCase);
            output.WriteLine($"[EN] {errEn.Code}: {errEn.Message}");
        }

        // 2. Request in Arabic
        using (var reqAr = new HttpRequestMessage(HttpMethod.Post, "api/v1/sales-representatives")
        {
            Content = JsonContent.Create(new CreateSalesRepresentativeRequest(
                "DUP-REP-99", "مندوب مكرر 2", "Duplicate Rep 2", "01112345678", null, true))
        })
        {
            reqAr.Headers.AcceptLanguage.ParseAdd("ar");
            var respAr = await client.SendAsync(reqAr);
            Assert.Equal(HttpStatusCode.Conflict, respAr.StatusCode);
            var errAr = (await respAr.Content.ReadFromJsonAsync<ApiError>())!;
            Assert.Equal("SalesRep.DuplicateCode", errAr.Code);
            Assert.Contains("DUP-REP-99", errAr.Message);
            Assert.Contains("موجود بالفعل", errAr.Message);
            output.WriteLine($"[AR] {errAr.Code}: {errAr.Message}");
        }
    }

    private static async Task<(int AreaId, int RepId, int WhId, int UnitId, int ProdId, int CustomerId, int SupplierId)> SeedBasicEntitiesAsync(HttpClient client)
    {
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();
        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "B9-REP", "مندوب 9", "B9 Rep", "01012345678", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "B9-CUS", "عميل 9", "B9 Customer", "01112345678", null, area!.Id, "Maadi", 100000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "B9-SUP", "مورد 9", "B9 Supplier", "01212345678", null, area.Id, "Maadi", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("تصنيف 9", "B9 Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "B9-PRD", "صنف 9", "B9 Product", null, cat!.Id, unit!.Id, 200m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "B9-WH", "مخزن 9", "B9 Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        return (area.Id, rep.Id, wh!.Id, unit.Id, prod!.Id, customer!.Id, supplier!.Id);
    }
}
