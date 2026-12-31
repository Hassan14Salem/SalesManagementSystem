using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Expenses;
using SalesSystem.Contracts.Analytics;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Expenses;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using SalesSystem.Contracts.Vehicles;
using SalesSystem.Infrastructure.Persistence;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class AnalyticsIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AnalyticsDashboard_UnauthorizedRequest_Returns401()
    {
        var anonymousClient = factory.CreateClient();

        var response = await anonymousClient.GetAsync("api/v1/analytics/dashboard");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var excelResponse = await anonymousClient.GetAsync("api/v1/analytics/export/excel");
        Assert.Equal(HttpStatusCode.Unauthorized, excelResponse.StatusCode);

        var pdfResponse = await anonymousClient.GetAsync("api/v1/analytics/export/pdf?lang=en");
        Assert.Equal(HttpStatusCode.Unauthorized, pdfResponse.StatusCode);
    }

    [Fact]
    public async Task AnalyticsDashboard_EmptyDatabase_ReturnsDefaultKpisAndEmptyCollections()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("api/v1/analytics/dashboard");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<DashboardAnalyticsDto>();
        Assert.NotNull(result);
        Assert.NotNull(result.Kpis);
        Assert.NotNull(result.MonthlyTrends);
        Assert.NotNull(result.TopRepresentatives);
        Assert.NotNull(result.TopCustomers);
        Assert.NotNull(result.TopProducts);
        Assert.NotNull(result.LowPerformingProducts);
        Assert.NotNull(result.CategorySales);
        Assert.NotNull(result.WarehouseSales);
        Assert.NotNull(result.ExpenseBreakdown);
        Assert.NotNull(result.InventoryAnalysis);
        Assert.NotNull(result.CustomerCreditRisk);

        // All KPI amounts should be zero when no data exists
        Assert.Equal(0m, result.Kpis.TotalSales);
        Assert.Equal(0m, result.Kpis.GrossProfit);
        Assert.Equal(0m, result.Kpis.NetProfit);
        Assert.Equal(0m, result.Kpis.OperatingExpenses);
        Assert.Equal(0m, result.Kpis.CustomerReceivables);
        Assert.Equal(0m, result.Kpis.SupplierPayables);
        Assert.Equal(0m, result.Kpis.InventoryValue);
        Assert.Equal(0m, result.Kpis.BankBalances);

        // Empty collections
        Assert.Empty(result.TopRepresentatives);
        Assert.Empty(result.TopCustomers);
        Assert.Empty(result.TopProducts);
        Assert.Empty(result.LowPerformingProducts);
        Assert.Empty(result.CategorySales);
        Assert.Empty(result.WarehouseSales);
        Assert.Empty(result.ExpenseBreakdown);
    }

    [Fact]
    public async Task AnalyticsDashboard_InvalidFilters_ReturnsBadRequest()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Invalid date range: FromDate > ToDate
        var dateResp = await client.GetAsync("api/v1/analytics/dashboard?fromDate=2026-12-31&toDate=2026-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, dateResp.StatusCode);

        // 2. Invalid financial year: < 2000
        var yearResp = await client.GetAsync("api/v1/analytics/dashboard?financialYear=1995");
        Assert.Equal(HttpStatusCode.BadRequest, yearResp.StatusCode);

        // 3. Invalid financial year: > 2100
        var futureYearResp = await client.GetAsync("api/v1/analytics/dashboard?financialYear=2150");
        Assert.Equal(HttpStatusCode.BadRequest, futureYearResp.StatusCode);
    }

    [Fact]
    public async Task ExportDashboard_ExcelAndPdf_GenerateValidBinaryFiles()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Excel Export
        var excelResp = await client.GetAsync("api/v1/analytics/export/excel");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excelResp.Content.Headers.ContentType?.MediaType);
        var excelBytes = await excelResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(excelBytes);

        // 2. PDF Export (Arabic RTL)
        var pdfArResp = await client.GetAsync("api/v1/analytics/export/pdf?lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfArResp.StatusCode);
        Assert.Equal("application/pdf", pdfArResp.Content.Headers.ContentType?.MediaType);
        var pdfArBytes = await pdfArResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfArBytes);

        // 3. PDF Export (English LTR)
        var pdfEnResp = await client.GetAsync("api/v1/analytics/export/pdf?lang=en");
        Assert.Equal(HttpStatusCode.OK, pdfEnResp.StatusCode);
        Assert.Equal("application/pdf", pdfEnResp.Content.Headers.ContentType?.MediaType);
        var pdfEnBytes = await pdfEnResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfEnBytes);
    }

    [Fact]
    public async Task EndToEnd_DashboardAnalytics_CalculatesKpis_Trends_Profit_AndRankingsCorrectly()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Master Data Setup
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-AN-01", "خالد يوسف", "Khaled Youssef", "0101112223", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-AN-01", "شركة الأمل للتوزيع", "Al-Amal Distribution Co", "0112345678", null, area!.Id, "Corniche", 50000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-AN-01", "مؤسسة النور للتوريدات", "Al-Noor Supply", "0123456789", null, area.Id, "Corniche", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("إلكترونيات", "Electronics", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-AN-01", "شاحن لاسلكي ذكي", "Smart Wireless Charger", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-AN-01", "المستودع الرئيسي", "Main Central Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // 2. Fund Main Cash Treasury with Opening Balance (10,000)
        var openVoucherResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 10000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Capital Seeding", null));
        openVoucherResp.EnsureSuccessStatusCode();
        var openVoucher = (await openVoucherResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{openVoucher.Id}/approve", new ApproveDocumentRequest(openVoucher.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Purchase 100 units @ 400 = 40,000 on Credit (Supplier Payable = 40,000)
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit.Id, 100m, 400m, 0m, null)],
            []));
        purResp.EnsureSuccessStatusCode();
        var pur = (await purResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // 4. Sales Invoice: 20 units @ 1,000 = 20,000 on Credit via Rep
        // Net Sales = 20,000, COGS = 20 * 400 = 8,000, Gross Profit = 12,000
        var saleResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer!.Id, rep!.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 20m, 1000m, DiscountType.Percentage, 0m, null)],
            []));
        saleResp.EnsureSuccessStatusCode();
        var sale = (await saleResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{sale.Id}/approve", new ApproveDocumentRequest(sale.RowVersion)))
            .EnsureSuccessStatusCode();

        // 5. Operating Expense: 2,000 cash for Rent
        var categories = (await client.GetFromJsonAsync<PagedResult<ExpenseCategoryDto>>("api/v1/expenses/categories?pageSize=20"))!;
        var rentCat = categories.Items.First(c => c.Code == "EXP-RENT");

        var expCreateResp = await client.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, today, 2000m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury,
            null, "Office Landlord", "INV-RNT-99", "HQ Office Rent"));
        expCreateResp.EnsureSuccessStatusCode();
        var exp = (await expCreateResp.Content.ReadFromJsonAsync<ExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/expenses/{exp.Id}/approve", new ApproveDocumentRequest(exp.RowVersion)))
            .EnsureSuccessStatusCode();

        // 6. Customer Collection: 5,000 cash received
        var colResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 5000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            customer.Id, sale.Id, null, null, "Customer installment", null));
        colResp.EnsureSuccessStatusCode();
        var colVoucher = (await colResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{colVoucher.Id}/approve", new ApproveDocumentRequest(colVoucher.RowVersion)))
            .EnsureSuccessStatusCode();

        // Treasury Balance: 10,000 (Open) - 2,000 (Expense) + 5,000 (Collection) = 13,000
        // Customer Receivables: 20,000 - 5,000 = 15,000
        // Supplier Payables: 40,000
        // Remaining Stock: 80 units @ 400 = 32,000
        // Gross Profit: 20,000 - 8,000 = 12,000
        // Net Profit: 12,000 - 2,000 (Operating Expenses) = 10,000

        // 7. Fetch Dashboard Analytics
        var dashResp = await client.GetAsync("api/v1/analytics/dashboard");
        dashResp.EnsureSuccessStatusCode();
        var dash = (await dashResp.Content.ReadFromJsonAsync<DashboardAnalyticsDto>())!;

        // 8. Verify Management KPIs
        Assert.Equal(20000m, dash.Kpis.TotalSales);
        Assert.Equal(12000m, dash.Kpis.GrossProfit);
        Assert.Equal(60.0m, dash.Kpis.GrossProfitMargin);
        Assert.Equal(10000m, dash.Kpis.NetProfit);
        Assert.Equal(50.0m, dash.Kpis.NetProfitMargin);
        Assert.Equal(2000m, dash.Kpis.OperatingExpenses);
        Assert.Equal(15000m, dash.Kpis.CustomerReceivables);
        Assert.Equal(40000m, dash.Kpis.SupplierPayables);
        Assert.Equal(32000m, dash.Kpis.InventoryValue);
        Assert.Equal(13000m, dash.Kpis.CashTreasuryBalance);

        // 9. Verify Monthly Trends
        var currentMonthTrend = dash.MonthlyTrends.FirstOrDefault(m => m.SalesAmount > 0);
        Assert.NotNull(currentMonthTrend);
        Assert.Equal(20000m, currentMonthTrend.SalesAmount);
        Assert.Equal(8000m, currentMonthTrend.CostOfGoodsSold);
        Assert.Equal(12000m, currentMonthTrend.GrossProfit);
        Assert.Equal(2000m, currentMonthTrend.OperatingExpenses);
        Assert.Equal(10000m, currentMonthTrend.NetProfit);

        // 10. Verify Top Representative Ranking (Hybrid ERP Attribution)
        Assert.NotEmpty(dash.TopRepresentatives);
        var repRow = dash.TopRepresentatives.First(r => r.RepresentativeId == rep.Id);
        Assert.Equal("خالد يوسف", repRow.RepresentativeNameAr);
        Assert.Equal(1, repRow.InvoicesCount);
        Assert.Equal(20000m, repRow.SalesAmount);
        Assert.Equal(5000m, repRow.CollectionsAmount);
        Assert.Equal(15000m, repRow.CustomerReceivables);

        // 11. Verify Top Customer Ranking (ABC Analysis)
        Assert.NotEmpty(dash.TopCustomers);
        var custRow = dash.TopCustomers.First(c => c.CustomerId == customer.Id);
        Assert.Equal("شركة الأمل للتوزيع", custRow.CustomerNameAr);
        Assert.Equal(20000m, custRow.SalesAmount);
        Assert.Equal(15000m, custRow.CurrentReceivable);
        Assert.Equal("A", custRow.AbcClassification);

        // 12. Verify Top Products
        Assert.NotEmpty(dash.TopProducts);
        var prodRow = dash.TopProducts.First(p => p.ProductId == prod.Id);
        Assert.Equal("PRD-AN-01", prodRow.ProductCode);
        Assert.Equal(20m, prodRow.QuantitySold);
        Assert.Equal(20000m, prodRow.SalesValue);
        Assert.Equal(12000m, prodRow.GrossProfit);
        Assert.Equal(60m, prodRow.ProfitMarginPercentage);

        // 13. Verify Warehouse Sales Breakdown
        Assert.NotEmpty(dash.WarehouseSales);
        var whRow = dash.WarehouseSales.First(w => w.WarehouseId == wh.Id);
        Assert.Equal(20000m, whRow.SalesValue);

        // 14. Verify Expense Breakdown
        Assert.NotEmpty(dash.ExpenseBreakdown);
        var expRow = dash.ExpenseBreakdown.First(e => e.CategoryId == rentCat.Id);
        Assert.Equal(2000m, expRow.TotalAmount);
        Assert.Equal(100.0m, expRow.ContributionPercentage);

        // 15. Verify Inventory Analysis
        Assert.Equal(32000m, dash.InventoryAnalysis.TotalInventoryValue);
        Assert.True(dash.InventoryAnalysis.StockTurnoverRatio > 0);

        // 16. Verify Customer Credit Risk
        Assert.Equal(15000m, dash.CustomerCreditRisk.TotalReceivablesUtilized);
        Assert.Equal(50000m, dash.CustomerCreditRisk.TotalCreditLimitGranted);
        Assert.Equal(30.0m, dash.CustomerCreditRisk.OverallCreditUtilizationPercentage);
    }

    [Fact]
    public async Task DashboardTopRepresentatives_IncludesCashAndPartialReceipts_WithoutDoubleCounting()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر لوحة", "Egypt Dash", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "النزهة", "Nozha", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-DSH-1", "مندوب لوحة", "Dash Rep", "0104440001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var cust = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-DSH-1", "عميل لوحة", "Dash Cust", "0105550001", null, area!.Id, "Nozha", 50000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-DSH-1", "مورد لوحة", "Dash Sup", "0106660001", null, area.Id, "Nozha", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة لوحة", "Dash Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة لوحة", "Dash Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-DSH-1", "منتج لوحة", "Dash Prod", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-DSH-1", "مستودع لوحة", "Dash Wh", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 20m, 500m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // Cash sale: 2,000 paid + Partial sale: 7,500 total / 2,500 paid at invoice (5,000 remaining)
        var cashInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust!.Id, rep.Id, wh.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 2000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 2m, 1000m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Sales.SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{cashInv.Id}/approve", new ApproveDocumentRequest(cashInv.RowVersion)))
            .EnsureSuccessStatusCode();

        var partInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, rep.Id, wh.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 2500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 5m, 1500m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Sales.SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{partInv.Id}/approve", new ApproveDocumentRequest(partInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // Linked voucher: 1,000 on partInv (remaining becomes 4,000)
        var vch = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 1000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            cust.Id, partInv.Id, null, null, "Partial follow-up", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vch.Id}/approve", new ApproveDocumentRequest(vch.RowVersion)))
            .EnsureSuccessStatusCode();

        var dash = (await client.GetFromJsonAsync<DashboardAnalyticsDto>($"api/v1/analytics/dashboard?warehouseId={wh.Id}"))!;
        var repRow = Assert.Single(dash.TopRepresentatives, r => r.RepresentativeId == rep.Id);
        Assert.Equal(5500m, repRow.CollectionsAmount); // 2000 + 2500 + 1000 (no double count!)
        Assert.Equal(4000m, repRow.CustomerReceivables);
    }

    [Fact]
    public async Task Dashboard_ExposesUnassignedCollections_WithoutRankingUnassignedAsRepresentative()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "النزهة", "Nozha", true)))
            .Content.ReadFromJsonAsync<AreaDto>();
        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-DSH-U", "مندوب", "Dash Rep", "0105559999", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var cust = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-DSH-U", "عميل", "Dash Cust U", "0105559991", null, area!.Id, "Nozha", 50000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-DSH-U", "مورد", "Dash Sup U", "0106669991", null, area.Id, "Nozha", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Dash Cat U", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة", "Dash Unit U", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-DSH-U", "منتج", "Dash Prod U", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-DSH-U", "مستودع", "Dash Wh U", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 20m, 500m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // Assigned rep Cash sale (2000)
        var cashInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust!.Id, rep.Id, wh.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 2000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 2m, 1000m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{cashInv.Id}/approve", new ApproveDocumentRequest(cashInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // Historical NULL-rep Partial sale (1500 total, 700 invoice receipt) + linked voucher (300)
        var nullInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, rep.Id, wh.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 700m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 2m, 750m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{nullInv.Id}/approve", new ApproveDocumentRequest(nullInv.RowVersion)))
            .EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SalesInvoices
                .Where(i => i.Id == nullInv.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.SalesRepresentativeId, (int?)null));
        }

        var linkedVch = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 300m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, cust.Id, nullInv.Id, null, null, "Linked to null inv", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{linkedVch.Id}/approve", new ApproveDocumentRequest(linkedVch.RowVersion)))
            .EnsureSuccessStatusCode();

        var dash = (await client.GetFromJsonAsync<DashboardAnalyticsDto>($"api/v1/analytics/dashboard?warehouseId={wh.Id}"))!;
        // Unassigned is NEVER ranked inside TopRepresentatives
        Assert.DoesNotContain(dash.TopRepresentatives, r => r.RepresentativeId <= 0);
        var repRow = Assert.Single(dash.TopRepresentatives, r => r.RepresentativeId == rep.Id);
        Assert.Equal(2000m, repRow.CollectionsAmount);

        Assert.Equal(2000m, dash.Kpis.AssignedCollections);
        Assert.Equal(1000m, dash.Kpis.UnassignedCollections);
        Assert.Equal(3000m, dash.Kpis.TotalCollections);

        var dashExcel = await client.GetAsync($"api/v1/analytics/export/excel?warehouseId={wh.Id}");
        dashExcel.EnsureSuccessStatusCode();
        Assert.NotEmpty(await dashExcel.Content.ReadAsByteArrayAsync());

        var dashPdf = await client.GetAsync($"api/v1/analytics/export/pdf?warehouseId={wh.Id}&lang=en");
        dashPdf.EnsureSuccessStatusCode();
        Assert.NotEmpty(await dashPdf.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task AnalyticsDashboard_RbacEnforcement_SeparatesReportsViewAndExport()
    {
        var salesOnly = await factory.CreateUserClientAsync("analytics_sales", "User@12345", [Permissions.Sales.View], []);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesOnly.GetAsync("api/v1/analytics/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesOnly.GetAsync("api/v1/analytics/export/excel")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesOnly.GetAsync("api/v1/analytics/export/pdf?lang=en")).StatusCode);

        var viewOnly = await factory.CreateUserClientAsync("analytics_view", "User@12345", [Permissions.Reports.View], []);
        Assert.Equal(HttpStatusCode.OK, (await viewOnly.GetAsync("api/v1/analytics/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewOnly.GetAsync("api/v1/analytics/export/excel")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewOnly.GetAsync("api/v1/analytics/export/pdf?lang=en")).StatusCode);

        var exportOnly = await factory.CreateUserClientAsync("analytics_export", "User@12345", [Permissions.Reports.Export], []);
        Assert.Equal(HttpStatusCode.Forbidden, (await exportOnly.GetAsync("api/v1/analytics/dashboard")).StatusCode);

        var excelResp = await exportOnly.GetAsync("api/v1/analytics/export/excel");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        Assert.NotEmpty(await excelResp.Content.ReadAsByteArrayAsync());

        var pdfResp = await exportOnly.GetAsync("api/v1/analytics/export/pdf?lang=en");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.NotEmpty(await pdfResp.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task EndToEnd_DashboardAnalytics_IncludesAllCanonicalExpenseSources_ExcludesCustodyAndPurchaseCosts_AndReconcilesExports()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var yr = DateTime.UtcNow.Year;
        var month1Date = new DateOnly(yr, 11, 15);
        var month2Date = new DateOnly(yr, 12, 1);

        // 1. Seed Master Data + Opening Cash + Bank Account
        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true))).Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo", true))).Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "مدينة نصر", "Nasr City", true))).Content.ReadFromJsonAsync<AreaDto>())!;
        var rep = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-C7", "رامي", "Ramy", "0109998887", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var customer = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-C7", "عميل 7", "Cust 7", "0101234567", null, area.Id, "Addr", 100000m, false, rep.Id, true))).Content.ReadFromJsonAsync<CustomerDto>())!;
        var supplier = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-C7", "مورد 7", "Sup 7", "0107654321", null, area.Id, "Addr", true))).Content.ReadFromJsonAsync<SupplierDto>())!;
        var cat = (await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("معدات", "Equipment", true))).Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true))).Content.ReadFromJsonAsync<UnitDto>())!;
        var prod = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-C7", "جهاز", "Device", null, cat.Id, unit.Id, 2000m, true, []))).Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var wh = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-C7", "رئيسي", "Main", WarehouseType.Main, null, true))).Content.ReadFromJsonAsync<WarehouseDto>())!;

        var bank = (await (await client.PostAsJsonAsync("api/v1/financial/bank-accounts", new CreateBankAccountRequest(
            "BNK-C7", "بنك الاختبار", "Test Bank", "11223344", null, "Main"))).Content.ReadFromJsonAsync<BankAccountDto>())!;

        // Cash Opening Balance = 100,000 + Bank Deposit Adjustment In = 50,000 (excluded from operating expenses)
        var openV = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, month1Date, 100_000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, null, null, null, null, "Opening Cash", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{openV.Id}/approve", new ApproveDocumentRequest(openV.RowVersion))).EnsureSuccessStatusCode();

        var adjIn = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.Adjustment, null, month1Date, 50_000m, PaymentMethod.BankTransfer,
            PaymentAccountType.BankAccount, bank.Id, null, null, FinancialTransactionDirection.Inflow, null, null, null, null, null, "Bank Capital", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{adjIn.Id}/approve", new ApproveDocumentRequest(adjIn.RowVersion))).EnsureSuccessStatusCode();

        // 2. Purchase 100 units @ 500 + 2000 Capitalized Inventory Expense (excluded from OpEx, affects COGS)
        // Unit cost = (50,000 + 2,000) / 100 = 520 per unit
        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, month1Date, wh.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 100m, 500m, 0m, null)],
            [new PurchaseInvoiceExpenseRequest(PurchaseExpenseType.Shipping, "Freight", 2000m, true)]))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion))).EnsureSuccessStatusCode();

        // 3. Sale 50 units @ 2,000 = 100,000; COGS = 50 * 520 = 26,000 -> Gross Profit = 74,000
        var sale = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer.Id, rep.Id, wh.Id, null, month2Date, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 100_000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 50m, 2000m, DiscountType.FixedAmount, 0m, null)], []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{sale.Id}/approve", new ApproveDocumentRequest(sale.RowVersion))).EnsureSuccessStatusCode();

        // 4. Source A — Operating Expense: 1,500 Approved (month1Date), 5,000 Draft (excluded), 900 Cancelled (excluded)
        var expCats = (await client.GetFromJsonAsync<PagedResult<ExpenseCategoryDto>>("api/v1/expenses/categories?pageSize=20"))!;
        var rentCat = expCats.Items.First(c => c.Code == "EXP-RENT");

        var expApp = (await (await client.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, month1Date, 1500m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "Office Landlord", null, "Nov Rent"))).Content.ReadFromJsonAsync<ExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/expenses/{expApp.Id}/approve", new ApproveDocumentRequest(expApp.RowVersion))).EnsureSuccessStatusCode();

        await client.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, month2Date, 5000m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "Draft Landlord", null, "Draft Rent"));

        var expCancel = (await (await client.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, month2Date, 900m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "Cancelled", null, "Cancelled"))).Content.ReadFromJsonAsync<ExpenseDto>())!;
        var expCancelApp = (await (await client.PostAsJsonAsync($"api/v1/expenses/{expCancel.Id}/approve", new ApproveDocumentRequest(expCancel.RowVersion))).Content.ReadFromJsonAsync<ExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/expenses/{expCancel.Id}/cancel", new CancelDocumentRequest(expCancelApp.RowVersion, "Reverted"))).EnsureSuccessStatusCode();

        // 5. Source B — ExpensePayment Vouchers:
        //    - Cash Salaries 10,000 (month2Date)
        //    - Bank Rent 3,500 (month2Date)
        //    - Draft ExpensePayment 4,000 (excluded)
        var salVoucher = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, month2Date, 10_000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Salaries, null, null, null, null, "Salary Dec", null, rep.Id))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{salVoucher.Id}/approve", new ApproveDocumentRequest(salVoucher.RowVersion))).EnsureSuccessStatusCode();

        var bankVoucher = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, month2Date, 3_500m, PaymentMethod.BankTransfer,
            PaymentAccountType.BankAccount, bank.Id, null, null, null, FinancialExpenseCategory.Rent, null, null, null, null, "Showroom Rent", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{bankVoucher.Id}/approve", new ApproveDocumentRequest(bankVoucher.RowVersion))).EnsureSuccessStatusCode();

        await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, month2Date, 4_000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Marketing, null, null, null, null, "Draft Ad", null));

        // 6. Source C — Vehicle & Weekly Custody + All-Category inclusion:
        //    - Approved Unsettled Fuel Expense (month1Date, 600)
        //    - Approved Custody-Settled TrafficFine (month2Date, 400) + Custody Disbursement (1000) & Return (600) -> Custody flows MUST NOT count!
        //    - Draft VehicleExpense (250) & Cancelled VehicleExpense (800) -> MUST be excluded!
        var veh = (await (await client.PostAsJsonAsync("api/v1/vehicles", new CreateVehicleRequest(
            "أ ب ج 7", "Nissan", "Sunny", 2024, new DateOnly(yr, 1, 1), 300_000m, "CH-7", "EN-7", 1000m, 1000m))).Content.ReadFromJsonAsync<VehicleDto>())!;
        (await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            veh.Id, ResponsiblePersonType.SalesRepresentative, rep.Id, new DateOnly(yr, 1, 1), 1000m, "Clean"))).EnsureSuccessStatusCode();

        var vehFuel = (await (await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh.Id, month1Date, VehicleExpenseCategoryType.Fuel, 600m, 1100m, 40m, 15m, "Station", "F-1", "Fuel Nov"))).Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{vehFuel.Id}/approve", new ApproveDocumentRequest(vehFuel.RowVersion))).EnsureSuccessStatusCode();

        // Weekly Custody covering month2Date week (e.g. Nov 30 - Dec 6 or week containing month2Date)
        var weekMonday = month2Date.AddDays(-((int)month2Date.DayOfWeek == 0 ? 6 : (int)month2Date.DayOfWeek - 1));
        var custody = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse", new DisburseWeeklyCustodyRequest(
            veh.Id, weekMonday, 1000m, "Weekly float"))).Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;

        var vehFine = (await (await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh.Id, month2Date, VehicleExpenseCategoryType.TrafficFines, 400m, 1200m, null, null, "Traffic Dept", "TF-1", "Traffic Fine"))).Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{vehFine.Id}/approve", new ApproveDocumentRequest(vehFine.RowVersion))).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle", new SettleWeeklyCustodyRequest(
            custody.Id, CustodySettlementAction.ReturnToTreasury, "Settled week", custody.RowVersion))).EnsureSuccessStatusCode();

        await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh.Id, month2Date, VehicleExpenseCategoryType.WashingAndCleaning, 250m, 1250m, null, null, "Wash", "W-1", "Draft Wash"));

        var vehCan = (await (await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh.Id, month2Date, VehicleExpenseCategoryType.Tires, 800m, 1260m, null, null, "Tires", "T-1", "Cancelled Tire"))).Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        var vehCanApp = (await (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{vehCan.Id}/approve", new ApproveDocumentRequest(vehCan.RowVersion))).Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{vehCan.Id}/cancel", new CancelDocumentRequest(vehCanApp.RowVersion, "Duplicate"))).EnsureSuccessStatusCode();

        // Total Canonical Approved Operating Expenses:
        // Month 11: Expense (1,500) + Vehicle Fuel (600) = 2,100
        // Month 12: Cash Voucher Salaries (10,000) + Bank Voucher Rent (3,500) + Settled Vehicle TrafficFine (400) = 13,900
        // FY Total = 16,000
        // Gross Profit = 100,000 - 26,000 = 74,000 -> Net Profit = 74,000 - 16,000 = 58,000 (58.00%)
        var dash = (await client.GetFromJsonAsync<DashboardAnalyticsDto>($"api/v1/analytics/dashboard?financialYear={yr}&warehouseId={wh.Id}"))!;

        Assert.Equal(100_000m, dash.Kpis.TotalSales);
        Assert.Equal(26_000m, dash.Kpis.CostOfGoodsSold);
        Assert.Equal(74_000m, dash.Kpis.GrossProfit);
        Assert.Equal(16_000m, dash.Kpis.OperatingExpenses);
        Assert.Equal(58_000m, dash.Kpis.NetProfit);
        Assert.Equal(58.00m, dash.Kpis.NetProfitMargin);
        Assert.True(dash.Kpis.AreOperatingExpensesCompanyWide);

        // Monthly Trends verification
        var m11 = Assert.Single(dash.MonthlyTrends, m => m.MonthKey == $"{yr}-11");
        Assert.Equal(2_100m, m11.OperatingExpenses);
        Assert.Equal(-2_100m, m11.NetProfit);

        var m12 = Assert.Single(dash.MonthlyTrends, m => m.MonthKey == $"{yr}-12");
        Assert.Equal(13_900m, m12.OperatingExpenses);
        Assert.Equal(74_000m - 13_900m, m12.NetProfit);

        // Category breakdown must keep Expense Rent (1500) and Voucher Rent (3500) separate without ID collision!
        Assert.Equal(5, dash.ExpenseBreakdown.Count);
        Assert.Equal(16_000m, dash.ExpenseBreakdown.Sum(b => b.TotalAmount));
        Assert.Contains(dash.ExpenseBreakdown, b => b.SourceType == OperatingExpenseSourceType.Expense && b.TotalAmount == 1500m);
        Assert.Contains(dash.ExpenseBreakdown, b => b.SourceType == OperatingExpenseSourceType.ExpenseVoucher && b.CategoryId == CanonicalOperatingExpenseQuery.GetVoucherCategoryId(FinancialExpenseCategory.Rent) && b.TotalAmount == 3500m);
        Assert.Contains(dash.ExpenseBreakdown, b => b.SourceType == OperatingExpenseSourceType.ExpenseVoucher && b.CategoryId == CanonicalOperatingExpenseQuery.GetVoucherCategoryId(FinancialExpenseCategory.Salaries) && b.TotalAmount == 10_000m);
        Assert.Contains(dash.ExpenseBreakdown, b => b.SourceType == OperatingExpenseSourceType.VehicleExpense && b.CategoryId == CanonicalOperatingExpenseQuery.GetVehicleCategoryId(VehicleExpenseCategoryType.Fuel) && b.TotalAmount == 600m);
        Assert.Contains(dash.ExpenseBreakdown, b => b.SourceType == OperatingExpenseSourceType.VehicleExpense && b.CategoryId == CanonicalOperatingExpenseQuery.GetVehicleCategoryId(VehicleExpenseCategoryType.TrafficFines) && b.TotalAmount == 400m);

        // Exports generate cleanly with mixed-scope labels
        var dashExcel = await client.GetAsync($"api/v1/analytics/export/excel?financialYear={yr}&warehouseId={wh.Id}");
        dashExcel.EnsureSuccessStatusCode();
        Assert.NotEmpty(await dashExcel.Content.ReadAsByteArrayAsync());

        var dashPdf = await client.GetAsync($"api/v1/analytics/export/pdf?financialYear={yr}&warehouseId={wh.Id}&lang=ar");
        dashPdf.EnsureSuccessStatusCode();
        Assert.NotEmpty(await dashPdf.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task DashboardAnalytics_CustomFinancialYear_ResolvesCustomPeriodDates()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        var settings = (await admin.GetFromJsonAsync<SalesSystem.Contracts.Settings.SystemSettingsDto>("api/v1/settings"))!;
        var updateReq = new SalesSystem.Contracts.Settings.UpdateSystemSettingsRequest(
            settings.CompanyNameAr, settings.CompanyNameEn, null, null, false,
            settings.CompanyAddressAr, settings.CompanyAddressEn, settings.PrimaryPhone, settings.SecondaryPhone,
            settings.Email, settings.Website, settings.TaxRegistrationNumber,
            settings.CurrencyCode, settings.CurrencyNameAr, settings.CurrencyNameEn, settings.CurrencySymbol,
            settings.CurrencyDecimalPlaces, settings.CurrencySymbolPosition,
            FinancialYearMode.Custom, new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30),
            settings.IsTaxEnabled, settings.DefaultTaxRate, settings.PricesIncludeTax,
            settings.DefaultLanguage, settings.DateFormat, settings.NumberFormatMode, settings.DocumentOutputLanguage,
            settings.DefaultPageSize, settings.CompactTables, settings.ShowDashboardSummary,
            settings.SalesInvoicePrefix, settings.PurchaseInvoicePrefix, settings.SalesReturnPrefix,
            settings.PurchaseReturnPrefix, settings.InventoryTransferPrefix, settings.ReceiptPrefix,
            settings.PaymentPrefix, settings.DocumentSequenceDigits, settings.IncludeYearInDocumentNumber,
            settings.ShowCompanyLogoOnInvoices, settings.ShowCompanyAddressOnInvoices,
            settings.ShowCompanyPhoneOnInvoices, settings.ShowTaxNumberOnInvoices,
            settings.ShowBatchAndExpiryOnInvoices, settings.InvoicePaperSize,
            settings.InvoiceHeaderTextAr, settings.InvoiceHeaderTextEn,
            settings.InvoiceFooterTextAr, settings.InvoiceFooterTextEn,
            settings.AllowNegativeStock, settings.EnableMinimumStockAlerts, settings.DefaultMinimumStockThreshold,
            settings.EnableExpiryNotifications, settings.ExpiryWarningDays, settings.ExpiryPolicy,
            settings.NotifyLowStock, settings.NotifyNearExpiry, settings.NotifyOverdueCustomerBalance,
            settings.NotifyOverdueSupplierPayable, settings.NotifyPendingApprovals,
            settings.NearExpiryReminderDays, settings.OverdueBalanceReminderDays, settings.NotificationRefreshMinutes,
            settings.RowVersion);
        (await admin.PutAsJsonAsync("api/v1/settings", updateReq)).EnsureSuccessStatusCode();

        // Both omitted dates and matching financialYear=2026 resolve to 2026-07-01 .. 2027-06-30
        var dashDefault = (await admin.GetFromJsonAsync<DashboardAnalyticsDto>("api/v1/analytics/dashboard"))!;
        Assert.Equal(new DateOnly(2026, 7, 1), dashDefault.Kpis.PeriodStartDate);
        Assert.Equal(new DateOnly(2027, 6, 30), dashDefault.Kpis.PeriodEndDate);

        var dashByYear = (await admin.GetFromJsonAsync<DashboardAnalyticsDto>("api/v1/analytics/dashboard?financialYear=2026"))!;
        Assert.Equal(new DateOnly(2026, 7, 1), dashByYear.Kpis.PeriodStartDate);
        Assert.Equal(new DateOnly(2027, 6, 30), dashByYear.Kpis.PeriodEndDate);
    }
}
