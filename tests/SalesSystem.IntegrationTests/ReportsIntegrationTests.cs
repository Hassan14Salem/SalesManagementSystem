using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Expenses;
using SalesSystem.Application.Modules.Reports;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Expenses;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Reports;
using SalesSystem.Contracts.Sales;
using SalesSystem.Contracts.Vehicles;
using SalesSystem.Infrastructure.Persistence;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class ReportsIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task MasterDataSummaryReport_ReturnsValidCardsAndRows()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("api/v1/reports/master-data-summary?summaryType=Customer");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var report = await response.Content.ReadFromJsonAsync<MasterDataSummaryReportDto>();
        Assert.NotNull(report);
        Assert.Equal(MasterDataSummaryType.Customer, report.SummaryType);
        Assert.NotEmpty(report.MetricCards);
        Assert.NotNull(report.PagedRows);
    }

    [Fact]
    public async Task AllTenReports_ReturnSuccessfulResponsesWithPagination()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Representative Performance
        var repResp = await client.GetAsync("api/v1/reports/representative-performance?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, repResp.StatusCode);
        var repData = await repResp.Content.ReadFromJsonAsync<RepresentativePerformanceReportDto>();
        Assert.NotNull(repData);
        Assert.NotNull(repData.Summary);
        Assert.NotNull(repData.PagedRows);

        // 2. Customer Performance
        var custResp = await client.GetAsync("api/v1/reports/customer-performance?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, custResp.StatusCode);
        var custData = await custResp.Content.ReadFromJsonAsync<CustomerPerformanceReportDto>();
        Assert.NotNull(custData);
        Assert.NotNull(custData.Summary);
        Assert.NotNull(custData.PagedRows);

        // 3. Product Performance
        var prodResp = await client.GetAsync("api/v1/reports/product-performance?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, prodResp.StatusCode);
        var prodData = await prodResp.Content.ReadFromJsonAsync<ProductPerformanceReportDto>();
        Assert.NotNull(prodData);
        Assert.NotNull(prodData.Summary);
        Assert.NotNull(prodData.PagedRows);

        // 4. Sales Report
        var salesResp = await client.GetAsync("api/v1/reports/sales?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, salesResp.StatusCode);
        var salesData = await salesResp.Content.ReadFromJsonAsync<SalesReportDto>();
        Assert.NotNull(salesData);
        Assert.NotNull(salesData.Summary);
        Assert.NotNull(salesData.PagedRows);

        // 5. Purchases Report
        var purchResp = await client.GetAsync("api/v1/reports/purchases?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, purchResp.StatusCode);
        var purchData = await purchResp.Content.ReadFromJsonAsync<PurchasesReportDto>();
        Assert.NotNull(purchData);
        Assert.NotNull(purchData.Summary);
        Assert.NotNull(purchData.PagedRows);

        // 6. Inventory Report
        var invResp = await client.GetAsync("api/v1/reports/inventory?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, invResp.StatusCode);
        var invData = await invResp.Content.ReadFromJsonAsync<InventoryReportDto>();
        Assert.NotNull(invData);
        Assert.NotNull(invData.Summary);
        Assert.NotNull(invData.PagedRows);

        // 7. Party Balances Report
        var partyResp = await client.GetAsync("api/v1/reports/party-balances?partyType=Customer&pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, partyResp.StatusCode);
        var partyData = await partyResp.Content.ReadFromJsonAsync<PartyBalanceReportDto>();
        Assert.NotNull(partyData);
        Assert.NotNull(partyData.Summary);
        Assert.NotNull(partyData.PagedRows);

        // 8. Cash & Bank Report
        var cashResp = await client.GetAsync("api/v1/reports/cash-bank?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, cashResp.StatusCode);
        var cashData = await cashResp.Content.ReadFromJsonAsync<CashAndBankReportDto>();
        Assert.NotNull(cashData);
        Assert.NotNull(cashData.Summary);
        Assert.NotNull(cashData.PagedTransactions);

        // 9. Expenses Report
        var expResp = await client.GetAsync("api/v1/reports/expenses?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, expResp.StatusCode);
        var expData = await expResp.Content.ReadFromJsonAsync<ExpensesReportResponseDto>();
        Assert.NotNull(expData);
        Assert.NotNull(expData.Summary);
        Assert.NotNull(expData.PagedRows);
    }

    [Fact]
    public async Task ExcelAndPdfExports_GenerateBinaryFilesWithCorrectHeaders()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Excel Export (Representative Performance)
        var excelResp = await client.GetAsync("api/v1/reports/representative-performance/export/excel");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excelResp.Content.Headers.ContentType?.MediaType);
        var excelBytes = await excelResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(excelBytes);

        // 2. PDF Export Arabic RTL (Representative Performance)
        var pdfRtlResp = await client.GetAsync("api/v1/reports/representative-performance/export/pdf?lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfRtlResp.StatusCode);
        Assert.Equal("application/pdf", pdfRtlResp.Content.Headers.ContentType?.MediaType);
        var pdfRtlBytes = await pdfRtlResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfRtlBytes);

        // 3. PDF Export English LTR (Product Performance)
        var pdfLtrResp = await client.GetAsync("api/v1/reports/product-performance/export/pdf?lang=en");
        Assert.Equal(HttpStatusCode.OK, pdfLtrResp.StatusCode);
        Assert.Equal("application/pdf", pdfLtrResp.Content.Headers.ContentType?.MediaType);
        var pdfLtrBytes = await pdfLtrResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfLtrBytes);

        // 4. Master Data Excel Export
        var masterExcelResp = await client.GetAsync("api/v1/reports/master-data-summary/export/excel");
        Assert.Equal(HttpStatusCode.OK, masterExcelResp.StatusCode);
        var masterExcelBytes = await masterExcelResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(masterExcelBytes);

        // 5. Master Data PDF Export
        var masterPdfResp = await client.GetAsync("api/v1/reports/master-data-summary/export/pdf?lang=ar");
        Assert.Equal(HttpStatusCode.OK, masterPdfResp.StatusCode);
        var masterPdfBytes = await masterPdfResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(masterPdfBytes);
    }

    [Fact]
    public async Task ReportDateFilter_ValidationFailure_ReturnsBadRequest()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // Invalid date range: FromDate > ToDate
        var response = await client.GetAsync("api/v1/reports/sales?fromDate=2026-12-31&toDate=2026-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task EndToEnd_SalesPerformance_AndHybridERPAttribution_Work()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Master data setup
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-001", "أحمد علي", "Ahmed Ali", "0109999999", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-REP-01", "شركة المعادي للتجارة", "Maadi Trading Co", "0111111111", null, area!.Id, "Maadi", 100000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-REP-01", "مؤسسة الأمل", "Hope Corp", "0122222222", null, area.Id, "Maadi", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("أدوات", "Tools", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("طقم", "Set", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-REP-01", "طقم مفكات", "Screwdriver Set", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-REP-MAIN", "مستودع المعادي", "Maadi Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // 2. Initial stock via purchase invoice (100 units @ 500 = 50,000)
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit.Id, 100m, 500m, 0m, null)],
            []));
        purResp.EnsureSuccessStatusCode();
        var pur = (await purResp.Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Sales Invoice (10 units @ 1000 = 10,000) attributed to Sales Representative
        var saleResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer!.Id, rep!.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 10m, 1000m, DiscountType.Percentage, 0m, null)],
            []));
        saleResp.EnsureSuccessStatusCode();
        var sale = (await saleResp.Content.ReadFromJsonAsync<SalesSystem.Contracts.Sales.SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{sale.Id}/approve", new ApproveDocumentRequest(sale.RowVersion)))
            .EnsureSuccessStatusCode();

        // 4. Verify Representative Performance Report
        var repReportResp = await client.GetAsync($"api/v1/reports/representative-performance?representativeId={rep.Id}");
        repReportResp.EnsureSuccessStatusCode();
        var repReport = (await repReportResp.Content.ReadFromJsonAsync<RepresentativePerformanceReportDto>())!;
        Assert.Single(repReport.PagedRows.Items);
        var repRow = repReport.PagedRows.Items[0];
        Assert.Equal(rep.Id, repRow.RepresentativeId);
        Assert.Equal(1, repRow.InvoicesCount);
        Assert.Equal(10000m, repRow.GrossSales);
        Assert.Equal(10000m, repRow.NetSales);
        Assert.Equal(10000m, repRow.OutstandingCustomerBalance);

        // 5. Verify Customer Performance Report
        var custReportResp = await client.GetAsync($"api/v1/reports/customer-performance?customerId={customer.Id}");
        custReportResp.EnsureSuccessStatusCode();
        var custReport = (await custReportResp.Content.ReadFromJsonAsync<CustomerPerformanceReportDto>())!;
        Assert.Single(custReport.PagedRows.Items);
        var custRow = custReport.PagedRows.Items[0];
        Assert.Equal(customer.Id, custRow.CustomerId);
        Assert.Equal(1, custRow.InvoicesCount);
        Assert.Equal(10000m, custRow.TotalPurchases);
        Assert.Equal(10000m, custRow.NetPurchases);
        Assert.Equal(10000m, custRow.OutstandingBalance);

        // 6. Verify Product Performance Report
        var prodReportResp = await client.GetAsync($"api/v1/reports/product-performance?productId={prod.Id}");
        prodReportResp.EnsureSuccessStatusCode();
        var prodReport = (await prodReportResp.Content.ReadFromJsonAsync<ProductPerformanceReportDto>())!;
        Assert.Single(prodReport.PagedRows.Items);
        var prodRow = prodReport.PagedRows.Items[0];
        Assert.Equal(prod.Id, prodRow.ProductId);
        Assert.Equal(10m, prodRow.QuantitySold);
        Assert.Equal(10000m, prodRow.SalesValue);
        Assert.Equal(5000m, prodRow.CostOfGoodsSold);
        Assert.Equal(5000m, prodRow.GrossProfit);
        Assert.Equal(50m, prodRow.ProfitMarginPercentage);

        // 7. Customer Collection receipt voucher (4,000 cash)
        var voucherResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 4000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            customer.Id, sale.Id, null, null, "Customer payment on invoice", null));
        voucherResp.EnsureSuccessStatusCode();
        var voucher = (await voucherResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{voucher.Id}/approve", new ApproveDocumentRequest(voucher.RowVersion)))
            .EnsureSuccessStatusCode();

        // 8. Verify Updated Customer & Representative Balances and Collections
        var updatedCustReport = (await client.GetFromJsonAsync<CustomerPerformanceReportDto>($"api/v1/reports/customer-performance?customerId={customer.Id}"))!;
        var updatedCustRow = updatedCustReport.PagedRows.Items[0];
        Assert.Equal(4000m, updatedCustRow.CollectionsAmount);
        Assert.Equal(6000m, updatedCustRow.OutstandingBalance);

        var updatedRepReport = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>($"api/v1/reports/representative-performance?representativeId={rep.Id}"))!;
        var updatedRepRow = updatedRepReport.PagedRows.Items[0];
        Assert.Equal(4000m, updatedRepRow.CollectionsAmount);
        Assert.Equal(6000m, updatedRepRow.OutstandingCustomerBalance);
    }

    [Fact]
    public async Task ProductPerformance_TopRepresentative_AndBreakdown_CalculatesNetCorrectly_HandlesReturnsAndTies()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Setup master data
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "الجيزة", "Giza", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "الدقي", "Dokki", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep1 = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-101", "علي حسام", "Ali Hossam", "0101111111", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var rep2 = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-102", "حسن محمد", "Hassan Mohamed", "0102222222", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-PERF-01", "عميل الأداء", "Performance Customer", "0103333333", null, area!.Id, "Dokki", 100000m, false, rep1!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-PERF-01", "مورد الأداء", "Performance Supplier", "0104444444", null, area.Id, "Dokki", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("أجهزة", "Electronics", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prod1 = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-P1", "راوتر", "Router", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var prod2 = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-P2", "سويتش", "Switch", null, cat.Id, unit.Id, 150m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-PERF", "مستودع الدقي", "Dokki WH", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Purchase stock: 100 units of prod1 @ 50, 100 units of prod2 @ 60
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [
                new PurchaseInvoiceLineRequest(prod1!.Id, null, unit.Id, 100m, 50m, 0m, null),
                new PurchaseInvoiceLineRequest(prod2!.Id, null, unit.Id, 100m, 60m, 0m, null)
            ],
            []));
        var pur = (await purResp.Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // 2. Sales Invoices for Product 1:
        // Invoice 1: Rep 1 sells 20 units @ 100 = 2000 EGP
        var inv1Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer!.Id, rep1.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod1.Id, null, unit.Id, 20m, 100m, DiscountType.Percentage, 0m, null)],
            []));
        var inv1 = (await inv1Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv1.Id}/approve", new ApproveDocumentRequest(inv1.RowVersion)))
            .EnsureSuccessStatusCode();

        // Invoice 2: Rep 2 sells 30 units @ 100 = 3000 EGP
        var inv2Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer.Id, rep2!.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod1.Id, null, unit.Id, 30m, 100m, DiscountType.Percentage, 0m, null)],
            []));
        var inv2 = (await inv2Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv2.Id}/approve", new ApproveDocumentRequest(inv2.RowVersion)))
            .EnsureSuccessStatusCode();

        // Return: 15 units returned from Invoice 2 (Rep 2) -> Rep 2 net qty becomes 30 - 15 = 15!
        var retResp = await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            inv2.Id, wh.Id, null, today, "Defective items", null,
            [new SalesReturnLineRequest(inv2.Lines[0].Id, 15m, StockStatus.Available, "Defect", null)]));
        var ret = (await retResp.Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret.Id}/approve", new ApproveDocumentRequest(ret.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Product Performance Report for Product 1
        // Rep 1 Net = 20. Rep 2 Net = 15.
        // Therefore, Top Representative MUST be Rep 1 (Ali Hossam) with quantity = 20!
        var prodReportResp = await client.GetAsync($"api/v1/reports/product-performance?productId={prod1.Id}");
        prodReportResp.EnsureSuccessStatusCode();
        var prodReport = (await prodReportResp.Content.ReadFromJsonAsync<ProductPerformanceReportDto>())!;
        Assert.Single(prodReport.PagedRows.Items);
        var p1Row = prodReport.PagedRows.Items[0];
        Assert.Equal(35m, p1Row.QuantitySold); // 50 - 15 = 35 total net
        Assert.Equal(rep1.Id, p1Row.TopSalesRepresentativeId);
        Assert.Equal("Ali Hossam", p1Row.TopSalesRepresentativeNameEn);
        Assert.Equal(20m, p1Row.TopRepresentativeSoldQuantity);

        // 4. Check Representative Breakdown for Product 1
        var breakdownResp = await client.GetAsync($"api/v1/reports/product-performance/{prod1.Id}/reps");
        breakdownResp.EnsureSuccessStatusCode();
        var breakdown = (await breakdownResp.Content.ReadFromJsonAsync<List<ProductRepresentativeSalesDetailDto>>())!;
        Assert.Equal(2, breakdown.Count);

        var b1 = breakdown[0]; // Rep 1 (top net sold)
        Assert.Equal(rep1.Id, b1.SalesRepresentativeId);
        Assert.Equal(20m, b1.GrossSoldQuantity);
        Assert.Equal(0m, b1.ReturnedQuantity);
        Assert.Equal(20m, b1.NetSoldQuantity);
        Assert.Equal(2000m, b1.NetSalesAmount);
        Assert.Equal(1, b1.InvoiceCount);
        Assert.Equal(57.14m, b1.SalesPercentage); // (20 / 35) * 100 = 57.14%

        var b2 = breakdown[1]; // Rep 2
        Assert.Equal(rep2.Id, b2.SalesRepresentativeId);
        Assert.Equal(30m, b2.GrossSoldQuantity);
        Assert.Equal(15m, b2.ReturnedQuantity);
        Assert.Equal(15m, b2.NetSoldQuantity);
        Assert.Equal(1500m, b2.NetSalesAmount);
        Assert.Equal(1, b2.InvoiceCount);
        Assert.Equal(42.86m, b2.SalesPercentage); // (15 / 35) * 100 = 42.86%

        // 5. Tie-Breaker Test for Product 2:
        // Invoice 3: Rep 1 sells 10 units @ 100 = 1000 EGP
        var inv3Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer.Id, rep1.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod2.Id, null, unit.Id, 10m, 100m, DiscountType.Percentage, 0m, null)],
            []));
        var inv3 = (await inv3Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv3.Id}/approve", new ApproveDocumentRequest(inv3.RowVersion)))
            .EnsureSuccessStatusCode();

        // Invoice 4: Rep 2 sells 10 units @ 150 = 1500 EGP
        var inv4Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer.Id, rep2.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod2.Id, null, unit.Id, 10m, 150m, DiscountType.Percentage, 0m, null)],
            []));
        var inv4 = (await inv4Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv4.Id}/approve", new ApproveDocumentRequest(inv4.RowVersion)))
            .EnsureSuccessStatusCode();

        // Product 2: both have NetQty = 10. But Rep 2 has NetSales = 1500 vs Rep 1 NetSales = 1000.
        // Tie-breaker selects Rep 2!
        var prod2ReportResp = await client.GetAsync($"api/v1/reports/product-performance?productId={prod2.Id}");
        var prod2Report = (await prod2ReportResp.Content.ReadFromJsonAsync<ProductPerformanceReportDto>())!;
        var p2Row = prod2Report.PagedRows.Items[0];
        Assert.Equal(rep2.Id, p2Row.TopSalesRepresentativeId);
        Assert.Equal("Hassan Mohamed", p2Row.TopSalesRepresentativeNameEn);
        Assert.Equal(10m, p2Row.TopRepresentativeSoldQuantity);
    }

    [Fact]
    public async Task CustomerRepresentativeChange_DoesNotAffectHistoricalProductPerformanceAttribution()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "الإسكندرية", "Alexandria", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "سموحة", "Smouha", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var repA = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-A", "مندوب أ", "Rep A", "0110000001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var repB = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-B", "مندوب ب", "Rep B", "0110000002", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-HIST-01", "عميل تاريخي", "Historical Customer", "0110000003", null, area!.Id, "Smouha", 100000m, false, repA!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-HIST-01", "مورد تاريخي", "Historical Supplier", "0110000004", null, area.Id, "Smouha", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("مواد", "Materials", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("متر", "Meter", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-HIST", "كابل", "Cable", null, cat!.Id, unit!.Id, 50m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-HIST", "مستودع سموحة", "Smouha WH", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Stock
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit.Id, 100m, 25m, 0m, null)], []));
        var pur = (await purResp.Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion));

        // Invoice issued under Rep A
        var invResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer!.Id, repA.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 25m, 50m, DiscountType.Percentage, 0m, null)], []));
        var inv = (await invResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv.Id}/approve", new ApproveDocumentRequest(inv.RowVersion));

        // Now reassign customer to Rep B
        var custDetail = (await (await client.GetAsync($"api/v1/customers/{customer.Id}")).Content.ReadFromJsonAsync<CustomerDto>())!;
        var updateResp = await client.PutAsJsonAsync($"api/v1/customers/{customer.Id}", new UpdateCustomerRequest(
            customer.Code, customer.NameAr, customer.NameEn, customer.Phone, null, area.Id, "Smouha",
            100000m, false, repB!.Id, true, custDetail.RowVersion));
        updateResp.EnsureSuccessStatusCode();

        // Verify product performance still attributes the sale to Rep A!
        var prodReport = await (await client.GetAsync($"api/v1/reports/product-performance?productId={prod.Id}"))
            .Content.ReadFromJsonAsync<ProductPerformanceReportDto>();
        var row = prodReport!.PagedRows.Items[0];
        Assert.Equal(repA.Id, row.TopSalesRepresentativeId);
        Assert.Equal("Rep A", row.TopSalesRepresentativeNameEn);
        Assert.Equal(25m, row.TopRepresentativeSoldQuantity);
    }

    [Fact]
    public async Task NonSellingProducts_NeverSold_AndNotSoldDuringPeriod_WorkCorrectly()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var pastDate = today.AddDays(-60);

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "المنصورة", "Mansoura", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "حي الجامعة", "University", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-NS", "مندوب غير مباع", "NS Rep", "0105555555", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-NS-01", "عميل راكد", "Stagnant Customer", "0106666666", null, area!.Id, "Mansoura", 100000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-NS-01", "مورد راكد", "Stagnant Supplier", "0107777777", null, area.Id, "Mansoura", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("قطع غيار", "Spare Parts", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("عدد", "Item", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prodNever = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-NEVER", "صنف لم يبع نهائياً", "Never Sold Product", null, cat!.Id, unit!.Id, 200m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var prodPast = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-PAST", "صنف بيع قديماً", "Past Sold Product", null, cat.Id, unit.Id, 300m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var prodCurrent = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-CURR", "صنف بيع حالياً", "Current Sold Product", null, cat.Id, unit.Id, 400m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-NS", "مستودع المنصورة", "Mansoura WH", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Purchase stock: 50 units for each of the 3 products
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, pastDate, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [
                new PurchaseInvoiceLineRequest(prodNever!.Id, null, unit.Id, 50m, 100m, 0m, null),
                new PurchaseInvoiceLineRequest(prodPast!.Id, null, unit.Id, 50m, 150m, 0m, null),
                new PurchaseInvoiceLineRequest(prodCurrent!.Id, null, unit.Id, 50m, 200m, 0m, null)
            ], []));
        var pur = (await purResp.Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion));

        // Sale in past for prodPast
        var invPastResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer!.Id, rep.Id, wh.Id, null, pastDate, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prodPast.Id, null, unit.Id, 5m, 300m, DiscountType.Percentage, 0m, null)], []));
        var invPast = (await invPastResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        await client.PostAsJsonAsync($"api/v1/sales/invoices/{invPast.Id}/approve", new ApproveDocumentRequest(invPast.RowVersion));

        // Sale today for prodCurrent
        var invCurrResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer.Id, rep.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prodCurrent.Id, null, unit.Id, 10m, 400m, DiscountType.Percentage, 0m, null)], []));
        var invCurr = (await invCurrResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        await client.PostAsJsonAsync($"api/v1/sales/invoices/{invCurr.Id}/approve", new ApproveDocumentRequest(invCurr.RowVersion));

        // 1. Never Sold Mode (ReportType = 2)
        var neverResp = await client.GetAsync($"api/v1/reports/non-selling-products?reportType=2&categoryId={cat.Id}");
        neverResp.EnsureSuccessStatusCode();
        var neverData = (await neverResp.Content.ReadFromJsonAsync<NonSellingProductsReportDto>())!;
        Assert.Single(neverData.PagedRows.Items);
        var neverRow = neverData.PagedRows.Items[0];
        Assert.Equal(prodNever.Id, neverRow.ProductId);
        Assert.Equal("PRD-NEVER", neverRow.ProductCode);
        Assert.Equal(50m, neverRow.CurrentStock);
        Assert.Null(neverRow.LastSaleDate);
        Assert.Null(neverRow.LastSalePrice);

        // 2. Not Sold During Current Period (FromDate = today, ToDate = today, ReportType = 1)
        var periodResp = await client.GetAsync($"api/v1/reports/non-selling-products?reportType=1&fromDate={today:yyyy-MM-dd}&toDate={today:yyyy-MM-dd}&categoryId={cat.Id}");
        periodResp.EnsureSuccessStatusCode();
        var periodData = (await periodResp.Content.ReadFromJsonAsync<NonSellingProductsReportDto>())!;
        // Should contain prodNever and prodPast, but NOT prodCurrent!
        var prodIds = periodData.PagedRows.Items.Select(x => x.ProductId).ToList();
        Assert.Contains(prodNever.Id, prodIds);
        Assert.Contains(prodPast.Id, prodIds);
        Assert.DoesNotContain(prodCurrent.Id, prodIds);

        // Check prodPast details in NotSoldDuringPeriod:
        var pastRow = periodData.PagedRows.Items.First(x => x.ProductId == prodPast.Id);
        Assert.Equal(pastDate, pastRow.LastSaleDate);
        Assert.Equal(300m, pastRow.LastSalePrice);
        Assert.Equal(45m, pastRow.CurrentStock); // 50 - 5 = 45

        // 3. Export Non-Selling Products (Excel and PDF)
        var excelResp = await client.GetAsync($"api/v1/reports/non-selling-products/export/excel?reportType=1&categoryId={cat.Id}");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        var excelBytes = await excelResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(excelBytes);

        var pdfResp = await client.GetAsync($"api/v1/reports/non-selling-products/export/pdf?reportType=1&categoryId={cat.Id}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfBytes);
    }

    [Fact]
    public async Task VehiclePerformanceReport_ValidationTests()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Missing vehicle (VehicleId = 0)
        var resp1 = await client.GetAsync("api/v1/reports/vehicle-performance?vehicleId=0");
        Assert.Equal(HttpStatusCode.BadRequest, resp1.StatusCode);

        // 2. FromDate > ToDate
        var resp2 = await client.GetAsync("api/v1/reports/vehicle-performance?vehicleId=1&fromDate=2026-02-01&toDate=2026-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, resp2.StatusCode);

        // 3. Non-existent vehicle
        var resp3 = await client.GetAsync("api/v1/reports/vehicle-performance?vehicleId=99999");
        Assert.Equal(HttpStatusCode.NotFound, resp3.StatusCode);
    }

    [Fact]
    public async Task VehiclePerformanceReport_FullFlow_Calculations_Breakdowns_And_Exports()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Create two sales representatives
        var rep1Resp = await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-V1", "مندوب سيارات أول", "Vehicle Rep One", "0101111000", null, true));
        var rep1 = (await rep1Resp.Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var rep2Resp = await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-V2", "مندوب سيارات ثان", "Vehicle Rep Two", "0102222000", null, true));
        var rep2 = (await rep2Resp.Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        // 2. Create Vehicle
        var vehResp = await client.PostAsJsonAsync("api/v1/vehicles", new CreateVehicleRequest(
            "س ص ع 123", "Toyota", "Hilux", 2022, new DateOnly(2022, 1, 1), 500000m, "CHAS123", "ENG123", 10000m, 1000m, "Vehicle test"));
        vehResp.EnsureSuccessStatusCode();
        var vehicle = (await vehResp.Content.ReadFromJsonAsync<VehicleDto>())!;

        // 3. Assign to Rep 1 on 2026-01-01
        var assign1Resp = await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            vehicle.Id, ResponsiblePersonType.SalesRepresentative, rep1.Id, new DateOnly(2026, 1, 1), 10000m, "Good condition"));
        assign1Resp.EnsureSuccessStatusCode();
        var assign1 = (await assign1Resp.Content.ReadFromJsonAsync<VehicleAssignmentDto>())!;

        // 4. Record and Approve Fuel Expense under Rep 1 on 2026-01-10
        var exp1Resp = await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            vehicle.Id, new DateOnly(2026, 1, 10), VehicleExpenseCategoryType.Fuel, 600m, 10300m, 40m, 15m, "Total Energies", "RCP-001", "بنزين 95"));
        exp1Resp.EnsureSuccessStatusCode();
        var exp1 = (await exp1Resp.Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{exp1.Id}/approve", new ApproveDocumentRequest(exp1.RowVersion));

        // 5. Handover vehicle: End assignment 1 on 2026-01-15, assign to Rep 2 on 2026-01-16
        var endAssignResp = await client.PostAsJsonAsync("api/v1/vehicles/assignments/end", new EndVehicleAssignmentRequest(
            assign1.Id, new DateOnly(2026, 1, 15), 10500m, "Returned clean"));
        endAssignResp.EnsureSuccessStatusCode();

        var assign2Resp = await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            vehicle.Id, ResponsiblePersonType.SalesRepresentative, rep2.Id, new DateOnly(2026, 1, 16), 10500m, "Delivered to Rep 2"));
        assign2Resp.EnsureSuccessStatusCode();

        // 6. Record and Approve Maintenance Expense under Rep 2 on 2026-01-20
        var exp2Resp = await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            vehicle.Id, new DateOnly(2026, 1, 20), VehicleExpenseCategoryType.MaintenanceAndRepairs, 400m, 10800m, null, null, "Auto Service Workshop", "RCP-002", "تغيير تيل فرامل"));
        exp2Resp.EnsureSuccessStatusCode();
        var exp2 = (await exp2Resp.Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{exp2.Id}/approve", new ApproveDocumentRequest(exp2.RowVersion));

        // 7. Record a Draft Expense (should NOT be included in report)
        var expDraftResp = await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            vehicle.Id, new DateOnly(2026, 1, 25), VehicleExpenseCategoryType.WashingAndCleaning, 150m, 10900m, null, null, "Station", "RCP-DRAFT", "غسيل سيارة مسودة"));
        expDraftResp.EnsureSuccessStatusCode();

        // 8. Record and Cancel an Expense (should NOT be included in report)
        var expCancelResp = await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            vehicle.Id, new DateOnly(2026, 1, 26), VehicleExpenseCategoryType.TrafficFines, 300m, 10950m, null, null, "Traffic Dept", "RCP-FINE", "مخالفة ملغاة"));
        expCancelResp.EnsureSuccessStatusCode();
        var expCancel = (await expCancelResp.Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        var approveCancel = await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{expCancel.Id}/approve", new ApproveDocumentRequest(expCancel.RowVersion));
        var approvedCancelExp = (await approveCancel.Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{expCancel.Id}/cancel", new CancelDocumentRequest(approvedCancelExp.RowVersion, "خطأ في تسجيل المخالفة"));

        // 9. Query Full Vehicle Performance Report
        var fullReportResp = await client.GetAsync($"api/v1/reports/vehicle-performance?vehicleId={vehicle.Id}");
        Assert.Equal(HttpStatusCode.OK, fullReportResp.StatusCode);
        var fullReport = (await fullReportResp.Content.ReadFromJsonAsync<VehiclePerformanceReportDto>())!;

        // Summary assertions
        Assert.Equal(vehicle.Id, fullReport.Summary.VehicleId);
        Assert.Equal("س ص ع 123", fullReport.Summary.PlateNumber);
        Assert.Equal("Toyota", fullReport.Summary.Make);
        Assert.Equal("Hilux", fullReport.Summary.Model);
        Assert.Equal(1000m, fullReport.Summary.TotalExpenses); // 600 (Fuel) + 400 (Maintenance), strictly excluding Draft and Cancelled
        Assert.Equal(2, fullReport.Summary.TotalExpenseCount);
        Assert.True(fullReport.Summary.HasMultipleResponsiblePersonsDuringPeriod);
        Assert.Equal("REP-V2", fullReport.Summary.CurrentResponsiblePersonCode);
        Assert.Equal(2, fullReport.Summary.ResponsiblePersonsDuringPeriod.Count);

        // Category breakdown assertions: All 8 categories are present when no ExpenseType filter
        Assert.Equal(8, fullReport.Summary.CategorySummaries.Count);
        var fuelCategory = fullReport.Summary.CategorySummaries.First(c => c.CategoryType == VehicleExpenseCategoryType.Fuel);
        Assert.Equal(600m, fuelCategory.TotalAmount);
        Assert.Equal(1, fuelCategory.ExpenseCount);
        Assert.Equal(60m, fuelCategory.PercentageOfTotal);

        var maintCategory = fullReport.Summary.CategorySummaries.First(c => c.CategoryType == VehicleExpenseCategoryType.MaintenanceAndRepairs);
        Assert.Equal(400m, maintCategory.TotalAmount);
        Assert.Equal(1, maintCategory.ExpenseCount);
        Assert.Equal(40m, maintCategory.PercentageOfTotal);

        // Rows assertions
        Assert.Equal(2, fullReport.PagedRows.Items.Count);
        // Order is descending by date
        var rowMaint = fullReport.PagedRows.Items[0];
        Assert.Equal(exp2.Id, rowMaint.ExpenseId);
        Assert.Equal(VehicleExpenseCategoryType.MaintenanceAndRepairs, rowMaint.CategoryType);
        Assert.Equal("REP-V2", rowMaint.ResponsiblePersonCode);
        Assert.Equal(400m, rowMaint.Amount);

        var rowFuel = fullReport.PagedRows.Items[1];
        Assert.Equal(exp1.Id, rowFuel.ExpenseId);
        Assert.Equal(VehicleExpenseCategoryType.Fuel, rowFuel.CategoryType);
        Assert.Equal("REP-V1", rowFuel.ResponsiblePersonCode); // Preserved historical responsible person at actual expense date!
        Assert.Equal(600m, rowFuel.Amount);
        Assert.Equal(40m, rowFuel.FuelLiters);
        Assert.Equal(15m, rowFuel.PricePerLiter);
        Assert.Equal("RCP-001", rowFuel.ReceiptNumber);

        // 10. Query Filtered by ExpenseType = Fuel
        var fuelReportResp = await client.GetAsync($"api/v1/reports/vehicle-performance?vehicleId={vehicle.Id}&expenseType=1");
        fuelReportResp.EnsureSuccessStatusCode();
        var fuelReport = (await fuelReportResp.Content.ReadFromJsonAsync<VehiclePerformanceReportDto>())!;
        Assert.Equal(600m, fuelReport.Summary.TotalExpenses);
        Assert.Equal(1, fuelReport.Summary.TotalExpenseCount);
        Assert.Single(fuelReport.Summary.CategorySummaries);
        Assert.Equal(VehicleExpenseCategoryType.Fuel, fuelReport.Summary.CategorySummaries[0].CategoryType);
        Assert.Equal(100m, fuelReport.Summary.CategorySummaries[0].PercentageOfTotal);
        Assert.Single(fuelReport.PagedRows.Items);
        Assert.Equal("REP-V1", fuelReport.PagedRows.Items[0].ResponsiblePersonCode);

        // 11. Query Filtered by Date Range (From 2026-01-16 to 2026-01-31)
        var dateReportResp = await client.GetAsync($"api/v1/reports/vehicle-performance?vehicleId={vehicle.Id}&fromDate=2026-01-16&toDate=2026-01-31");
        dateReportResp.EnsureSuccessStatusCode();
        var dateReport = (await dateReportResp.Content.ReadFromJsonAsync<VehiclePerformanceReportDto>())!;
        Assert.Equal(400m, dateReport.Summary.TotalExpenses);
        Assert.Single(dateReport.PagedRows.Items);
        Assert.Equal("REP-V2", dateReport.PagedRows.Items[0].ResponsiblePersonCode);

        // 12. Export to Excel
        var excelResp = await client.GetAsync($"api/v1/reports/vehicle-performance/export/excel?vehicleId={vehicle.Id}");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        var excelBytes = await excelResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(excelBytes);

        // 13. Export to PDF (Arabic RTL)
        var pdfResp = await client.GetAsync($"api/v1/reports/vehicle-performance/export/pdf?vehicleId={vehicle.Id}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfBytes);
    }

    [Fact]
    public async Task CustomersWithoutCollections_Validation_ReturnsBadRequestWhenFromDateIsAfterToDate()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var resp = await client.GetAsync("api/v1/reports/customers-without-collections?fromDate=2026-02-15&toDate=2026-02-01");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task CustomersWithoutCollections_ReportAndExports_CalculatesCorrectlyAndFilters()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Master Data Setup
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر كولكت", "Egypt Collect", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة كولكت", "Cairo Collect", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي كولكت", "Maadi Collect", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep1 = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-CW1", "مندوب كولكت 1", "Rep Collect 1", "0121111001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var rep2 = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-CW2", "مندوب كولكت 2", "Rep Collect 2", "0121111002", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-CW1", "مورد كولكت", "Supplier Collect", "0121111003", null, area!.Id, "Maadi", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة كولكت", "Collect Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة كولكت", "Piece Collect", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-CW1", "صنف كولكت", "Product Collect", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-CW1", "مستودع كولكت", "Maadi Warehouse Collect", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Stock: 1000 items at 50 LE
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, new DateOnly(2026, 1, 1), wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 1000m, 50m, 0m, null)], []));
        var pur = (await purResp.Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion));

        // Create 5 Customers
        // Customer 1: Rep 1 -> will have Cash invoice in period (Excluded)
        var cust1 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-CW01", "عميل محصل فوري", "Cash Collected Customer", "010000001", null, area.Id, "Maadi", 50000m, false, rep1!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer 2: Rep 1 -> will have Credit invoice + Collection voucher in period (Excluded)
        var cust2 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-CW02", "عميل محصل بسند", "Voucher Collected Customer", "010000002", null, area.Id, "Maadi", 50000m, false, rep1.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer 3: Rep 1 -> had collection before period, none in period (Included)
        var cust3 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-CW03", "عميل تحصيل قديم", "Old Collected Customer", "010000003", null, area.Id, "Maadi", 50000m, false, rep1.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer 4: Rep 2 -> never collected in history (Included)
        var cust4 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-CW04", "عميل لم يحصل منه", "Never Collected Customer", "010000004", null, area.Id, "Maadi", 50000m, false, rep2!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer 5: Rep 2 -> cancelled voucher in period (Included)
        var cust5 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-CW05", "عميل سند ملغي", "Cancelled Voucher Customer", "010000005", null, area.Id, "Maadi", 50000m, false, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer 6: Rep 2 -> zero balance, no collection in period (MUST BE EXCLUDED)
        var cust6 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-CW06", "عميل رصيد صفر", "Zero Balance Customer", "010000006", null, area.Id, "Maadi", 50000m, false, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer 7: Rep 2 -> cash sale in Jan (200m) + return in Jan (100m) -> establishes credit/negative balance (-100m) (MUST BE EXCLUDED)
        var cust7 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-CW07", "عميل رصيد دائن", "Credit Balance Customer", "010000007", null, area.Id, "Maadi", 50000m, false, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var inv7Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust7!.Id, rep2.Id, wh.Id, null, new DateOnly(2026, 1, 10), DiscountType.Percentage, 0m, null, SalesPaymentType.Cash, 200m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 2m, 100m, DiscountType.Percentage, 0m, null)], []));
        inv7Resp.EnsureSuccessStatusCode();
        var inv7 = (await inv7Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv7.Id}/approve", new ApproveDocumentRequest(inv7.RowVersion)))
            .EnsureSuccessStatusCode();

        var ret7Resp = await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            inv7.Id, wh.Id, null, new DateOnly(2026, 1, 20), "Return establishing credit balance", null,
            [new SalesReturnLineRequest(inv7.Lines[0].Id, 1m, StockStatus.Available, null, null)]));
        ret7Resp.EnsureSuccessStatusCode();
        var ret7 = (await ret7Resp.Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret7.Id}/approve", new ApproveDocumentRequest(ret7.RowVersion)))
            .EnsureSuccessStatusCode();

        // Customer 8: Rep 2 -> positive balance (800m), BUT made a partial collection (200m) in period (MUST BE EXCLUDED)
        var cust8 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-CW08", "عميل تحصيل جزئي", "Partial Collected Customer", "010000008", null, area.Id, "Maadi", 50000m, false, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var inv8Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust8!.Id, rep2.Id, wh.Id, null, new DateOnly(2026, 2, 5), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 10m, 100m, DiscountType.Percentage, 0m, null)], []));
        inv8Resp.EnsureSuccessStatusCode();
        var inv8 = (await inv8Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv8.Id}/approve", new ApproveDocumentRequest(inv8.RowVersion)))
            .EnsureSuccessStatusCode();

        var v8Resp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, new DateOnly(2026, 2, 12), 200m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            cust8.Id, inv8.Id, null, null, "Partial collection in period", null));
        v8Resp.EnsureSuccessStatusCode();
        var v8 = (await v8Resp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{v8.Id}/approve", new ApproveDocumentRequest(v8.RowVersion)))
            .EnsureSuccessStatusCode();

        // Scenario 1: Cust 1 has an approved invoice on 2026-02-10 with PaidAmount = 200m (Cash collection)
        var inv1Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1!.Id, rep1.Id, wh.Id, null, new DateOnly(2026, 2, 10), DiscountType.Percentage, 0m, null, SalesPaymentType.Cash, 200m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 2m, 100m, DiscountType.Percentage, 0m, null)], []));
        inv1Resp.EnsureSuccessStatusCode();
        var inv1 = (await inv1Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var approveInv1 = await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv1.Id}/approve", new ApproveDocumentRequest(inv1.RowVersion));
        approveInv1.EnsureSuccessStatusCode();

        // Scenario 2: Cust 2 has Credit invoice on 2026-02-05 for 500m + Collection Voucher on 2026-02-15 for 500m
        var inv2Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust2!.Id, rep1.Id, wh.Id, null, new DateOnly(2026, 2, 5), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 5m, 100m, DiscountType.Percentage, 0m, null)], []));
        inv2Resp.EnsureSuccessStatusCode();
        var inv2 = (await inv2Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var approveInv2 = await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv2.Id}/approve", new ApproveDocumentRequest(inv2.RowVersion));
        approveInv2.EnsureSuccessStatusCode();

        var v2Resp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, new DateOnly(2026, 2, 15), 500m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            cust2.Id, inv2.Id, null, null, "Customer 2 collection in period", null));
        v2Resp.EnsureSuccessStatusCode();
        var v2 = (await v2Resp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        var approveV2 = await client.PostAsJsonAsync($"api/v1/financial/vouchers/{v2.Id}/approve", new ApproveDocumentRequest(v2.RowVersion));
        approveV2.EnsureSuccessStatusCode();

        // Scenario 3: Cust 3 had historical invoice & collection on 2026-01-15 (before period). In period has credit invoice for 600m with 0 paid.
        var inv3OldResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust3!.Id, rep1.Id, wh.Id, null, new DateOnly(2026, 1, 15), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 1m, 100m, DiscountType.Percentage, 0m, null)], []));
        inv3OldResp.EnsureSuccessStatusCode();
        var inv3Old = (await inv3OldResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var approveInv3Old = await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv3Old.Id}/approve", new ApproveDocumentRequest(inv3Old.RowVersion));
        approveInv3Old.EnsureSuccessStatusCode();

        var v3OldResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, new DateOnly(2026, 1, 15), 100m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            cust3.Id, inv3Old.Id, null, null, "Old collection before period", null));
        v3OldResp.EnsureSuccessStatusCode();
        var v3Old = (await v3OldResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        var approveV3Old = await client.PostAsJsonAsync($"api/v1/financial/vouchers/{v3Old.Id}/approve", new ApproveDocumentRequest(v3Old.RowVersion));
        approveV3Old.EnsureSuccessStatusCode();

        var inv3Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust3.Id, rep1.Id, wh.Id, null, new DateOnly(2026, 2, 8), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 6m, 100m, DiscountType.Percentage, 0m, null)], []));
        inv3Resp.EnsureSuccessStatusCode();
        var inv3 = (await inv3Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var approveInv3 = await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv3.Id}/approve", new ApproveDocumentRequest(inv3.RowVersion));
        approveInv3.EnsureSuccessStatusCode();

        // Scenario 4: Cust 4 has credit invoice on 2026-02-12 for 1000m with 0 paid. Never collected in history!
        var inv4Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust4!.Id, rep2.Id, wh.Id, null, new DateOnly(2026, 2, 12), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 10m, 100m, DiscountType.Percentage, 0m, null)], []));
        inv4Resp.EnsureSuccessStatusCode();
        var inv4 = (await inv4Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var approveInv4 = await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv4.Id}/approve", new ApproveDocumentRequest(inv4.RowVersion));
        approveInv4.EnsureSuccessStatusCode();

        // Scenario 5: Cust 5 has credit invoice on 2026-02-14 for 800m. A voucher was approved then cancelled!
        var inv5Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust5!.Id, rep2.Id, wh.Id, null, new DateOnly(2026, 2, 14), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 8m, 100m, DiscountType.Percentage, 0m, null)], []));
        inv5Resp.EnsureSuccessStatusCode();
        var inv5 = (await inv5Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var approveInv5 = await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv5.Id}/approve", new ApproveDocumentRequest(inv5.RowVersion));
        approveInv5.EnsureSuccessStatusCode();

        var v5Resp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, new DateOnly(2026, 2, 18), 800m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            cust5.Id, inv5.Id, null, null, "Will be cancelled", null));
        v5Resp.EnsureSuccessStatusCode();
        var v5 = (await v5Resp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        var approveV5 = await client.PostAsJsonAsync($"api/v1/financial/vouchers/{v5.Id}/approve", new ApproveDocumentRequest(v5.RowVersion));
        approveV5.EnsureSuccessStatusCode();
        var approvedV5 = (await approveV5.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        var cancelV5 = await client.PostAsJsonAsync($"api/v1/financial/vouchers/{v5.Id}/cancel", new CancelDocumentRequest(approvedV5.RowVersion, "Cancellation test"));
        cancelV5.EnsureSuccessStatusCode();

        // 2. Query Report for period [2026-02-01 to 2026-02-28]
        var reportResp = await client.GetAsync("api/v1/reports/customers-without-collections?fromDate=2026-02-01&toDate=2026-02-28&pageSize=100");
        reportResp.EnsureSuccessStatusCode();
        var report = (await reportResp.Content.ReadFromJsonAsync<CustomersWithoutCollectionsReportDto>())!;

        // Customer 1 & 2 had actual collections in period -> MUST NOT appear
        Assert.DoesNotContain(report.PagedRows.Items, r => r.CustomerId == cust1.Id);
        Assert.DoesNotContain(report.PagedRows.Items, r => r.CustomerId == cust2.Id);
        Assert.DoesNotContain(report.PagedRows.Items, r => r.CustomerId == cust6.Id); // Zero balance customer excluded
        Assert.DoesNotContain(report.PagedRows.Items, r => r.CustomerId == cust7.Id); // Negative balance customer excluded
        Assert.DoesNotContain(report.PagedRows.Items, r => r.CustomerId == cust8.Id); // Partial collection in period excluded

        // Customer 3, 4, 5 had positive balance and NO approved collection in period -> MUST appear
        var r3 = report.PagedRows.Items.FirstOrDefault(r => r.CustomerId == cust3.Id);
        Assert.NotNull(r3);
        Assert.Equal(new DateOnly(2026, 1, 15), r3.LastCollectionDate);
        Assert.Equal(600m, r3.CurrentOutstandingBalance);
        Assert.Equal(rep1.Id, r3.SalesRepresentativeId);

        var r4 = report.PagedRows.Items.FirstOrDefault(r => r.CustomerId == cust4.Id);
        Assert.NotNull(r4);
        Assert.Null(r4.LastCollectionDate); // Never collected
        Assert.Equal(1000m, r4.CurrentOutstandingBalance);
        Assert.Equal(rep2.Id, r4.SalesRepresentativeId);

        var r5 = report.PagedRows.Items.FirstOrDefault(r => r.CustomerId == cust5.Id);
        Assert.NotNull(r5);
        Assert.Null(r5.LastCollectionDate); // Voucher was cancelled, so no valid collection
        Assert.Equal(800m, r5.CurrentOutstandingBalance);
        Assert.Equal(rep2.Id, r5.SalesRepresentativeId);

        Assert.Equal(3, report.Summary.TotalCustomersCount);
        Assert.Equal(2400m, report.Summary.TotalOutstandingBalance); // 600m + 1000m + 800m

        // 3. Filter by Representative: Rep 1
        var rep1ReportResp = await client.GetAsync($"api/v1/reports/customers-without-collections?fromDate=2026-02-01&toDate=2026-02-28&representativeId={rep1.Id}");
        rep1ReportResp.EnsureSuccessStatusCode();
        var rep1Report = (await rep1ReportResp.Content.ReadFromJsonAsync<CustomersWithoutCollectionsReportDto>())!;

        Assert.Equal("REP-CW1", rep1Report.Summary.RepresentativeCode);
        Assert.DoesNotContain(rep1Report.PagedRows.Items, r => r.CustomerId == cust1.Id);
        Assert.DoesNotContain(rep1Report.PagedRows.Items, r => r.CustomerId == cust2.Id);
        Assert.Contains(rep1Report.PagedRows.Items, r => r.CustomerId == cust3.Id);
        Assert.DoesNotContain(rep1Report.PagedRows.Items, r => r.CustomerId == cust4.Id);

        // 4. Filter by Representative: Rep 2
        var rep2ReportResp = await client.GetAsync($"api/v1/reports/customers-without-collections?fromDate=2026-02-01&toDate=2026-02-28&representativeId={rep2.Id}");
        rep2ReportResp.EnsureSuccessStatusCode();
        var rep2Report = (await rep2ReportResp.Content.ReadFromJsonAsync<CustomersWithoutCollectionsReportDto>())!;

        Assert.Equal("REP-CW2", rep2Report.Summary.RepresentativeCode);
        Assert.Contains(rep2Report.PagedRows.Items, r => r.CustomerId == cust4.Id);
        Assert.Contains(rep2Report.PagedRows.Items, r => r.CustomerId == cust5.Id);
        Assert.DoesNotContain(rep2Report.PagedRows.Items, r => r.CustomerId == cust3.Id);

        // 5. Test Sorting by Balance Descending for Rep 2
        var sortedReportResp = await client.GetAsync($"api/v1/reports/customers-without-collections?fromDate=2026-02-01&toDate=2026-02-28&representativeId={rep2.Id}&sortBy=CurrentBalance&sortDescending=true");
        sortedReportResp.EnsureSuccessStatusCode();
        var sortedReport = (await sortedReportResp.Content.ReadFromJsonAsync<CustomersWithoutCollectionsReportDto>())!;
        var sortedItems = sortedReport.PagedRows.Items;
        Assert.True(sortedItems.Count >= 2);
        var idxCust4 = sortedItems.ToList().FindIndex(r => r.CustomerId == cust4.Id);
        var idxCust5 = sortedItems.ToList().FindIndex(r => r.CustomerId == cust5.Id);
        Assert.True(idxCust4 < idxCust5); // 1000m comes before 800m

        // 6. Test Excel Export
        var excelResp = await client.GetAsync($"api/v1/reports/customers-without-collections/export/excel?fromDate=2026-02-01&toDate=2026-02-28&representativeId={rep1.Id}");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        var excelBytes = await excelResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(excelBytes);

        // 7. Test PDF Export
        var pdfResp = await client.GetAsync($"api/v1/reports/customers-without-collections/export/pdf?fromDate=2026-02-01&toDate=2026-02-28&representativeId={rep1.Id}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfBytes);
    }

    [Fact]
    public async Task InactiveCustomers_Validation_ReturnsBadRequestWhenInactivityDaysIsInvalid()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var resp = await client.GetAsync("api/v1/reports/inactive-customers?inactivityDays=45");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task InactiveCustomers_ReportAndExports_CalculatesCorrectlyAndFilters()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        // 1. Setup master data
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر ركود", "Egypt Inactive", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "الجيزة ركود", "Giza Inactive", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "الدقي ركود", "Dokki Inactive", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep1 = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-IN1", "مندوب ركود 1", "Rep Inactive 1", "0109999001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var rep2 = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-IN2", "مندوب ركود 2", "Rep Inactive 2", "0109999002", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-IN1", "مورد ركود", "Supplier Inactive", "0109999003", null, area!.Id, "Dokki", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة ركود", "Inactive Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة ركود", "Piece Inactive", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-IN1", "صنف ركود", "Product Inactive", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-IN1", "مستودع ركود", "Warehouse Inactive", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Stock: 2000 items
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today.AddDays(-200), wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 2000m, 50m, 0m, null)], []));
        purResp.EnsureSuccessStatusCode();
        var pur = (await purResp.Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // 2. Create Customers
        // Customer A (Rep 1): Recent activity 10 days ago -> Active! Excluded from 30, 60, 90.
        var custA = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-INA", "عميل نشط حديثاً", "Recent Active Customer", "0108888001", null, area.Id, "Dokki", 50000m, false, rep1!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer B (Rep 1): Activity 40 days ago -> Inactive for 30, Active for 60 & 90.
        var custB = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-INB", "عميل راكد 40 يوم", "Inactive 40 Days Customer", "0108888002", null, area.Id, "Dokki", 50000m, false, rep1.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer C (Rep 1): Activity 65 days ago (Sale 80, Collection 70, Return 65) -> Inactive for 30 & 60, Active for 90.
        var custC = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-INC", "عميل راكد 65 يوم", "Inactive 65 Days Customer", "0108888003", null, area.Id, "Dokki", 50000m, false, rep1.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer D (Rep 2): Zero balance customer! Activity 100 days ago. -> Inactive for 30, 60, 90. Balance = 0.
        var custD = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-IND", "عميل رصيد صفر راكد", "Zero Balance Inactive Customer", "0108888004", null, area.Id, "Dokki", 50000m, false, rep2!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer E (Rep 2): Negative balance customer! Sale 110 days ago + return 105 days ago -> Balance < 0.
        var custE = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-INE", "عميل رصيد سالب راكد", "Negative Balance Inactive Customer", "0108888005", null, area.Id, "Dokki", 50000m, false, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer F (Rep 2): No activity ever! Created 120 days ago.
        var custF = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-INF", "عميل بدون حركات نهائياً", "No Activity Inactive Customer", "0108888006", null, area.Id, "Dokki", 50000m, false, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Customer G (Rep 2): Had sale 100 days ago. Has DRAFT invoice 5 days ago and CANCELLED voucher 2 days ago.
        var custG = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-ING", "عميل حركات مسودة وملغاة", "Draft Cancelled Inactive Customer", "0108888007", null, area.Id, "Dokki", 50000m, false, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Backdate Customer F creation date to 120 days ago in DB
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var customerFEntity = await db.Customers.FindAsync(custF!.Id);
            if (customerFEntity is not null)
            {
                customerFEntity.CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-120);
                await db.SaveChangesAsync();
            }
        }

        // Transactions:
        // Cust A: Approved Credit sale 10 days ago
        var invAResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custA!.Id, rep1.Id, wh.Id, null, today.AddDays(-10), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 1m, 100m, DiscountType.Percentage, 0m, null)], []));
        invAResp.EnsureSuccessStatusCode();
        var invA = (await invAResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invA.Id}/approve", new ApproveDocumentRequest(invA.RowVersion)))
            .EnsureSuccessStatusCode();

        // Cust B: Approved Credit sale 40 days ago
        var invBResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custB!.Id, rep1.Id, wh.Id, null, today.AddDays(-40), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 5m, 100m, DiscountType.Percentage, 0m, null)], []));
        invBResp.EnsureSuccessStatusCode();
        var invB = (await invBResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invB.Id}/approve", new ApproveDocumentRequest(invB.RowVersion)))
            .EnsureSuccessStatusCode();

        // Cust C: Credit sale 80 days ago, Collection voucher 70 days ago, Sales return 65 days ago
        var invCResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custC!.Id, rep1.Id, wh.Id, null, today.AddDays(-80), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 5m, 100m, DiscountType.Percentage, 0m, null)], []));
        invCResp.EnsureSuccessStatusCode();
        var invC = (await invCResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invC.Id}/approve", new ApproveDocumentRequest(invC.RowVersion)))
            .EnsureSuccessStatusCode();

        var vCResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today.AddDays(-70), 200m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            custC.Id, invC.Id, null, null, "Collection 70 days ago", null));
        vCResp.EnsureSuccessStatusCode();
        var vC = (await vCResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vC.Id}/approve", new ApproveDocumentRequest(vC.RowVersion)))
            .EnsureSuccessStatusCode();

        var retCResp = await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            invC.Id, wh.Id, null, today.AddDays(-65), "Return 65 days ago", null,
            [new SalesReturnLineRequest(invC.Lines[0].Id, 1m, StockStatus.Available, null, null)]));
        retCResp.EnsureSuccessStatusCode();
        var retC = (await retCResp.Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{retC.Id}/approve", new ApproveDocumentRequest(retC.RowVersion)))
            .EnsureSuccessStatusCode();

        // Cust D: Credit sale 100 days ago (300m), Collection voucher 100 days ago (300m) -> Balance = 0m
        var invDResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custD!.Id, rep2.Id, wh.Id, null, today.AddDays(-100), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 3m, 100m, DiscountType.Percentage, 0m, null)], []));
        invDResp.EnsureSuccessStatusCode();
        var invD = (await invDResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invD.Id}/approve", new ApproveDocumentRequest(invD.RowVersion)))
            .EnsureSuccessStatusCode();

        var vDResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today.AddDays(-100), 300m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            custD.Id, invD.Id, null, null, "Full collection 100 days ago", null));
        vDResp.EnsureSuccessStatusCode();
        var vD = (await vDResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vD.Id}/approve", new ApproveDocumentRequest(vD.RowVersion)))
            .EnsureSuccessStatusCode();

        // Cust E: Cash sale 110 days ago (200m) + Return 105 days ago (100m) -> Negative balance (-100m)
        var invEResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custE!.Id, rep2.Id, wh.Id, null, today.AddDays(-110), DiscountType.Percentage, 0m, null, SalesPaymentType.Cash, 200m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 2m, 100m, DiscountType.Percentage, 0m, null)], []));
        invEResp.EnsureSuccessStatusCode();
        var invE = (await invEResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invE.Id}/approve", new ApproveDocumentRequest(invE.RowVersion)))
            .EnsureSuccessStatusCode();

        var retEResp = await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            invE.Id, wh.Id, null, today.AddDays(-105), "Cash return establishing credit balance", null,
            [new SalesReturnLineRequest(invE.Lines[0].Id, 1m, StockStatus.Available, null, null)]));
        retEResp.EnsureSuccessStatusCode();
        var retE = (await retEResp.Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{retE.Id}/approve", new ApproveDocumentRequest(retE.RowVersion)))
            .EnsureSuccessStatusCode();

        // Cust G: Sale 100 days ago. DRAFT sale 5 days ago (not approved). Cancelled collection 2 days ago.
        var invGResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custG!.Id, rep2.Id, wh.Id, null, today.AddDays(-100), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 4m, 100m, DiscountType.Percentage, 0m, null)], []));
        invGResp.EnsureSuccessStatusCode();
        var invG = (await invGResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invG.Id}/approve", new ApproveDocumentRequest(invG.RowVersion)))
            .EnsureSuccessStatusCode();

        // Draft invoice 5 days ago (intentionally NOT approved)
        var draftInvResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custG.Id, rep2.Id, wh.Id, null, today.AddDays(-5), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 1m, 100m, DiscountType.Percentage, 0m, null)], []));
        draftInvResp.EnsureSuccessStatusCode();

        // Cancelled voucher 2 days ago
        var vGResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today.AddDays(-2), 400m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            custG.Id, invG.Id, null, null, "Will be cancelled", null));
        vGResp.EnsureSuccessStatusCode();
        var vG = (await vGResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        var approveVG = await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vG.Id}/approve", new ApproveDocumentRequest(vG.RowVersion));
        approveVG.EnsureSuccessStatusCode();
        var approvedVG = (await approveVG.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vG.Id}/cancel", new CancelDocumentRequest(approvedVG.RowVersion, "Cancel test")))
            .EnsureSuccessStatusCode();

        // 3. Test Inactive Customers for 30 Days
        var rep30Resp = await client.GetAsync("api/v1/reports/inactive-customers?inactivityDays=30&pageSize=100");
        rep30Resp.EnsureSuccessStatusCode();
        var rep30 = (await rep30Resp.Content.ReadFromJsonAsync<InactiveCustomersReportDto>())!;

        // Cust A (10 days ago) must be EXCLUDED
        Assert.DoesNotContain(rep30.PagedRows.Items, r => r.CustomerId == custA.Id);

        // Cust B (40 days ago), Cust C (65 days ago), Cust D (100 days ago), Cust E (105 days ago), Cust F (120 days ago), Cust G (100 days ago) must be INCLUDED
        var rowB = rep30.PagedRows.Items.FirstOrDefault(r => r.CustomerId == custB.Id);
        Assert.NotNull(rowB);
        Assert.Equal(today.AddDays(-40), rowB.LastSaleDate);
        Assert.Equal(today.AddDays(-40), rowB.LastActivityDate);
        Assert.Equal(40, rowB.DaysSinceLastActivity);
        Assert.Equal(500m, rowB.CurrentOutstandingBalance);

        var rowC = rep30.PagedRows.Items.FirstOrDefault(r => r.CustomerId == custC.Id);
        Assert.NotNull(rowC);
        Assert.Equal(today.AddDays(-80), rowC.LastSaleDate);
        Assert.Equal(today.AddDays(-70), rowC.LastCollectionDate);
        Assert.Equal(today.AddDays(-65), rowC.LastActivityDate); // Latest from return!
        Assert.Equal(65, rowC.DaysSinceLastActivity);

        var rowD = rep30.PagedRows.Items.FirstOrDefault(r => r.CustomerId == custD.Id);
        Assert.NotNull(rowD);
        Assert.Equal(0m, rowD.CurrentOutstandingBalance); // Zero balance preserved!
        Assert.Equal(100, rowD.DaysSinceLastActivity);

        var rowE = rep30.PagedRows.Items.FirstOrDefault(r => r.CustomerId == custE.Id);
        Assert.NotNull(rowE);
        Assert.Equal(-100m, rowE.CurrentOutstandingBalance); // Negative balance preserved!
        Assert.Equal(105, rowE.DaysSinceLastActivity);

        var rowF = rep30.PagedRows.Items.FirstOrDefault(r => r.CustomerId == custF.Id);
        Assert.NotNull(rowF);
        Assert.Null(rowF.LastSaleDate);
        Assert.Null(rowF.LastCollectionDate);
        Assert.Null(rowF.LastActivityDate); // Never had business activity!
        Assert.Equal(120, rowF.DaysSinceLastActivity); // Computed from creation date!

        var rowG = rep30.PagedRows.Items.FirstOrDefault(r => r.CustomerId == custG.Id);
        Assert.NotNull(rowG);
        Assert.Equal(today.AddDays(-100), rowG.LastActivityDate); // Draft and cancelled ignored!
        Assert.Equal(100, rowG.DaysSinceLastActivity);

        // 4. Test Inactive Customers for 60 Days
        var rep60Resp = await client.GetAsync("api/v1/reports/inactive-customers?inactivityDays=60&pageSize=100");
        rep60Resp.EnsureSuccessStatusCode();
        var rep60 = (await rep60Resp.Content.ReadFromJsonAsync<InactiveCustomersReportDto>())!;

        // Cust A (10 days) and Cust B (40 days) must be EXCLUDED
        Assert.DoesNotContain(rep60.PagedRows.Items, r => r.CustomerId == custA.Id);
        Assert.DoesNotContain(rep60.PagedRows.Items, r => r.CustomerId == custB.Id);

        // Cust C (65 days), D (100 days), E (105 days), F (120 days), G (100 days) must be INCLUDED
        Assert.Contains(rep60.PagedRows.Items, r => r.CustomerId == custC.Id);
        Assert.Contains(rep60.PagedRows.Items, r => r.CustomerId == custD.Id);
        Assert.Contains(rep60.PagedRows.Items, r => r.CustomerId == custE.Id);
        Assert.Contains(rep60.PagedRows.Items, r => r.CustomerId == custF.Id);
        Assert.Contains(rep60.PagedRows.Items, r => r.CustomerId == custG.Id);

        // 5. Test Inactive Customers for 90 Days
        var rep90Resp = await client.GetAsync("api/v1/reports/inactive-customers?inactivityDays=90&pageSize=100");
        rep90Resp.EnsureSuccessStatusCode();
        var rep90 = (await rep90Resp.Content.ReadFromJsonAsync<InactiveCustomersReportDto>())!;

        // Cust A (10 days), Cust B (40 days), Cust C (65 days) must be EXCLUDED
        Assert.DoesNotContain(rep90.PagedRows.Items, r => r.CustomerId == custA.Id);
        Assert.DoesNotContain(rep90.PagedRows.Items, r => r.CustomerId == custB.Id);
        Assert.DoesNotContain(rep90.PagedRows.Items, r => r.CustomerId == custC.Id);

        // Cust D (100 days), E (105 days), F (120 days), G (100 days) must be INCLUDED
        Assert.Contains(rep90.PagedRows.Items, r => r.CustomerId == custD.Id);
        Assert.Contains(rep90.PagedRows.Items, r => r.CustomerId == custE.Id);
        Assert.Contains(rep90.PagedRows.Items, r => r.CustomerId == custF.Id);
        Assert.Contains(rep90.PagedRows.Items, r => r.CustomerId == custG.Id);

        // 6. Test Representative Filter (Rep 1 vs Rep 2)
        var rep1FilterResp = await client.GetAsync($"api/v1/reports/inactive-customers?inactivityDays=30&representativeId={rep1.Id}");
        rep1FilterResp.EnsureSuccessStatusCode();
        var rep1Report = (await rep1FilterResp.Content.ReadFromJsonAsync<InactiveCustomersReportDto>())!;
        Assert.Equal("REP-IN1", rep1Report.Summary.RepresentativeCode);
        Assert.Contains(rep1Report.PagedRows.Items, r => r.CustomerId == custB.Id);
        Assert.Contains(rep1Report.PagedRows.Items, r => r.CustomerId == custC.Id);
        Assert.DoesNotContain(rep1Report.PagedRows.Items, r => r.CustomerId == custD.Id);

        // 7. Test Sorting by Balance Descending
        var sortResp = await client.GetAsync($"api/v1/reports/inactive-customers?inactivityDays=30&representativeId={rep2.Id}&sortBy=CurrentBalance&sortDescending=true");
        sortResp.EnsureSuccessStatusCode();
        var sortReport = (await sortResp.Content.ReadFromJsonAsync<InactiveCustomersReportDto>())!;
        var sortedRows = sortReport.PagedRows.Items.ToList();
        var idxD = sortedRows.FindIndex(r => r.CustomerId == custD.Id); // 0m
        var idxE = sortedRows.FindIndex(r => r.CustomerId == custE.Id); // -100m
        Assert.True(idxD < idxE); // 0m comes before -100m in descending order

        // 8. Test Excel Export
        var excelResp = await client.GetAsync("api/v1/reports/inactive-customers/export/excel?inactivityDays=30");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        var excelBytes = await excelResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(excelBytes);

        // 9. Test PDF Export
        var pdfResp = await client.GetAsync("api/v1/reports/inactive-customers/export/pdf?inactivityDays=30&lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfBytes);
    }

    [Fact]
    public async Task RepresentativeAndCustomerPerformance_IncludeCashAndPartialInvoiceReceipts_WithoutDoubleCounting_AndRespectRepReassignment()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر 3", "Egypt 3", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة 3", "Cairo 3", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي 3", "Maadi 3", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var repA = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-COL-A", "مندوب تحصيل أ", "Collection Rep A", "0101110001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var repB = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-COL-B", "مندوب تحصيل ب", "Collection Rep B", "0101110002", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var cust = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-COL-1", "عميل تحصيل موحد", "Unified Collection Customer", "0102220001", null,
            area!.Id, "Maadi", 100000m, false, repA!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var custLaterPaid = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-COL-2", "عميل سداد لاحق", "Later Paid Customer", "0102220002", null,
            area.Id, "Maadi", 100000m, false, repB!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-COL-1", "مورد تحصيل", "Collection Supplier", "0103330001", null, area.Id, "Maadi", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة تحصيل", "Col Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة تحصيل", "Col Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-COL-1", "منتج تحصيل", "Col Prod", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-COL-1", "مستودع تحصيل", "Col Wh", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var janDate = new DateOnly(2026, 1, 15);
        var febDate = new DateOnly(2026, 2, 5);

        // Initial stock (100 units @ 500)
        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, janDate, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 100m, 500m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // 1. Rep A Cash Invoice: 3,000 paid on invoice (0 vouchers)
        var cashInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust!.Id, repA.Id, wh.Id, null, janDate, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 3000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 3m, 1000m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Sales.SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{cashInv.Id}/approve", new ApproveDocumentRequest(cashInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // 2. Rep A Partial Invoice: 7,500 total, 2,500 paid on invoice (remaining 5,000)
        var partInvA = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, repA.Id, wh.Id, null, janDate, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 2500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 5m, 1500m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Sales.SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{partInvA.Id}/approve", new ApproveDocumentRequest(partInvA.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Linked CustomerCollection Voucher on Rep A's Partial invoice: 1,500 (remaining becomes 3,500)
        var linkedVch = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, janDate.AddDays(5), 1500m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            cust.Id, partInvA.Id, null, null, "Linked collection", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{linkedVch.Id}/approve", new ApproveDocumentRequest(linkedVch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 4. Reassign customer to Rep B and issue a Partial invoice (1,000 total, 400 paid on invoice -> remaining 600)
        var updCust = await client.PutAsJsonAsync($"api/v1/customers/{cust.Id}", new UpdateCustomerRequest(
            cust.Code, cust.NameAr, cust.NameEn, cust.Phone, cust.Email, cust.AreaId, cust.DetailedAddress,
            cust.CreditLimit, cust.HasUnlimitedCredit, repB.Id, true, cust.RowVersion));
        updCust.EnsureSuccessStatusCode();

        var partInvB = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, repB.Id, wh.Id, null, febDate, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 400m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 1m, 1000m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Sales.SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{partInvB.Id}/approve", new ApproveDocumentRequest(partInvB.RowVersion)))
            .EnsureSuccessStatusCode();

        // 5. Unlinked CustomerCollection Voucher for cust (now owned by Rep B): 200 -> cust total balance = 3,500 + 600 - 200 = 3,900
        var unlinkedVch = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, febDate, 200m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            cust.Id, null, null, null, "On-account collection", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{unlinkedVch.Id}/approve", new ApproveDocumentRequest(unlinkedVch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 6. Cust 2: Credit invoice in Jan (1,000, Paid=0), collected via voucher in Feb (300)
        var creditInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custLaterPaid!.Id, repB.Id, wh.Id, null, janDate, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 1m, 1000m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Sales.SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{creditInv.Id}/approve", new ApproveDocumentRequest(creditInv.RowVersion)))
            .EnsureSuccessStatusCode();

        var febVchCust2 = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, febDate, 300m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            custLaterPaid.Id, creditInv.Id, null, null, "Feb payment on Jan invoice", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{febVchCust2.Id}/approve", new ApproveDocumentRequest(febVchCust2.RowVersion)))
            .EnsureSuccessStatusCode();

        // Verify Representative Performance Report (No double counting across Rep A & Rep B!)
        var repReport = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>("api/v1/reports/representative-performance?pageSize=50"))!;
        var rowA = repReport.PagedRows.Items.First(r => r.RepresentativeId == repA.Id);
        var rowB = repReport.PagedRows.Items.First(r => r.RepresentativeId == repB.Id);

        // Rep A: Cash (3000) + Partial init (2500) + Linked voucher (1500) = 7,000; current customer moved to Rep B -> 0 balance
        Assert.Equal(7000m, rowA.CollectionsAmount);
        Assert.Equal(0m, rowA.OutstandingCustomerBalance);

        // Rep B: Partial init (400) + Unlinked voucher (200) + Cust2 Feb voucher (300) = 900; Balances: 3900 + 700 = 4600
        Assert.Equal(900m, rowB.CollectionsAmount);
        Assert.Equal(4600m, rowB.OutstandingCustomerBalance);

        // Totals equal exact system collections (7000 + 900 = 7900) and balances (4600) with zero double counting
        Assert.Equal(7900m, repReport.Summary.TotalCollectionsAmount);
        Assert.Equal(4600m, repReport.Summary.TotalOutstandingCustomerBalances);

        // Verify Customer Performance Report for cust: 3000 + 2500 + 1500 + 400 + 200 = 7600
        var custReport = (await client.GetFromJsonAsync<CustomerPerformanceReportDto>($"api/v1/reports/customer-performance?customerId={cust.Id}"))!;
        var custPerfRow = Assert.Single(custReport.PagedRows.Items);
        Assert.Equal(7600m, custPerfRow.CollectionsAmount);
        Assert.Equal(3900m, custPerfRow.OutstandingBalance);

        // Verify Customers Without Collections for Jan (2026-01-01..2026-01-31):
        // custLaterPaid only paid in Feb (not Jan), so must STILL appear in Jan's Customers Without Collections!
        var noColJan = (await client.GetFromJsonAsync<CustomersWithoutCollectionsReportDto>(
            "api/v1/reports/customers-without-collections?fromDate=2026-01-01&toDate=2026-01-31&pageSize=50"))!;
        Assert.Contains(noColJan.PagedRows.Items, r => r.CustomerId == custLaterPaid.Id && r.LastCollectionDate == febDate);
    }

    [Fact]
    public async Task RepresentativePerformance_UnassignedHistoricalInvoices_LinkedAndUnlinkedVouchers_ExportsAndCancellationReconcile()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep1 = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-R1", "مندوب أول", "Rep One", "0101000001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var rep2 = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-R2", "مندوب ثاني", "Rep Two", "0101000002", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var mainWh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-REC-MAIN", "مخزن رئيسي", "Main Rec Wh", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();
        var wh1 = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-REC-1", "مخزن 1", "Warehouse One", WarehouseType.SubWarehouse, rep1!.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();
        var wh2 = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-REC-2", "مخزن 2", "Warehouse Two", WarehouseType.SubWarehouse, rep2!.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var cust1 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-REC-1", "عميل 1", "Cust One", "0102000001", null, area!.Id, "Maadi", 100000m, false, rep1.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var custNoRep = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-REC-NOREP", "عميل قديم", "Legacy NoRep Cust", "0102000002", null, area.Id, "Maadi", 100000m, false, rep1.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-REC-1", "مورد", "Supplier Rec", "0103000001", null, area.Id, "Maadi", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-REC-1", "صنف", "Prod Rec", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        // Purchase stock into mainWh and transfer 60 each to wh1 and wh2
        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, mainWh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 150m, 50m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        foreach (var targetWhId in new[] { wh1!.Id, wh2!.Id })
        {
            var trn = (await (await client.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
                InventoryDocumentType.WarehouseTransfer, null, today, mainWh.Id, targetWhId, "Stock sub wh", null,
                [new InventoryDocumentLineRequest(prod.Id, null, unit.Id, 60m, 0m, StockStatus.Available, null, null, null)])))
                .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
            (await client.PostAsJsonAsync($"api/v1/inventory/documents/{trn.Id}/approve", new ApproveDocumentRequest(trn.RowVersion)))
                .EnsureSuccessStatusCode();
        }

        // 1. Rep1 WH1 Partial invoice: 2,000 total, 500 paid on invoice -> SalesReceipt 500
        var invRep1 = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1!.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod!.Id, null, unit!.Id, 20m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invRep1.Id}/approve", new ApproveDocumentRequest(invRep1.RowVersion)))
            .EnsureSuccessStatusCode();

        // 2. Unlinked CustomerCollection for cust1 (Rep1) = 400
        var unlinkedVch = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 400m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, cust1.Id, null, null, null, "Unlinked Rep1", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{unlinkedVch.Id}/approve", new ApproveDocumentRequest(unlinkedVch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Cancelled Cash invoice (900) and Cancelled Voucher (250) on Rep1 -> must NOT appear in collections
        var cancelledInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 900m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 9m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        cancelledInv = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{cancelledInv.Id}/approve", new ApproveDocumentRequest(cancelledInv.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{cancelledInv.Id}/cancel", new CancelDocumentRequest(cancelledInv.RowVersion, "Void sale")))
            .EnsureSuccessStatusCode();

        var cancelledVch = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 250m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, cust1.Id, invRep1.Id, null, null, "Cancelled vch", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        cancelledVch = (await (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{cancelledVch.Id}/approve", new ApproveDocumentRequest(cancelledVch.RowVersion)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{cancelledVch.Id}/cancel", new CancelDocumentRequest(cancelledVch.RowVersion, "Void collection")))
            .EnsureSuccessStatusCode();

        // 4. Historical NULL-rep invoice in WH1 (Cust1, 2,000 total, 1,000 paid on invoice) + Return (200)
        var nullWh1Inv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 1000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 20m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        nullWh1Inv = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{nullWh1Inv.Id}/approve", new ApproveDocumentRequest(nullWh1Inv.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        var retNullInv = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            nullWh1Inv.Id, wh1.Id, null, today, "Return on historical invoice", null,
            [new SalesReturnLineRequest(nullWh1Inv.Lines[0].Id, 2m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{retNullInv.Id}/approve", new ApproveDocumentRequest(retNullInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // 5. Historical NULL-rep Cash invoice in WH2 (700 paid) & Credit invoice on legacy no-rep customer (350)
        var nullWh2Inv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custNoRep!.Id, rep2!.Id, wh2.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 700m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 7m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{nullWh2Inv.Id}/approve", new ApproveDocumentRequest(nullWh2Inv.RowVersion)))
            .EnsureSuccessStatusCode();

        // Legacy Credit invoice (4 units @ 100 = 400) for NULL-rep customer balance test
        var nullCreditInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            custNoRep.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 4m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{nullCreditInv.Id}/approve", new ApproveDocumentRequest(nullCreditInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // 6. Rep2 WH2 Cash invoice (600 paid)
        var invRep2 = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep2.Id, wh2.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 600m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 6m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invRep2.Id}/approve", new ApproveDocumentRequest(invRep2.RowVersion)))
            .EnsureSuccessStatusCode();

        // Simulate legacy NULL SalesRepresentativeId on nullWh1Inv, nullWh2Inv, nullCreditInv, and custNoRep
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SalesInvoices
                .Where(i => i.Id == nullWh1Inv.Id || i.Id == nullWh2Inv.Id || i.Id == nullCreditInv.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.SalesRepresentativeId, (int?)null));
            await db.Customers
                .Where(c => c.Id == custNoRep.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.SalesRepresentativeId, (int?)null));
        }

        // 7. Linked CustomerCollection voucher (300) on nullWh1Inv -> must remain Unassigned (NOT attributed to cust1's current Rep1!)
        var linkedToNullInvVch = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 300m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, cust1.Id, nullWh1Inv.Id, null, null, "Linked to NULL-rep inv", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{linkedToNullInvVch.Id}/approve", new ApproveDocumentRequest(linkedToNullInvVch.RowVersion)))
            .EnsureSuccessStatusCode();

        // VERIFY 1: Representative Performance (All)
        var allReport = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>("api/v1/reports/representative-performance?pageSize=50"))!;
        Assert.Equal(2, allReport.Summary.TotalRepresentatives); // Excludes Unassigned reconciliation row

        var rowRep1 = allReport.PagedRows.Items.Single(r => r.RepresentativeId == rep1.Id);
        var rowRep2 = allReport.PagedRows.Items.Single(r => r.RepresentativeId == rep2.Id);
        var rowUnassigned = allReport.PagedRows.Items.Single(r => r.RepresentativeId == 0);

        Assert.Equal("-", rowUnassigned.RepresentativeCode);
        Assert.Equal("غير محدد", rowUnassigned.RepresentativeNameAr);
        Assert.Equal("Unassigned Representative", rowUnassigned.RepresentativeNameEn);

        // Rep1 collections: 500 (invRep1) + 400 (unlinked cust1) = 900 (no cancelled, no nullWh1Inv 1000, no linkedToNullInvVch 300)
        Assert.Equal(900m, rowRep1.CollectionsAmount);
        Assert.Equal(600m, rowRep2.CollectionsAmount);

        // Unassigned: 3 invoices (2000 + 700 + 400 = 3100 gross), returns = 200, net = 2900, collections = 1000 + 300 + 700 = 2000, balance = 400 (custNoRep)
        Assert.Equal(3, rowUnassigned.InvoicesCount);
        Assert.Equal(3100m, rowUnassigned.GrossSales);
        Assert.Equal(200m, rowUnassigned.ReturnsAmount);
        Assert.Equal(2900m, rowUnassigned.NetSales);
        Assert.Equal(2000m, rowUnassigned.CollectionsAmount);
        Assert.Equal(400m, rowUnassigned.OutstandingCustomerBalance);

        // Reconcile Assigned + Unassigned = Company-Wide Collections (900 + 600 = 1500; 1500 + 2000 = 3500)
        Assert.Equal(1500m, allReport.Summary.AssignedCollectionsAmount);
        Assert.Equal(2000m, allReport.Summary.UnassignedCollectionsAmount);
        Assert.Equal(3500m, allReport.Summary.TotalCollectionsAmount);

        // VERIFY 2: Individual Rep filter excludes Unassigned
        var rep1Only = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>($"api/v1/reports/representative-performance?representativeId={rep1.Id}"))!;
        Assert.Single(rep1Only.PagedRows.Items);
        Assert.DoesNotContain(rep1Only.PagedRows.Items, r => r.RepresentativeId == 0);
        Assert.Equal(900m, rep1Only.Summary.AssignedCollectionsAmount);
        Assert.Equal(0m, rep1Only.Summary.UnassignedCollectionsAmount);
        Assert.Equal(900m, rep1Only.Summary.TotalCollectionsAmount);

        // VERIFY 3: Customer Performance filters & Company-Wide Reconciliation
        var custPerfAll = (await client.GetFromJsonAsync<CustomerPerformanceReportDto>("api/v1/reports/customer-performance?pageSize=50"))!;
        Assert.Equal(allReport.Summary.TotalCollectionsAmount, custPerfAll.Summary.TotalCollectionsAmount);

        var custPerfRep1 = (await client.GetFromJsonAsync<CustomerPerformanceReportDto>($"api/v1/reports/customer-performance?representativeId={rep1.Id}"))!;
        Assert.Equal(900m, custPerfRep1.Summary.TotalCollectionsAmount);

        // VERIFY 4: WarehouseId filter in API + Excel + PDF exports
        var wh1Report = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>($"api/v1/reports/representative-performance?warehouseId={wh1.Id}"))!;
        var wh1Unassigned = wh1Report.PagedRows.Items.Single(r => r.RepresentativeId == 0);
        Assert.Equal(1300m, wh1Unassigned.CollectionsAmount); // Only WH1 (1000 + 300), excludes WH2 (700)
        Assert.Equal(2200m, wh1Report.Summary.TotalCollectionsAmount); // Rep1 (900) + WH1 Unassigned (1300)

        var excelBytes = await (await client.GetAsync($"api/v1/reports/representative-performance/export/excel?warehouseId={wh1.Id}"))
            .Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(excelBytes);
        using (var ms = new MemoryStream(excelBytes))
        using (var wb = new XLWorkbook(ms))
        {
            var sheetText = string.Join(" | ", wb.Worksheet(1).CellsUsed().Select(c => c.GetString()));
            Assert.Contains("Unassigned Representative", sheetText);
            Assert.DoesNotContain("Rep Two", sheetText);
        }

        var pdfBytes = await (await client.GetAsync($"api/v1/reports/representative-performance/export/pdf?warehouseId={wh1.Id}&lang=en"))
            .Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdfBytes);
    }

    [Fact]
    public async Task Reports_RbacEnforcement_SeparatesReportsViewAndExportAcrossAllEndpoints()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // Seed minimal catalog + vehicle so parameterized report routes validate and return 200
        var cat = (await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة", "Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>())!;
        var prod = (await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-RBAC-01", "صنف", "Item", null, cat.Id, unit.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var veh = (await (await admin.PostAsJsonAsync("api/v1/vehicles", new CreateVehicleRequest(
            "RBAC-1", "Toyota", "Hilux", 2023, new DateOnly(2023, 1, 1), 400000m, "CH-RBAC", "EN-RBAC", 1000m, 500m, null)))
            .Content.ReadFromJsonAsync<VehicleDto>())!;

        string[] queryUrls =
        [
            "api/v1/reports/representative-performance",
            "api/v1/reports/customer-performance",
            "api/v1/reports/product-performance",
            $"api/v1/reports/product-performance/{prod.Id}/reps",
            "api/v1/reports/sales",
            "api/v1/reports/purchases",
            "api/v1/reports/inventory",
            "api/v1/reports/party-balances?partyType=Customer",
            "api/v1/reports/cash-bank",
            "api/v1/reports/expenses",
            "api/v1/reports/master-data-summary?summaryType=Customer",
            "api/v1/reports/non-selling-products",
            $"api/v1/reports/vehicle-performance?vehicleId={veh.Id}",
            "api/v1/reports/customers-without-collections",
            "api/v1/reports/inactive-customers"
        ];

        string[] exportUrls =
        [
            "api/v1/reports/representative-performance/export/excel",
            "api/v1/reports/representative-performance/export/pdf?lang=en",
            "api/v1/reports/customer-performance/export/excel",
            "api/v1/reports/customer-performance/export/pdf?lang=en",
            "api/v1/reports/product-performance/export/excel",
            "api/v1/reports/product-performance/export/pdf?lang=en",
            "api/v1/reports/sales/export/excel",
            "api/v1/reports/sales/export/pdf?lang=en",
            "api/v1/reports/purchases/export/excel",
            "api/v1/reports/purchases/export/pdf?lang=en",
            "api/v1/reports/inventory/export/excel",
            "api/v1/reports/inventory/export/pdf?lang=en",
            "api/v1/reports/party-balances/export/excel?partyType=Customer",
            "api/v1/reports/party-balances/export/pdf?partyType=Customer&lang=en",
            "api/v1/reports/cash-bank/export/excel",
            "api/v1/reports/cash-bank/export/pdf?lang=en",
            "api/v1/reports/expenses/export/excel",
            "api/v1/reports/expenses/export/pdf?lang=en",
            "api/v1/reports/master-data-summary/export/excel?summaryType=Customer",
            "api/v1/reports/master-data-summary/export/pdf?summaryType=Customer&lang=en",
            "api/v1/reports/non-selling-products/export/excel",
            "api/v1/reports/non-selling-products/export/pdf?lang=en",
            $"api/v1/reports/vehicle-performance/export/excel?vehicleId={veh.Id}",
            $"api/v1/reports/vehicle-performance/export/pdf?vehicleId={veh.Id}&lang=en",
            "api/v1/reports/customers-without-collections/export/excel",
            "api/v1/reports/customers-without-collections/export/pdf?lang=en",
            "api/v1/reports/inactive-customers/export/excel",
            "api/v1/reports/inactive-customers/export/pdf?lang=en"
        ];

        // 1. Anonymous requests return 401
        var anon = factory.CreateClient();
        foreach (var url in queryUrls.Concat(exportUrls))
        {
            var resp = await anon.GetAsync(url);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        // 2. User without Reports permissions receives 403 across all 15 queries and 28 exports
        var noReportClient = await factory.CreateUserClientAsync("sales_only_rpt", "User@12345", [Permissions.Sales.View], []);
        foreach (var url in queryUrls.Concat(exportUrls))
        {
            var resp = await noReportClient.GetAsync(url);
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        }

        // 3. Reports.View-only user gets 200 on all 15 query endpoints, 403 on all 28 exports
        var viewOnlyClient = await factory.CreateUserClientAsync("rpt_viewer", "User@12345", [Permissions.Reports.View], []);
        foreach (var url in queryUrls)
        {
            var resp = await viewOnlyClient.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }
        foreach (var url in exportUrls)
        {
            var resp = await viewOnlyClient.GetAsync(url);
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        }

        // 4. Reports.Export-only user gets 403 on all 15 query endpoints, 200 on all 28 exports
        var exportOnlyClient = await factory.CreateUserClientAsync("rpt_exporter", "User@12345", [Permissions.Reports.Export], []);
        foreach (var url in queryUrls)
        {
            var resp = await exportOnlyClient.GetAsync(url);
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        }
        foreach (var url in exportUrls)
        {
            var resp = await exportOnlyClient.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.NotEmpty(await resp.Content.ReadAsByteArrayAsync());
        }
    }

    [Fact]
    public async Task RepAndCustomerPerformance_HeaderDiscounts_TaxExclusiveReturns_Targets_GrossProfit_AndExports_MatchExactly()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startOfMonth = new DateOnly(today.Year, today.Month, 1);
        var endOfMonth = startOfMonth.AddMonths(1).AddDays(-1);

        // 1. Setup master data
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "الدقي", "Dokki", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-D5", "مورد الاختبار", "Test Supplier", "0120000001", null, area!.Id, "Dokki", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("إلكترونيات", "Electronics", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-D5", "صنف ديفكت 5", "Defect5 Product", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-D5", "مستودع ديفكت 5", "Defect5 Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Purchase 5,000 units @ 50 EGP (COGS = 50/unit)
        var pur = await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 5000m, 50m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur!.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        async Task<SalesRepresentativeDto> CreateRepAsync(string code, string nameEn)
        {
            var r = await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
                code, $"مندوب {code}", nameEn, null, null, true));
            r.EnsureSuccessStatusCode();
            return (await r.Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        }

        async Task<CustomerDto> CreateCustAsync(string code, string nameEn, int repId)
        {
            var c = await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
                code, $"عميل {code}", nameEn, "0110000001", null, area.Id, "Dokki", 500000m, true, repId, true));
            c.EnsureSuccessStatusCode();
            return (await c.Content.ReadFromJsonAsync<CustomerDto>())!;
        }

        async Task<SalesInvoiceDetailDto> CreateAndApproveInvAsync(
            int custId, int repId,
            decimal qty, decimal unitPrice,
            DiscountType lineDiscType, decimal lineDiscVal,
            DiscountType headerDiscType, decimal headerDiscVal,
            decimal? taxRateOverride = null)
        {
            var resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
                custId, repId, wh.Id, null, today,
                headerDiscType, headerDiscVal, taxRateOverride,
                SalesPaymentType.Credit, 0m, null, null, null, null, null,
                [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, qty, unitPrice, lineDiscType, lineDiscVal, null)], []));
            resp.EnsureSuccessStatusCode();
            var inv = (await resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
            var appResp = await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv.Id}/approve", new ApproveDocumentRequest(inv.RowVersion));
            appResp.EnsureSuccessStatusCode();
            return (await appResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        }

        var rep1 = await CreateRepAsync("D5-R1", "Rep Scenario 1");
        var rep2 = await CreateRepAsync("D5-R2", "Rep Scenario 2");
        var rep3 = await CreateRepAsync("D5-R3", "Rep Scenario 3");
        var rep4 = await CreateRepAsync("D5-R4", "Rep Scenario 4");
        var rep5 = await CreateRepAsync("D5-R5", "Rep Scenario 5");
        var rep6 = await CreateRepAsync("D5-R6", "Rep Scenario 6");

        var cust1 = await CreateCustAsync("D5-C1", "Cust Scenario 1", rep1.Id);
        var cust2 = await CreateCustAsync("D5-C2", "Cust Scenario 2", rep2.Id);
        var cust3 = await CreateCustAsync("D5-C3", "Cust Scenario 3", rep3.Id);
        var cust4 = await CreateCustAsync("D5-C4", "Cust Scenario 4", rep4.Id);
        var cust5 = await CreateCustAsync("D5-C5", "Cust Scenario 5", rep5.Id);
        var cust6 = await CreateCustAsync("D5-C6", "Cust Scenario 6", rep6.Id);

        // Scenario 1: No discounts, no tax, no returns -> Gross = 1000, Discounts = 0, Returns = 0, Net = 1000, GP = 500
        await CreateAndApproveInvAsync(cust1.Id, rep1.Id, 10m, 100m, DiscountType.FixedAmount, 0m, DiscountType.FixedAmount, 0m);

        // Scenario 2: Fixed header discount -> Gross = 1000, Discounts = 200, Net = 800, GP = 300
        await CreateAndApproveInvAsync(cust2.Id, rep2.Id, 10m, 100m, DiscountType.FixedAmount, 0m, DiscountType.FixedAmount, 200m);

        // Scenario 3: Percentage header discount 10% -> Gross = 1000, Discounts = 100, Net = 900, GP = 400
        await CreateAndApproveInvAsync(cust3.Id, rep3.Id, 10m, 100m, DiscountType.FixedAmount, 0m, DiscountType.Percentage, 10m);

        // Scenario 4: Item-level fixed discount 100 + 10% header discount -> Gross = 900, Discounts = 90, Net = 810, GP = 310
        await CreateAndApproveInvAsync(cust4.Id, rep4.Id, 10m, 100m, DiscountType.FixedAmount, 100m, DiscountType.Percentage, 10m);

        // Scenario 5 + 7: Header discount 200 + 14% VAT + approved return subtotal 200 (tax 28 -> total 228) + draft & cancelled returns ignored
        var inv5 = await CreateAndApproveInvAsync(cust5.Id, rep5.Id, 4m, 250m, DiscountType.FixedAmount, 0m, DiscountType.FixedAmount, 200m, taxRateOverride: 14m);
        var ret5Approved = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            inv5.Id, wh.Id, null, today, "Approved taxed return", null,
            [new SalesReturnLineRequest(inv5.Lines[0].Id, 1m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        Assert.Equal(200m, ret5Approved.Subtotal);
        Assert.Equal(28m, ret5Approved.TaxAmount);
        Assert.Equal(228m, ret5Approved.TotalReturnAmount);
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret5Approved.Id}/approve", new ApproveDocumentRequest(ret5Approved.RowVersion)))
            .EnsureSuccessStatusCode();

        // Draft return (must be excluded)
        (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            inv5.Id, wh.Id, null, today, "Draft return", null,
            [new SalesReturnLineRequest(inv5.Lines[0].Id, 1m, StockStatus.Available, "Draft", null)])))
            .EnsureSuccessStatusCode();

        // Cancelled return (must be excluded)
        var ret5ToCancel = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            inv5.Id, wh.Id, null, today, "Cancel return", null,
            [new SalesReturnLineRequest(inv5.Lines[0].Id, 1m, StockStatus.Available, "Cancel", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        ret5ToCancel = (await (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret5ToCancel.Id}/approve", new ApproveDocumentRequest(ret5ToCancel.RowVersion)))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret5ToCancel.Id}/cancel", new CancelDocumentRequest(ret5ToCancel.RowVersion, "Reversed return")))
            .EnsureSuccessStatusCode();

        // Scenario 6: Target = 100,000; Gross = 100,000; Discounts = 10,000; Returns (ex-tax) = 5,000 -> Net = 85,000; Ach = 85%; Rem = 15,000
        var targetReq = new SetSalesRepresentativeTargetRequest(
            SalesRepresentativeId: rep6.Id,
            FinancialYear: today.Year,
            Month1Amount: today.Month == 1 ? 100000m : 0m,
            Month2Amount: today.Month == 2 ? 100000m : 0m,
            Month3Amount: today.Month == 3 ? 100000m : 0m,
            Month4Amount: today.Month == 4 ? 100000m : 0m,
            Month5Amount: today.Month == 5 ? 100000m : 0m,
            Month6Amount: today.Month == 6 ? 100000m : 0m,
            Month7Amount: today.Month == 7 ? 100000m : 0m,
            Month8Amount: today.Month == 8 ? 100000m : 0m,
            Month9Amount: today.Month == 9 ? 100000m : 0m,
            Month10Amount: today.Month == 10 ? 100000m : 0m,
            Month11Amount: today.Month == 11 ? 100000m : 0m,
            Month12Amount: today.Month == 12 ? 100000m : 0m,
            Notes: "Defect-05 Target Test");
        (await client.PostAsJsonAsync("api/v1/sales-targets", targetReq)).EnsureSuccessStatusCode();

        await CreateAndApproveInvAsync(cust6.Id, rep6.Id, 950m, 100m, DiscountType.FixedAmount, 0m, DiscountType.FixedAmount, 10000m, taxRateOverride: 14m);
        var inv6b = await CreateAndApproveInvAsync(cust6.Id, rep6.Id, 50m, 100m, DiscountType.FixedAmount, 0m, DiscountType.FixedAmount, 0m, taxRateOverride: 14m);
        var ret6 = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            inv6b.Id, wh.Id, null, today, "Return 5000 ex-tax", null,
            [new SalesReturnLineRequest(inv6b.Lines[0].Id, 50m, StockStatus.Available, "Return", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        Assert.Equal(5000m, ret6.Subtotal);
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret6.Id}/approve", new ApproveDocumentRequest(ret6.RowVersion)))
            .EnsureSuccessStatusCode();

        // Verify Representative Performance API
        var qs = $"fromDate={startOfMonth:yyyy-MM-dd}&toDate={endOfMonth:yyyy-MM-dd}&pageSize=50";
        var repReport = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>($"api/v1/reports/representative-performance?{qs}"))!;

        var r1 = repReport.PagedRows.Items.Single(x => x.RepresentativeId == rep1.Id);
        Assert.Equal(1000m, r1.GrossSales);
        Assert.Equal(0m, r1.DiscountsAmount);
        Assert.Equal(0m, r1.ReturnsAmount);
        Assert.Equal(1000m, r1.NetSales);
        Assert.Equal(500m, r1.GrossProfit);

        var r2 = repReport.PagedRows.Items.Single(x => x.RepresentativeId == rep2.Id);
        Assert.Equal(1000m, r2.GrossSales);
        Assert.Equal(200m, r2.DiscountsAmount);
        Assert.Equal(0m, r2.ReturnsAmount);
        Assert.Equal(800m, r2.NetSales);
        Assert.Equal(300m, r2.GrossProfit);

        var r3 = repReport.PagedRows.Items.Single(x => x.RepresentativeId == rep3.Id);
        Assert.Equal(1000m, r3.GrossSales);
        Assert.Equal(100m, r3.DiscountsAmount);
        Assert.Equal(0m, r3.ReturnsAmount);
        Assert.Equal(900m, r3.NetSales);
        Assert.Equal(400m, r3.GrossProfit);

        var r4 = repReport.PagedRows.Items.Single(x => x.RepresentativeId == rep4.Id);
        Assert.Equal(900m, r4.GrossSales);
        Assert.Equal(90m, r4.DiscountsAmount);
        Assert.Equal(0m, r4.ReturnsAmount);
        Assert.Equal(810m, r4.NetSales);
        Assert.Equal(310m, r4.GrossProfit);

        var r5 = repReport.PagedRows.Items.Single(x => x.RepresentativeId == rep5.Id);
        Assert.Equal(1000m, r5.GrossSales);
        Assert.Equal(200m, r5.DiscountsAmount);
        Assert.Equal(200m, r5.ReturnsAmount); // ex-tax Subtotal (NOT 228!)
        Assert.Equal(600m, r5.NetSales);      // 1000 - 200 - 200 (NOT 572!)
        Assert.Equal(450m, r5.GrossProfit);   // (800 - 200) - (200 - 50)

        var r6 = repReport.PagedRows.Items.Single(x => x.RepresentativeId == rep6.Id);
        Assert.Equal(100000m, r6.GrossSales);
        Assert.Equal(10000m, r6.DiscountsAmount);
        Assert.Equal(5000m, r6.ReturnsAmount);
        Assert.Equal(85000m, r6.NetSales);
        Assert.Equal(100000m, r6.TargetAmount);
        Assert.Equal(85m, r6.AchievementPercentage);
        Assert.Equal(15000m, r6.RemainingTargetAmount);
        Assert.Equal(37500m, r6.GrossProfit); // (95000-10000) + (5000-5000) - (950*50 + 50*50 - 50*50) = 85000 - 47500 = 37500

        // Reconcile Rep Summary to Rows
        Assert.Equal(repReport.PagedRows.Items.Sum(x => x.GrossSales), repReport.Summary.TotalGrossSales);
        Assert.Equal(repReport.PagedRows.Items.Sum(x => x.DiscountsAmount), repReport.Summary.TotalDiscountsAmount);
        Assert.Equal(repReport.PagedRows.Items.Sum(x => x.ReturnsAmount), repReport.Summary.TotalReturnsAmount);
        Assert.Equal(repReport.PagedRows.Items.Sum(x => x.NetSales), repReport.Summary.TotalNetSales);
        Assert.Equal(repReport.PagedRows.Items.Sum(x => x.GrossProfit), repReport.Summary.TotalGrossProfit);
        Assert.Equal(89.11m, repReport.Summary.OverallAchievementPercentage); // 89,110 assignedNet / 100,000 totalTgt
        Assert.Equal(10890m, repReport.Summary.TotalRemainingTargetAmount);   // 100,000 - 89,110

        var rep6Only = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>($"api/v1/reports/representative-performance?{qs}&representativeId={rep6.Id}"))!;
        Assert.Equal(85m, rep6Only.Summary.OverallAchievementPercentage);
        Assert.Equal(15000m, rep6Only.Summary.TotalRemainingTargetAmount);

        // Scenario 8: Verify Customer Performance API & Reconciliation
        var custReport = (await client.GetFromJsonAsync<CustomerPerformanceReportDto>($"api/v1/reports/customer-performance?{qs}"))!;
        var c1 = custReport.PagedRows.Items.Single(x => x.CustomerId == cust1.Id);
        Assert.Equal((1000m, 0m, 0m, 1000m), (c1.TotalPurchases, c1.DiscountsAmount, c1.ReturnsAmount, c1.NetPurchases));
        var c2 = custReport.PagedRows.Items.Single(x => x.CustomerId == cust2.Id);
        Assert.Equal((1000m, 200m, 0m, 800m), (c2.TotalPurchases, c2.DiscountsAmount, c2.ReturnsAmount, c2.NetPurchases));
        var c3 = custReport.PagedRows.Items.Single(x => x.CustomerId == cust3.Id);
        Assert.Equal((1000m, 100m, 0m, 900m), (c3.TotalPurchases, c3.DiscountsAmount, c3.ReturnsAmount, c3.NetPurchases));
        var c4 = custReport.PagedRows.Items.Single(x => x.CustomerId == cust4.Id);
        Assert.Equal((900m, 90m, 0m, 810m), (c4.TotalPurchases, c4.DiscountsAmount, c4.ReturnsAmount, c4.NetPurchases));
        var c5 = custReport.PagedRows.Items.Single(x => x.CustomerId == cust5.Id);
        Assert.Equal((1000m, 200m, 200m, 600m), (c5.TotalPurchases, c5.DiscountsAmount, c5.ReturnsAmount, c5.NetPurchases));
        var c6 = custReport.PagedRows.Items.Single(x => x.CustomerId == cust6.Id);
        Assert.Equal((100000m, 10000m, 5000m, 85000m), (c6.TotalPurchases, c6.DiscountsAmount, c6.ReturnsAmount, c6.NetPurchases));

        Assert.Equal(custReport.PagedRows.Items.Sum(x => x.TotalPurchases), custReport.Summary.TotalPurchases);
        Assert.Equal(custReport.PagedRows.Items.Sum(x => x.DiscountsAmount), custReport.Summary.TotalDiscountsAmount);
        Assert.Equal(custReport.PagedRows.Items.Sum(x => x.ReturnsAmount), custReport.Summary.TotalReturnsAmount);
        Assert.Equal(custReport.PagedRows.Items.Sum(x => x.NetPurchases), custReport.Summary.TotalNetPurchases);

        // Scenario 10: Excel & PDF Export Parity (EN & AR) for both reports
        var repExcelResp = await client.GetAsync($"api/v1/reports/representative-performance/export/excel?{qs}");
        Assert.Equal(HttpStatusCode.OK, repExcelResp.StatusCode);
        using (var ms = new MemoryStream(await repExcelResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var headerRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Code");
            var cols = Enumerable.Range(1, 30).TakeWhile(i => !string.IsNullOrEmpty(headerRow.Cell(i).GetString()))
                .ToDictionary(i => headerRow.Cell(i).GetString(), i => i);
            var dataRows = ws.RowsUsed().Where(r => r.RowNumber() > headerRow.RowNumber()).ToList();

            var row5Xl = Assert.Single(dataRows, r => r.Cell(cols["Code"]).GetString() == "D5-R5");
            Assert.Equal(1000d, row5Xl.Cell(cols["Gross Sales"]).GetDouble(), 4);
            Assert.Equal(200d, row5Xl.Cell(cols["Discounts"]).GetDouble(), 4);
            Assert.Equal(200d, row5Xl.Cell(cols["Returns"]).GetDouble(), 4);
            Assert.Equal(600d, row5Xl.Cell(cols["Net Sales"]).GetDouble(), 4);
            Assert.Equal(450d, row5Xl.Cell(cols["Gross Profit"]).GetDouble(), 4);

            var row6Xl = Assert.Single(dataRows, r => r.Cell(cols["Code"]).GetString() == "D5-R6");
            Assert.Equal(85000d, row6Xl.Cell(cols["Net Sales"]).GetDouble(), 4);
            Assert.Equal(15000d, row6Xl.Cell(cols["Remaining Target"]).GetDouble(), 4);
        }

        var custExcelResp = await client.GetAsync($"api/v1/reports/customer-performance/export/excel?{qs}");
        Assert.Equal(HttpStatusCode.OK, custExcelResp.StatusCode);
        using (var ms = new MemoryStream(await custExcelResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var headerRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Code");
            var cols = Enumerable.Range(1, 20).TakeWhile(i => !string.IsNullOrEmpty(headerRow.Cell(i).GetString()))
                .ToDictionary(i => headerRow.Cell(i).GetString(), i => i);
            var c5Xl = ws.RowsUsed().First(r => r.RowNumber() > headerRow.RowNumber() && r.Cell(cols["Code"]).GetString() == "D5-C5");
            Assert.Equal(1000d, c5Xl.Cell(cols["Total Purchases"]).GetDouble(), 4);
            Assert.Equal(200d, c5Xl.Cell(cols["Discounts"]).GetDouble(), 4);
            Assert.Equal(200d, c5Xl.Cell(cols["Returns"]).GetDouble(), 4);
            Assert.Equal(600d, c5Xl.Cell(cols["Net Purchases"]).GetDouble(), 4);
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/representative-performance/export/pdf?{qs}&lang=en")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/representative-performance/export/pdf?{qs}&lang=ar")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/customer-performance/export/pdf?{qs}&lang=en")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/customer-performance/export/pdf?{qs}&lang=ar")).StatusCode);

        // Verify exact PDF headers & values via CapturingPdfExportService
        using var verifyScope = factory.Services.CreateScope();
        var sp = verifyScope.ServiceProvider;
        var spyPdf = new D5CapturingPdfExportService(sp.GetRequiredService<IPdfExportService>());
        var rptSvc = new ReportService(
            sp.GetRequiredService<IApplicationDbContext>(),
            new D5TestAdminUser(),
            sp.GetRequiredService<ISystemSettingsAccessor>(),
            sp.GetRequiredService<IExcelExportService>(),
            spyPdf,
            NullLogger<ReportService>.Instance);

        var repPdfAr = await rptSvc.ExportRepresentativePerformancePdfAsync(new RepresentativePerformanceFilterRequest
        {
            FromDate = startOfMonth,
            ToDate = endOfMonth
        }, isRtl: true);
        Assert.True(repPdfAr.IsSuccess);
        Assert.Contains("الخصومات", spyPdf.LastColumnHeaders);
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "الخصومات" && c.Value == "10,590.00");
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("D5-R5") && r.Contains("600.00") && r.Contains("450.00"));

        var custPdfEn = await rptSvc.ExportCustomerPerformancePdfAsync(new CustomerPerformanceFilterRequest
        {
            FromDate = startOfMonth,
            ToDate = endOfMonth
        }, isRtl: false);
        Assert.True(custPdfEn.IsSuccess);
        Assert.Contains("Discounts", spyPdf.LastColumnHeaders);
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "Discounts" && c.Value == "10,590.00");
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("D5-C5") && r.Contains("200.00") && r.Contains("600.00"));
    }

    [Fact]
    public async Task UnassignedRepresentative_AppliesDiscountsAndTaxExclusiveReturns_WithoutReassigningToCustomerRep()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "حلوان", "Helwan", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var assignedRep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "D5-ASSG", "مندوب معين", "Assigned Rep", null, null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var cust = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "D5-UN-CUST", "عميل قديم", "Legacy Customer", "0105555555", null, area!.Id, "Helwan", 200000m, true, assignedRep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "D5-UN-SUP", "مورد", "Supplier", "0125555555", null, area.Id, "Helwan", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة", "Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "D5-UN-PRD", "صنف قديم", "Legacy Product", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "D5-UN-WH", "مستودع", "Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 100m, 50m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // Create approved discounted & taxed invoice (4 x 250 = 1000, fixed header discount = 200 -> 800 ex-tax, 14% VAT) then simulate legacy NULL rep
        var legacyInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust!.Id, assignedRep.Id, wh.Id, null, today, DiscountType.FixedAmount, 200m, 14m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 4m, 250m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        legacyInv = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{legacyInv.Id}/approve", new ApproveDocumentRequest(legacyInv.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        var legacyRet = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            legacyInv.Id, wh.Id, null, today, "Taxed return on legacy inv", null,
            [new SalesReturnLineRequest(legacyInv.Lines[0].Id, 1m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{legacyRet.Id}/approve", new ApproveDocumentRequest(legacyRet.RowVersion)))
            .EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SalesInvoices
                .Where(i => i.Id == legacyInv.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.SalesRepresentativeId, (int?)null));
        }

        // All filter -> Unassigned row gets Gross = 1000, Discounts = 200, Returns = 200 (ex-tax), Net = 600, GP = 450; assignedRep gets 0 sales
        var allRep = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>("api/v1/reports/representative-performance?pageSize=50"))!;
        var unassigned = allRep.PagedRows.Items.Single(r => r.RepresentativeId == 0);
        Assert.Equal(1000m, unassigned.GrossSales);
        Assert.Equal(200m, unassigned.DiscountsAmount);
        Assert.Equal(200m, unassigned.ReturnsAmount);
        Assert.Equal(600m, unassigned.NetSales);
        Assert.Equal(450m, unassigned.GrossProfit);

        var assignedRow = allRep.PagedRows.Items.Single(r => r.RepresentativeId == assignedRep.Id);
        Assert.Equal(0m, assignedRow.GrossSales);
        Assert.Equal(0m, assignedRow.DiscountsAmount);
        Assert.Equal(0m, assignedRow.NetSales);

        // Filtered to assignedRep -> Unassigned is excluded
        var filteredRep = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>($"api/v1/reports/representative-performance?representativeId={assignedRep.Id}"))!;
        Assert.DoesNotContain(filteredRep.PagedRows.Items, r => r.RepresentativeId == 0);
        Assert.Equal(0m, filteredRep.Summary.TotalNetSales);
    }

    private sealed class D5TestAdminUser : ICurrentUserService
    {
        public int? UserId => 1;
        public string? Username => "defect05_verifier";
        public string? Role => "Admin";
        public string? CorrelationId => "defect05";
        public bool IsAuthenticated => true;
        public bool IsAdmin => true;
        public bool CanAccessAllWarehouses => true;
        public IReadOnlyCollection<int> AllowedWarehouseIds => [];
        public bool HasPermission(string permissionCode) => true;
        public bool CanAccessWarehouse(int warehouseId) => true;
    }

    private sealed class D5CapturingPdfExportService(IPdfExportService inner) : IPdfExportService
    {
        public string LastSubtitle { get; private set; } = string.Empty;
        public List<ReportSummaryCard> LastSummaryCards { get; private set; } = [];
        public List<string> LastColumnHeaders { get; private set; } = [];
        public List<List<string>> LastRenderedRows { get; private set; } = [];

        public ExportFileResponse ExportTable<T>(string title, string fileNamePrefix, bool isRtl, IReadOnlyList<T> rows, IReadOnlyList<ExportColumn<T>> columns) =>
            inner.ExportTable(title, fileNamePrefix, isRtl, rows, columns);

        public ExportFileResponse ExportReport<T>(ReportExportHeader header, string fileNamePrefix, bool isRtl, IReadOnlyList<T> rows, IReadOnlyList<ExportColumn<T>> columns)
        {
            LastSubtitle = header.Subtitle ?? string.Empty;
            LastSummaryCards = header.SummaryCards?.ToList() ?? [];
            LastColumnHeaders = columns.Select(c => c.Header).ToList();
            LastRenderedRows = rows.Select(row => columns.Select(c => c.ValueSelector(row)?.ToString() ?? "-").ToList()).ToList();
            return inner.ExportReport(header, fileNamePrefix, isRtl, rows, columns);
        }

        public ExportFileResponse ExportDashboardPdf(ReportExportHeader header, SalesSystem.Contracts.Analytics.DashboardAnalyticsDto analytics, bool isRtl) =>
            inner.ExportDashboardPdf(header, analytics, isRtl);

        public ExportFileResponse ExportDocumentPdf(DocumentPdfModel model, bool isRtl) =>
            inner.ExportDocumentPdf(model, isRtl);

        public ExportFileResponse ExportCustomerFlatStatementPdf(CustomerFlatStatementPdfModel model, bool isRtl) =>
            inner.ExportCustomerFlatStatementPdf(model, isRtl);

        public ExportFileResponse ExportSupplierFlatStatementPdf(SupplierFlatStatementPdfModel model, bool isRtl) =>
            inner.ExportSupplierFlatStatementPdf(model, isRtl);
    }

    [Fact]
    public async Task SalesReport_Ids_PaymentTypes_LegacyNullRep_ReturnAttribution_Filters_AndExports_Match()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "الزمالك", "Zamalek", true)))
            .Content.ReadFromJsonAsync<AreaDto>())!;

        var rep1 = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "D6-R1", "مندوب أول", "Rep One", null, null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var rep2 = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "D6-R2", "مندوب ثاني", "Rep Two", null, null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var cust1 = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "D6-C1", "عميل 1", "Cust One", "0110000011", null, area.Id, "Zamalek", 500000m, true, rep1.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>())!;
        var cust2 = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "D6-C2", "عميل 2", "Cust Two", "0110000012", null, area.Id, "Zamalek", 500000m, true, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>())!;

        var supplier = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "D6-SUP", "مورد", "Supplier", "0120000011", null, area.Id, "Zamalek", true)))
            .Content.ReadFromJsonAsync<SupplierDto>())!;
        var cat = (await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Category", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة", "Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>())!;
        var prod = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "D6-PRD", "صنف ديفكت 6", "Defect6 Product", null, cat.Id, unit.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;

        var wh1 = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "D6-W1", "مستودع أول", "Warehouse One", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;
        var wh2 = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "D6-W2", "مستودع ثاني", "Warehouse Two", WarehouseType.SubWarehouse, rep2.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;

        // Purchase 250 units into Main wh1, then transfer 100 to wh2
        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, today, wh1.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 250m, 50m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        var trnWh2 = (await (await client.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.WarehouseTransfer, null, today, wh1.Id, wh2.Id, "Transfer to wh2", null,
            [new InventoryDocumentLineRequest(prod.Id, null, unit.Id, 100m, 0m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/inventory/documents/{trnWh2.Id}/approve", new ApproveDocumentRequest(trnWh2.RowVersion)))
            .EnsureSuccessStatusCode();

        // 1. Cash invoice on Rep1, WH1 (1,000)
        var invCash = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 1000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 10m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        invCash = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invCash.Id}/approve", new ApproveDocumentRequest(invCash.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        // 2. Credit invoice on Rep2, WH2 (2,000)
        var invCredit = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust2.Id, rep2.Id, wh2.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 20m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        invCredit = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invCredit.Id}/approve", new ApproveDocumentRequest(invCredit.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        // 3. Partial invoice on Rep1, WH1 (1,500; paid 500)
        var invPartial = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 15m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        invPartial = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invPartial.Id}/approve", new ApproveDocumentRequest(invPartial.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        // 4. Legacy NULL-rep Cash invoice on cust1 (assigned to rep1) in WH1 (500)
        var invLegacyNull = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 5m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        invLegacyNull = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invLegacyNull.Id}/approve", new ApproveDocumentRequest(invLegacyNull.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        // 5. Draft & Cancelled invoices (must be excluded from default report)
        var invDraft = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 3m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var invToCancel = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep1.Id, wh1.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 4m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        invToCancel = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invToCancel.Id}/approve", new ApproveDocumentRequest(invToCancel.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invToCancel.Id}/cancel", new CancelDocumentRequest(invToCancel.RowVersion, "Void")))
            .EnsureSuccessStatusCode();

        // Returns: 100 on invCash (physically returned to wh2, MUST stay attributed to original invoice wh1/rep1/Cash) + 300 on invCredit (wh2/rep2/Credit)
        var retCash = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            invCash.Id, wh2.Id, null, today, "Return to wh2", null,
            [new SalesReturnLineRequest(invCash.Lines[0].Id, 1m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{retCash.Id}/approve", new ApproveDocumentRequest(retCash.RowVersion)))
            .EnsureSuccessStatusCode();

        var retCredit = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            invCredit.Id, wh2.Id, null, today, "Return credit", null,
            [new SalesReturnLineRequest(invCredit.Lines[0].Id, 3m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{retCredit.Id}/approve", new ApproveDocumentRequest(retCredit.RowVersion)))
            .EnsureSuccessStatusCode();

        // Simulate legacy NULL SalesRepresentativeId on invLegacyNull
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SalesInvoices
                .Where(i => i.Id == invLegacyNull.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.SalesRepresentativeId, (int?)null));
        }

        // Unfiltered default (Approved only)
        var allSales = (await client.GetFromJsonAsync<SalesReportDto>("api/v1/reports/sales?pageSize=50"))!;
        Assert.Equal(4, allSales.Summary.TotalInvoicesCount);
        Assert.Equal(5000m, allSales.Summary.TotalGrandTotal);
        Assert.Equal(400m, allSales.Summary.TotalReturnsAmount);
        Assert.Equal(4600m, allSales.Summary.NetSalesRevenue);
        Assert.DoesNotContain(allSales.PagedRows.Items, r => r.InvoiceId == invDraft.Id || r.InvoiceId == invToCancel.Id);

        var rowCash = allSales.PagedRows.Items.Single(r => r.InvoiceId == invCash.Id);
        Assert.Equal((rep1.Id, wh1.Id, SalesPaymentType.Cash, "Paid"), (rowCash.RepresentativeId, rowCash.WarehouseId, rowCash.PaymentType, rowCash.PaymentStatus));

        var rowCredit = allSales.PagedRows.Items.Single(r => r.InvoiceId == invCredit.Id);
        Assert.Equal((rep2.Id, wh2.Id, SalesPaymentType.Credit, "Unpaid"), (rowCredit.RepresentativeId, rowCredit.WarehouseId, rowCredit.PaymentType, rowCredit.PaymentStatus));

        var rowPartial = allSales.PagedRows.Items.Single(r => r.InvoiceId == invPartial.Id);
        Assert.Equal((rep1.Id, wh1.Id, SalesPaymentType.Partial, "PartiallyPaid"), (rowPartial.RepresentativeId, rowPartial.WarehouseId, rowPartial.PaymentType, rowPartial.PaymentStatus));

        // Legacy NULL rep MUST stay NULL (Unassigned), never overwritten with cust1's rep1!
        var rowNullRep = allSales.PagedRows.Items.Single(r => r.InvoiceId == invLegacyNull.Id);
        Assert.Null(rowNullRep.RepresentativeId);
        Assert.Null(rowNullRep.RepresentativeNameAr);
        Assert.Null(rowNullRep.RepresentativeNameEn);
        Assert.Equal(wh1.Id, rowNullRep.WarehouseId);
        Assert.Equal(SalesPaymentType.Cash, rowNullRep.PaymentType);

        // Filter by RepresentativeId=rep1 -> includes invCash + invPartial (2500), returns ONLY 100 (invCash)
        var rep1Sales = (await client.GetFromJsonAsync<SalesReportDto>($"api/v1/reports/sales?representativeId={rep1.Id}"))!;
        Assert.Equal(2, rep1Sales.Summary.TotalInvoicesCount);
        Assert.Equal(2500m, rep1Sales.Summary.TotalGrandTotal);
        Assert.Equal(100m, rep1Sales.Summary.TotalReturnsAmount);
        Assert.Equal(2400m, rep1Sales.Summary.NetSalesRevenue);

        // Filter by PaymentType=Cash -> invCash + invLegacyNull (1500), returns ONLY 100
        var cashSales = (await client.GetFromJsonAsync<SalesReportDto>("api/v1/reports/sales?paymentType=1"))!;
        Assert.Equal(2, cashSales.Summary.TotalInvoicesCount);
        Assert.Equal(1500m, cashSales.Summary.TotalGrandTotal);
        Assert.Equal(100m, cashSales.Summary.TotalReturnsAmount);
        Assert.Equal(1400m, cashSales.Summary.NetSalesRevenue);

        // Filter by WarehouseId=wh1 -> invCash + invPartial + invLegacyNull (3000), returns 100 (retCash follows original inv wh1, even though ReturnWarehouseId=wh2!)
        var wh1Sales = (await client.GetFromJsonAsync<SalesReportDto>($"api/v1/reports/sales?warehouseId={wh1.Id}"))!;
        Assert.Equal(3, wh1Sales.Summary.TotalInvoicesCount);
        Assert.Equal(3000m, wh1Sales.Summary.TotalGrandTotal);
        Assert.Equal(100m, wh1Sales.Summary.TotalReturnsAmount);
        Assert.Equal(2900m, wh1Sales.Summary.NetSalesRevenue);

        // Filter by Status=Draft
        var draftSales = (await client.GetFromJsonAsync<SalesReportDto>("api/v1/reports/sales?status=1"))!;
        Assert.Single(draftSales.PagedRows.Items);
        Assert.Equal(invDraft.Id, draftSales.PagedRows.Items[0].InvoiceId);
        Assert.Equal(0m, draftSales.Summary.TotalReturnsAmount);

        // Excel & PDF Export parity (EN & AR)
        var xlResp = await client.GetAsync($"api/v1/reports/sales/export/excel?representativeId={rep1.Id}");
        Assert.Equal(HttpStatusCode.OK, xlResp.StatusCode);
        using (var ms = new MemoryStream(await xlResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var hRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Invoice #");
            var cols = Enumerable.Range(1, 25).TakeWhile(i => !string.IsNullOrEmpty(hRow.Cell(i).GetString()))
                .ToDictionary(i => hRow.Cell(i).GetString(), i => i);
            var dataRows = ws.RowsUsed().Where(r => r.RowNumber() > hRow.RowNumber()).ToList();
            Assert.Equal(2, dataRows.Count);
            var cashRowXl = Assert.Single(dataRows, r => r.Cell(cols["Invoice #"]).GetString() == invCash.InvoiceNumber);
            Assert.Equal(rep1.Id, (int)cashRowXl.Cell(cols["Representative ID"]).GetDouble());
            Assert.Equal(wh1.Id, (int)cashRowXl.Cell(cols["Warehouse ID"]).GetDouble());
            Assert.Equal("Cash", cashRowXl.Cell(cols["Payment Type"]).GetString());
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/sales/export/pdf?warehouseId={wh1.Id}&lang=en")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/sales/export/pdf?warehouseId={wh1.Id}&lang=ar")).StatusCode);

        using var verifyScope = factory.Services.CreateScope();
        var sp = verifyScope.ServiceProvider;
        var spyPdf = new D5CapturingPdfExportService(sp.GetRequiredService<IPdfExportService>());
        var rptSvc = new ReportService(
            sp.GetRequiredService<IApplicationDbContext>(),
            new D5TestAdminUser(),
            sp.GetRequiredService<ISystemSettingsAccessor>(),
            sp.GetRequiredService<IExcelExportService>(),
            spyPdf,
            NullLogger<ReportService>.Instance);

        var pdfEn = await rptSvc.ExportSalesPdfAsync(new SalesReportFilterRequest { WarehouseId = wh1.Id }, isRtl: false);
        Assert.True(pdfEn.IsSuccess);
        Assert.Contains("Rep ID", spyPdf.LastColumnHeaders);
        Assert.Contains("Representative", spyPdf.LastColumnHeaders);
        Assert.Contains("Wh ID", spyPdf.LastColumnHeaders);
        Assert.Contains("Payment Type", spyPdf.LastColumnHeaders);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains(invLegacyNull.InvoiceNumber) && r.Contains("Unassigned") && r.Contains("Cash"));

        var pdfAr = await rptSvc.ExportSalesPdfAsync(new SalesReportFilterRequest { WarehouseId = wh1.Id }, isRtl: true);
        Assert.True(pdfAr.IsSuccess);
        Assert.Contains("المندوب", spyPdf.LastColumnHeaders);
        Assert.Contains("نوع الدفع", spyPdf.LastColumnHeaders);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains(invLegacyNull.InvoiceNumber) && r.Contains("غير محدد") && r.Contains("نقدي (كاش)"));
    }

    [Fact]
    public async Task PurchasesReport_WarehouseId_PaymentTypes_CanonicalReturnAttribution_AndExports_Match()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Fund Main Cash Treasury for Cash & Partial purchase invoices
        var fundVch = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 50_000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Opening Cash for Purchases", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{fundVch.Id}/approve", new ApproveDocumentRequest(fundVch.RowVersion)))
            .EnsureSuccessStatusCode();

        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "الإسكندرية", "Alex", true)))
            .Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "سموحة", "Smouha", true)))
            .Content.ReadFromJsonAsync<AreaDto>())!;

        var sup1 = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "D6P-S1", "مورد أول", "Supplier One", "0120000101", null, area.Id, "Smouha", true)))
            .Content.ReadFromJsonAsync<SupplierDto>())!;
        var sup2 = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "D6P-S2", "مورد ثاني", "Supplier Two", "0120000102", null, area.Id, "Smouha", true)))
            .Content.ReadFromJsonAsync<SupplierDto>())!;

        var cat = (await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة م", "Pur Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("كرتونة", "Carton", true)))
            .Content.ReadFromJsonAsync<UnitDto>())!;
        var prod = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "D6P-PRD", "صنف شراء", "Pur Product", null, cat.Id, unit.Id, 120m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;

        var purRep = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "D6P-R2", "مندوب فرع", "Sub Rep", null, null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var wh1 = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "D6P-W1", "مستودع الشراء 1", "Purchase Wh 1", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;
        var wh2 = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "D6P-W2", "مستودع الشراء 2", "Purchase Wh 2", WarehouseType.SubWarehouse, purRep.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;

        // 1. Cash purchase on sup1, wh1 (1,000)
        var pCash = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            sup1.Id, null, today, wh1.Id, 0m, 0m, PurchasePaymentType.Cash, 1000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 10m, 100m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        pCash = (await (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pCash.Id}/approve", new ApproveDocumentRequest(pCash.RowVersion)))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        // 2. Credit purchase (2,000) created on Main wh1 then reassigned to wh2 for multi-warehouse attribution testing
        var pCredit = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            sup2.Id, null, today, wh1.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 20m, 100m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        pCredit = (await (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pCredit.Id}/approve", new ApproveDocumentRequest(pCredit.RowVersion)))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        // 3. Partial purchase on sup1, wh1 (1,500; paid 600)
        var pPartial = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            sup1.Id, null, today, wh1.Id, 0m, 0m, PurchasePaymentType.Partial, 600m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 15m, 100m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        pPartial = (await (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pPartial.Id}/approve", new ApproveDocumentRequest(pPartial.RowVersion)))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        // 4. Draft & Cancelled (must be excluded by default)
        var pDraft = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            sup1.Id, null, today, wh1.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 2m, 100m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        var pCancelled = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            sup1.Id, null, today, wh1.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 3m, 100m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        pCancelled = (await (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pCancelled.Id}/approve", new ApproveDocumentRequest(pCancelled.RowVersion)))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pCancelled.Id}/cancel", new CancelDocumentRequest(pCancelled.RowVersion, "Void purchase")))
            .EnsureSuccessStatusCode();

        // Returns: 200 on pCash (wh1), 300 on pCredit (wh2)
        var ret1 = (await (await client.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            pCash.Id, null, today, "Return wh1", null,
            [new PurchaseReturnLineRequest(pCash.Lines[0].Id, 2m, StockStatus.Available, "Excess", null)])))
            .Content.ReadFromJsonAsync<PurchaseReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/returns/{ret1.Id}/approve", new ApproveDocumentRequest(ret1.RowVersion)))
            .EnsureSuccessStatusCode();

        var ret2 = (await (await client.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            pCredit.Id, null, today, "Return wh2", null,
            [new PurchaseReturnLineRequest(pCredit.Lines[0].Id, 3m, StockStatus.Available, "Excess", null)])))
            .Content.ReadFromJsonAsync<PurchaseReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/returns/{ret2.Id}/approve", new ApproveDocumentRequest(ret2.RowVersion)))
            .EnsureSuccessStatusCode();

        // Reassign pCredit to wh2 (keeping ret2.WarehouseId=wh1) and ret1.WarehouseId=wh2 to prove canonical original PurchaseInvoice.WarehouseId attribution
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.PurchaseInvoices
                .Where(p => p.Id == pCredit.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.WarehouseId, wh2.Id));
            await db.PurchaseReturns
                .Where(r => r.Id == ret1.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.WarehouseId, wh2.Id));
        }

        var allPurch = (await client.GetFromJsonAsync<PurchasesReportDto>("api/v1/reports/purchases?pageSize=50"))!;
        Assert.Equal(3, allPurch.Summary.TotalInvoicesCount);
        Assert.Equal(4500m, allPurch.Summary.TotalGrandTotal);
        Assert.Equal(500m, allPurch.Summary.TotalReturnsAmount);
        Assert.Equal(4000m, allPurch.Summary.NetPurchasesTotal);
        Assert.DoesNotContain(allPurch.PagedRows.Items, r => r.InvoiceId == pDraft.Id || r.InvoiceId == pCancelled.Id);

        var rowCash = allPurch.PagedRows.Items.Single(r => r.InvoiceId == pCash.Id);
        Assert.Equal((wh1.Id, PurchasePaymentType.Cash, "Paid"), (rowCash.WarehouseId, rowCash.PaymentType, rowCash.PaymentStatus));

        var rowCredit = allPurch.PagedRows.Items.Single(r => r.InvoiceId == pCredit.Id);
        Assert.Equal((wh2.Id, PurchasePaymentType.Credit, "Unpaid"), (rowCredit.WarehouseId, rowCredit.PaymentType, rowCredit.PaymentStatus));

        var rowPartial = allPurch.PagedRows.Items.Single(r => r.InvoiceId == pPartial.Id);
        Assert.Equal((wh1.Id, PurchasePaymentType.Partial, "PartiallyPaid"), (rowPartial.WarehouseId, rowPartial.PaymentType, rowPartial.PaymentStatus));

        // Filter by WarehouseId=wh1 -> includes pCash + pPartial (2500) + canonical ret1 (200) -> Net 2300
        var wh1Purch = (await client.GetFromJsonAsync<PurchasesReportDto>($"api/v1/reports/purchases?warehouseId={wh1.Id}"))!;
        Assert.Equal(2, wh1Purch.Summary.TotalInvoicesCount);
        Assert.Equal(2500m, wh1Purch.Summary.TotalGrandTotal);
        Assert.Equal(200m, wh1Purch.Summary.TotalReturnsAmount);
        Assert.Equal(2300m, wh1Purch.Summary.NetPurchasesTotal);

        // Filter by PaymentType=Credit -> includes pCredit (2000) + ret2 (300) -> Net 1700
        var creditPurch = (await client.GetFromJsonAsync<PurchasesReportDto>("api/v1/reports/purchases?paymentType=2"))!;
        Assert.Equal(1, creditPurch.Summary.TotalInvoicesCount);
        Assert.Equal(2000m, creditPurch.Summary.TotalGrandTotal);
        Assert.Equal(300m, creditPurch.Summary.TotalReturnsAmount);
        Assert.Equal(1700m, creditPurch.Summary.NetPurchasesTotal);

        // Excel & PDF Export parity (EN & AR)
        var xlResp = await client.GetAsync($"api/v1/reports/purchases/export/excel?warehouseId={wh1.Id}");
        Assert.Equal(HttpStatusCode.OK, xlResp.StatusCode);
        using (var ms = new MemoryStream(await xlResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var hRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Invoice #");
            var cols = Enumerable.Range(1, 20).TakeWhile(i => !string.IsNullOrEmpty(hRow.Cell(i).GetString()))
                .ToDictionary(i => hRow.Cell(i).GetString(), i => i);
            var dataRows = ws.RowsUsed().Where(r => r.RowNumber() > hRow.RowNumber()).ToList();
            Assert.Equal(2, dataRows.Count);
            var cashRowXl = Assert.Single(dataRows, r => r.Cell(cols["Invoice #"]).GetString() == pCash.InvoiceNumber);
            Assert.Equal(wh1.Id, (int)cashRowXl.Cell(cols["Warehouse ID"]).GetDouble());
            Assert.Equal("Cash", cashRowXl.Cell(cols["Payment Type"]).GetString());
            Assert.Equal("Paid", cashRowXl.Cell(cols["Payment Status"]).GetString());
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/purchases/export/pdf?warehouseId={wh1.Id}&lang=en")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/purchases/export/pdf?warehouseId={wh1.Id}&lang=ar")).StatusCode);

        using var verifyScope = factory.Services.CreateScope();
        var sp = verifyScope.ServiceProvider;
        var spyPdf = new D5CapturingPdfExportService(sp.GetRequiredService<IPdfExportService>());
        var rptSvc = new ReportService(
            sp.GetRequiredService<IApplicationDbContext>(),
            new D5TestAdminUser(),
            sp.GetRequiredService<ISystemSettingsAccessor>(),
            sp.GetRequiredService<IExcelExportService>(),
            spyPdf,
            NullLogger<ReportService>.Instance);

        var pdfEn = await rptSvc.ExportPurchasesPdfAsync(new PurchasesReportFilterRequest { WarehouseId = wh1.Id }, isRtl: false);
        Assert.True(pdfEn.IsSuccess);
        Assert.Contains("Wh ID", spyPdf.LastColumnHeaders);
        Assert.Contains("Warehouse", spyPdf.LastColumnHeaders);
        Assert.Contains("Payment Type", spyPdf.LastColumnHeaders);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains(pPartial.InvoiceNumber) && r.Contains("Partial") && r.Contains("Partially Paid"));

        var pdfAr = await rptSvc.ExportPurchasesPdfAsync(new PurchasesReportFilterRequest { WarehouseId = wh1.Id }, isRtl: true);
        Assert.True(pdfAr.IsSuccess);
        Assert.Contains("المستودع", spyPdf.LastColumnHeaders);
        Assert.Contains("نوع الدفع", spyPdf.LastColumnHeaders);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains(pPartial.InvoiceNumber) && r.Contains("جزئي") && r.Contains("مسدد جزئياً"));
    }

    [Fact]
    public async Task ExpensesReport_IncludesAllCanonicalSources_AllVehicleAndVoucherCategories_CustodyExclusion_Filters_Pagination_AndExports()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var d1 = new DateOnly(2026, 11, 1);
        var d2 = new DateOnly(2026, 11, 15);
        var d3 = new DateOnly(2026, 11, 30);
        var dOutside = new DateOnly(2026, 12, 1);

        // 1. Seed Treasury, Bank Account, Rep, Vehicle, Customer, Supplier, Purchase Cost
        var openV = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, d1, 500_000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, null, null, null, null, "Opening Cash", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{openV.Id}/approve", new ApproveDocumentRequest(openV.RowVersion))).EnsureSuccessStatusCode();

        var bank = (await (await client.PostAsJsonAsync("api/v1/financial/bank-accounts", new CreateBankAccountRequest(
            "BNK-D7", "بنك مصروفات التقرير", "Report Bank", "778899", null, "HQ"))).Content.ReadFromJsonAsync<BankAccountDto>())!;

        var rep = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-D7", "أحمد المنصور", "Ahmed Mansour", "0105556667", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true))).Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo", true))).Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "التجمع", "Tagamoa", true))).Content.ReadFromJsonAsync<AreaDto>())!;
        var customer = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-D7", "عميل د7", "Cust D7", "0102223334", null, area.Id, "Addr", 10_000m, false, rep.Id, true))).Content.ReadFromJsonAsync<CustomerDto>())!;
        var supplier = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-D7", "مورد د7", "Sup D7", "0104445556", null, area.Id, "Addr", true))).Content.ReadFromJsonAsync<SupplierDto>())!;
        var prodCat = (await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("بضائع", "Goods", true))).Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true))).Content.ReadFromJsonAsync<UnitDto>())!;
        var prod = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-D7", "صنف د7", "Item D7", null, prodCat.Id, unit.Id, 100m, true, []))).Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var wh = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-D7", "مخزن", "Main", WarehouseType.Main, null, true))).Content.ReadFromJsonAsync<WarehouseDto>())!;

        // Capitalized Purchase Expense (500) -> MUST stay separate from TotalOperatingExpenses
        var pinv = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, d2, wh.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 10m, 50m, 0m, null)],
            [new PurchaseInvoiceExpenseRequest(PurchaseExpenseType.Transportation, "Freight inward", 500m, true)]))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pinv.Id}/approve", new ApproveDocumentRequest(pinv.RowVersion))).EnsureSuccessStatusCode();

        // Fund Bank Account (Adjustment Inflow -> excluded) + Customer Opening Balance + CustomerCollection (all excluded from Expenses)
        var bankFund = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.Adjustment, null, d1, 50_000m, PaymentMethod.BankTransfer,
            PaymentAccountType.BankAccount, bank.Id, null, null, FinancialTransactionDirection.Inflow, null, null, null, null, null, "Bank Fund", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{bankFund.Id}/approve", new ApproveDocumentRequest(bankFund.RowVersion))).EnsureSuccessStatusCode();

        var custOpen = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerOpeningBalance, null, d1, 2000m, PaymentMethod.Cash,
            null, null, null, null, null, null, customer.Id, null, null, null, "Cust Open Bal", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{custOpen.Id}/approve", new ApproveDocumentRequest(custOpen.RowVersion))).EnsureSuccessStatusCode();

        var custCol = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, d2, 2000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, customer.Id, null, null, null, "Customer payment", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{custCol.Id}/approve", new ApproveDocumentRequest(custCol.RowVersion))).EnsureSuccessStatusCode();

        // 2. Source A: Expenses (1 Approved Cash = 1000, 1 Draft = 999 excluded, 1 Cancelled = 888 excluded)
        var expCats = (await client.GetFromJsonAsync<PagedResult<ExpenseCategoryDto>>("api/v1/expenses/categories?pageSize=20"))!;
        var rentCat = expCats.Items.First(c => c.Code == "EXP-RENT");

        var exp1 = (await (await client.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, d1, 1000m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "HQ Landlord", "R-1", "Boundary Start"))).Content.ReadFromJsonAsync<ExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/expenses/{exp1.Id}/approve", new ApproveDocumentRequest(exp1.RowVersion))).EnsureSuccessStatusCode();

        await client.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, d2, 999m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "Draft", null, "Draft"));

        var expC = (await (await client.PostAsJsonAsync("api/v1/expenses", new CreateExpenseRequest(
            rentCat.Id, null, d2, 888m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "Cancelled", null, "Cancel"))).Content.ReadFromJsonAsync<ExpenseDto>())!;
        var expCApp = (await (await client.PostAsJsonAsync($"api/v1/expenses/{expC.Id}/approve", new ApproveDocumentRequest(expC.RowVersion))).Content.ReadFromJsonAsync<ExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/expenses/{expC.Id}/cancel", new CancelDocumentRequest(expCApp.RowVersion, "Reversed"))).EnsureSuccessStatusCode();

        // 3. Source B: All 9 FinancialExpenseCategory values (each 100 * (int)cat) -> total = 4,500
        decimal expectedVoucherTotal = 0m;
        var allVoucherCats = Enum.GetValues<FinancialExpenseCategory>();
        foreach (var vCat in allVoucherCats)
        {
            var amt = 100m * (int)vCat;
            expectedVoucherTotal += amt;
            var useBank = vCat == FinancialExpenseCategory.Rent;
            var vRepId = vCat is FinancialExpenseCategory.Salaries or FinancialExpenseCategory.Incentives ? rep.Id : (int?)null;
            var vResp = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
                FinancialVoucherType.ExpensePayment, null, vCat == FinancialExpenseCategory.Incentives ? d3 : d2, amt,
                useBank ? PaymentMethod.BankTransfer : PaymentMethod.Cash,
                useBank ? PaymentAccountType.BankAccount : PaymentAccountType.MainCashTreasury,
                useBank ? bank.Id : null, null, null, null, vCat, null, null, null, null, $"Voucher {vCat}", null, vRepId)))
                .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
            (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vResp.Id}/approve", new ApproveDocumentRequest(vResp.RowVersion))).EnsureSuccessStatusCode();
        }
        // Extra out-of-range ExpensePayment on dOutside (excluded when filtering [d1, d3])
        var vOut = (await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, dOutside, 777m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Other, null, null, null, null, "Outside period", null)))
            .Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vOut.Id}/approve", new ApproveDocumentRequest(vOut.RowVersion))).EnsureSuccessStatusCode();

        // 4. Source C: Vehicle + Weekly Custody + All 8 VehicleExpenseCategoryType values (each 50 * (int)cat) -> total = 1,800
        // Note: Custody disbursement (200) and supplement (1600) MUST NOT be counted alongside VehicleExpenses!
        var veh = (await (await client.PostAsJsonAsync("api/v1/vehicles", new CreateVehicleRequest(
            "د ي 7", "Isuzu", "NMR", 2023, new DateOnly(2025, 1, 1), 400_000m, "CH-D7", "EN-D7", 5000m, 1000m))).Content.ReadFromJsonAsync<VehicleDto>())!;
        (await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            veh.Id, ResponsiblePersonType.SalesRepresentative, rep.Id, new DateOnly(2026, 1, 1), 5000m, "Assigned"))).EnsureSuccessStatusCode();

        // Custody disbursed on Nov 9 2026 spanning d2 (Nov 15 2026)
        var custody = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse", new DisburseWeeklyCustodyRequest(
            veh.Id, new DateOnly(2026, 11, 9), 200m, "Weekly custody float"))).Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ent = await db.VehicleWeeklyCustodies.FirstAsync(c => c.Id == custody.Id);
            ent.DisbursedAtUtc = new DateTimeOffset(2026, 11, 9, 0, 0, 0, TimeSpan.Zero);
            await db.SaveChangesAsync();
        }
        custody = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{custody.Id}"))!;

        decimal expectedVehicleTotal = 0m;
        decimal odo = 5100m;
        var allVehCats = Enum.GetValues<VehicleExpenseCategoryType>();
        foreach (var vc in allVehCats)
        {
            var amt = 50m * (int)vc;
            expectedVehicleTotal += amt;
            // Put Fuel on d2 (settled inside custody week) and others on d3 (unsettled WeeklyCustodyId == NULL)
            var dt = vc == VehicleExpenseCategoryType.Fuel ? d2 : d3;
            var ve = (await (await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
                veh.Id, dt, vc, amt, odo += 10m, vc == VehicleExpenseCategoryType.Fuel ? 10m : null, vc == VehicleExpenseCategoryType.Fuel ? 5m : null,
                null, $"VR-{vc}", $"Vehicle {vc}"))).Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
            (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{ve.Id}/approve", new ApproveDocumentRequest(ve.RowVersion))).EnsureSuccessStatusCode();
        }
        // Settle custody for Fuel (50 <= 200 -> return 150) so Fuel gets WeeklyCustodyId != NULL
        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle", new SettleWeeklyCustodyRequest(
            custody.Id, CustodySettlementAction.ReturnToTreasury, "Settled", custody.RowVersion))).EnsureSuccessStatusCode();

        // Draft + Cancelled VehicleExpenses (excluded)
        await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh.Id, d2, VehicleExpenseCategoryType.Fuel, 333m, odo += 10m, 10m, 33.3m, null, "D-V", "Draft Vehicle"));
        var veCan = (await (await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh.Id, d2, VehicleExpenseCategoryType.Other, 444m, odo += 10m, null, null, null, "C-V", "Cancelled Vehicle"))).Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        var veCanApp = (await (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{veCan.Id}/approve", new ApproveDocumentRequest(veCan.RowVersion))).Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{veCan.Id}/cancel", new CancelDocumentRequest(veCanApp.RowVersion, "Void"))).EnsureSuccessStatusCode();

        // Expected totals in [d1..d3]:
        // - Operating Expense: 1 (1,000)
        // - ExpensePayment Vouchers: 9 (4,500 -> Bank=100, Cash=4,400)
        // - VehicleExpenses: 8 (1,800 -> no fabricated AccountType/PaymentMethod)
        // Combined = 18 rows, Operating = 7,300, PurchaseInv = 500, TotalExpenses = 7,800
        var rptPage1 = (await client.GetFromJsonAsync<ExpensesReportResponseDto>(
            $"api/v1/reports/expenses?fromDate={d1:yyyy-MM-dd}&toDate={d3:yyyy-MM-dd}&pageNumber=1&pageSize=5"))!;

        Assert.Equal(18, rptPage1.Summary.TotalCount);
        Assert.Equal(5, rptPage1.PagedRows.Items.Count);
        Assert.Equal(7300m, rptPage1.Summary.TotalOperatingExpenses);
        Assert.Equal(500m, rptPage1.Summary.TotalPurchaseInventoryExpenses);
        Assert.Equal(7800m, rptPage1.Summary.TotalExpenses);
        Assert.Equal(5400m, rptPage1.Summary.CashAmount); // 1000 Exp + 4400 Cash Vouchers
        Assert.Equal(100m, rptPage1.Summary.BankAmount);  // 100 Bank Voucher (Rent)
        Assert.Equal(1800m, rptPage1.Summary.OtherSourceAmount); // 1800 VehicleExpenses
        Assert.Equal(1, rptPage1.Summary.OperatingExpensesCount);
        Assert.Equal(9, rptPage1.Summary.ExpenseVouchersCount);
        Assert.Equal(8, rptPage1.Summary.VehicleExpensesCount);
        Assert.Equal(18, rptPage1.Summary.CategoryBreakdown.Count);
        Assert.Equal(7300m, rptPage1.Summary.CategoryBreakdown.Sum(b => b.TotalAmount));

        // Verify full page + vehicle custody description + non-fabricated nulls on VehicleExpenses
        var fullRpt = (await client.GetFromJsonAsync<ExpensesReportResponseDto>(
            $"api/v1/reports/expenses?fromDate={d1:yyyy-MM-dd}&toDate={d3:yyyy-MM-dd}&pageNumber=1&pageSize=50"))!;
        Assert.Equal(18, fullRpt.PagedRows.Items.Count);
        var fuelRow = Assert.Single(fullRpt.PagedRows.Items, r => r.SourceType == OperatingExpenseSourceType.VehicleExpense && r.CategoryId == CanonicalOperatingExpenseQuery.GetVehicleCategoryId(VehicleExpenseCategoryType.Fuel));
        Assert.Null(fuelRow.PaymentMethod);
        Assert.Null(fuelRow.AccountType);
        Assert.Equal("Vehicle Expense / Custody", fuelRow.AccountNameEn);
        Assert.Equal("مصروف سيارة / عهدة", fuelRow.AccountNameAr);

        // Bank Filter -> returns ONLY Bank Rent Voucher (100) and excludes VehicleExpenses & Cash
        var bankOnly = (await client.GetFromJsonAsync<ExpensesReportResponseDto>(
            $"api/v1/reports/expenses?fromDate={d1:yyyy-MM-dd}&toDate={d3:yyyy-MM-dd}&bankAccountId={bank.Id}"))!;
        Assert.Equal(1, bankOnly.Summary.TotalCount);
        Assert.Equal(100m, bankOnly.Summary.TotalOperatingExpenses);
        Assert.Equal(OperatingExpenseSourceType.ExpenseVoucher, bankOnly.PagedRows.Items[0].SourceType);

        // SourceType Filter -> VehicleExpense only
        var vehOnly = (await client.GetFromJsonAsync<ExpensesReportResponseDto>(
            $"api/v1/reports/expenses?fromDate={d1:yyyy-MM-dd}&toDate={d3:yyyy-MM-dd}&sourceType=3"))!;
        Assert.Equal(8, vehOnly.Summary.TotalCount);
        Assert.Equal(1800m, vehOnly.Summary.TotalOperatingExpenses);

        // Excel & PDF Export parity (EN & AR)
        var xlResp = await client.GetAsync($"api/v1/reports/expenses/export/excel?fromDate={d1:yyyy-MM-dd}&toDate={d3:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, xlResp.StatusCode);
        using (var ms = new MemoryStream(await xlResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var hRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Source");
            var cols = Enumerable.Range(1, 20).TakeWhile(i => !string.IsNullOrEmpty(hRow.Cell(i).GetString()))
                .ToDictionary(i => hRow.Cell(i).GetString(), i => i);
            var dataRows = ws.RowsUsed().Where(r => r.RowNumber() > hRow.RowNumber()).ToList();
            Assert.Equal(18, dataRows.Count);
            Assert.Equal(7300m, dataRows.Sum(r => (decimal)r.Cell(cols["Amount"]).GetDouble()));
        }

        using var verifyScope = factory.Services.CreateScope();
        var sp = verifyScope.ServiceProvider;
        var spyPdf = new D5CapturingPdfExportService(sp.GetRequiredService<IPdfExportService>());
        var rptSvc = new ReportService(
            sp.GetRequiredService<IApplicationDbContext>(),
            new D5TestAdminUser(),
            sp.GetRequiredService<ISystemSettingsAccessor>(),
            sp.GetRequiredService<IExcelExportService>(),
            spyPdf,
            NullLogger<ReportService>.Instance);

        var pdfEn = await rptSvc.ExportExpensesPdfAsync(new ExpensesReportFilterRequest { FromDate = d1, ToDate = d3 }, isRtl: false);
        Assert.True(pdfEn.IsSuccess);
        Assert.Equal(18, spyPdf.LastRenderedRows.Count);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("Vehicle Expense / Custody"));
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("Expense Voucher"));

        var pdfAr = await rptSvc.ExportExpensesPdfAsync(new ExpensesReportFilterRequest { FromDate = d1, ToDate = d3 }, isRtl: true);
        Assert.True(pdfAr.IsSuccess);
        Assert.Equal(18, spyPdf.LastRenderedRows.Count);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("مصروف سيارة / عهدة"));
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("سند صرف مصروف"));
    }

    [Fact]
    public async Task Defect10_CustomerActivity_CutoffBoundariesAndNewCustomerGracePeriod_ConsistentAcrossReports()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر-نشاط", "Egypt Activity", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة-نشاط", "Cairo Activity", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "مدينة نصر", "Nasr City", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-ACT10", "مندوب 10", "Rep 10", "0105551010", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers",
            new CreateSupplierRequest("SUP-ACT10", "مورد 10", "Supplier 10", "0125551010", null, area!.Id, "Cairo", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories",
            new CreateProductCategoryRequest("فئة 10", "Cat 10", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units",
            new CreateUnitRequest("قطعة 10", "Pc 10", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products",
            new CreateProductRequest("PRD-ACT10", "صنف 10", "Prod 10", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses",
            new CreateWarehouseRequest("WH-ACT10", "مخزن 10", "WH 10", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today.AddDays(-120), wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 100m, 50m, 0m, null)],
            []))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion))).EnsureSuccessStatusCode();

        async Task<CustomerDto> CreateCustWithInvoiceAsync(string code, DateOnly? invoiceDate, int createdDaysAgo)
        {
            var cust = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
                code, code, code, "0110000000", null, area.Id, "Addr", 10000m, false, rep!.Id, true)))
                .Content.ReadFromJsonAsync<CustomerDto>())!;
            if (createdDaysAgo > 0)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var c = await db.Customers.FirstAsync(x => x.Id == cust.Id);
                c.CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-createdDaysAgo);
                await db.SaveChangesAsync();
            }
            if (invoiceDate.HasValue)
            {
                var inv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
                    cust.Id, rep.Id, wh.Id, null, invoiceDate.Value, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
                    null, null, null, null, null,
                    [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 1m, 100m, DiscountType.Percentage, 0m, null)],
                    []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
                (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv.Id}/approve", new ApproveDocumentRequest(inv.RowVersion))).EnsureSuccessStatusCode();
            }
            return cust;
        }

        // Exact cutoff boundaries (>= cutoff is Active, < cutoff is Inactive):
        var custDay30 = await CreateCustWithInvoiceAsync("C-D30", today.AddDays(-30), 120);   // On 30d boundary -> Active@30d
        var custDay31 = await CreateCustWithInvoiceAsync("C-D31", today.AddDays(-31), 120);   // Before 30d boundary -> Inactive@30d, Active@60d
        var custDay90 = await CreateCustWithInvoiceAsync("C-D90", today.AddDays(-90), 120);   // On 90d boundary -> Active@90d, Inactive@60d
        var custDay91 = await CreateCustWithInvoiceAsync("C-D91", today.AddDays(-91), 120);   // Before 90d boundary -> Inactive@90d
        var custFresh = await CreateCustWithInvoiceAsync("C-NEW0", null, 0);                  // Created today, 0 txns -> Active (90d grace period)

        // Check Inactive Customers 30 / 60 / 90
        var inact30 = (await client.GetFromJsonAsync<InactiveCustomersReportDto>($"api/v1/reports/inactive-customers?representativeId={rep!.Id}&inactivityDays=30&pageSize=100"))!;
        Assert.DoesNotContain(inact30.PagedRows.Items, r => r.CustomerId == custDay30.Id);
        Assert.DoesNotContain(inact30.PagedRows.Items, r => r.CustomerId == custFresh.Id);
        Assert.Contains(inact30.PagedRows.Items, r => r.CustomerId == custDay31.Id);
        Assert.Contains(inact30.PagedRows.Items, r => r.CustomerId == custDay90.Id);
        Assert.Contains(inact30.PagedRows.Items, r => r.CustomerId == custDay91.Id);

        var inact60 = (await client.GetFromJsonAsync<InactiveCustomersReportDto>($"api/v1/reports/inactive-customers?representativeId={rep.Id}&inactivityDays=60&pageSize=100"))!;
        Assert.DoesNotContain(inact60.PagedRows.Items, r => r.CustomerId == custDay30.Id);
        Assert.DoesNotContain(inact60.PagedRows.Items, r => r.CustomerId == custDay31.Id);
        Assert.DoesNotContain(inact60.PagedRows.Items, r => r.CustomerId == custFresh.Id);
        Assert.Contains(inact60.PagedRows.Items, r => r.CustomerId == custDay90.Id);
        Assert.Contains(inact60.PagedRows.Items, r => r.CustomerId == custDay91.Id);

        var inact90 = (await client.GetFromJsonAsync<InactiveCustomersReportDto>($"api/v1/reports/inactive-customers?representativeId={rep.Id}&inactivityDays=90&pageSize=100"))!;
        Assert.DoesNotContain(inact90.PagedRows.Items, r => r.CustomerId == custDay90.Id);
        Assert.DoesNotContain(inact90.PagedRows.Items, r => r.CustomerId == custFresh.Id);
        Assert.Contains(inact90.PagedRows.Items, r => r.CustomerId == custDay91.Id);

        // Consistency with Representative Performance (90d rule):
        // Active = {custDay30, custDay31, custDay90, custFresh} = 4; Inactive = {custDay91} = 1; Total = 5
        var repPerf = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?representativeId={rep.Id}&fromDate={today.AddDays(-120):yyyy-MM-dd}&toDate={today:yyyy-MM-dd}"))!;
        var repRow = Assert.Single(repPerf.PagedRows.Items);
        Assert.Equal(5, repRow.TotalCustomersCount);
        Assert.Equal(4, repRow.ActiveCustomersCount);
        Assert.Equal(1, repRow.InactiveCustomersCount);
        Assert.Equal(inact90.Summary.TotalCustomersCount, repRow.InactiveCustomersCount);
    }

    [Fact]
    public async Task Defect10_NewCustomersByRepresentative_AttributesHistoricalAcquisition_SupportsStandardAndCustomFy_AndExports()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        var country = await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر-جدد", "Egypt NewCust", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة-جدد", "Cairo NewCust", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var repA = await (await admin.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-NCA", "مندوب أ", "Rep A", "0107770001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var repB = await (await admin.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-NCB", "مندوب ب", "Rep B", "0107770002", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        // Create 4 customers:
        // c1: Rep A inside 2026 (2026-03-10)
        // c2: Rep A inside 2026 (2026-08-15), later reassigned to Rep B -> MUST still attribute to Rep A!
        // c3: Rep B inside 2026 (2026-09-20)
        // c4: Rep A outside 2026 (2025-05-01) -> excluded from 2026, included in 2025 / Custom 2025-07-01 check
        var c1 = (await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "NC-1", "جديد 1", "New Cust 1", "0117770001", null, area!.Id, "Addr 1", 1000m, false, repA!.Id, true))).Content.ReadFromJsonAsync<CustomerDto>())!;
        var c2 = (await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "NC-2", "جديد 2", "New Cust 2", "0117770002", null, area.Id, "Addr 2", 1000m, false, repA.Id, true))).Content.ReadFromJsonAsync<CustomerDto>())!;
        var c3 = (await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "NC-3", "جديد 3", "New Cust 3", "0117770003", null, area.Id, "Addr 3", 1000m, false, repB!.Id, true))).Content.ReadFromJsonAsync<CustomerDto>())!;
        var c4 = (await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "NC-4", "جديد 4", "New Cust 4", "0117770004", null, area.Id, "Addr 4", 1000m, false, repA.Id, true))).Content.ReadFromJsonAsync<CustomerDto>())!;

        // Reassign c2 from Rep A to Rep B via real update endpoint
        var reassignResp = await admin.PutAsJsonAsync($"api/v1/customers/{c2.Id}", new UpdateCustomerRequest(
            c2.Code, c2.NameAr, c2.NameEn, c2.Phone, c2.Email, area.Id, "Addr 2",
            1000m, false, repB.Id, true, c2.RowVersion));
        reassignResp.EnsureSuccessStatusCode();

        // Set explicit historical CreatedAtUtc dates and align initial assignments chronologically
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Customers.FirstAsync(x => x.Id == c1.Id)).CreatedAtUtc = new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero);
            (await db.Customers.FirstAsync(x => x.Id == c2.Id)).CreatedAtUtc = new DateTimeOffset(2026, 8, 15, 10, 0, 0, TimeSpan.Zero);
            (await db.Customers.FirstAsync(x => x.Id == c3.Id)).CreatedAtUtc = new DateTimeOffset(2026, 9, 20, 10, 0, 0, TimeSpan.Zero);
            (await db.Customers.FirstAsync(x => x.Id == c4.Id)).CreatedAtUtc = new DateTimeOffset(2025, 5, 1, 10, 0, 0, TimeSpan.Zero);
            await db.SaveChangesAsync();
        }

        // 1. Standard FY 2026 (All reps): Total = 3 (c1, c2 -> Rep A; c3 -> Rep B; c4 excluded)
        var rpt2026All = (await admin.GetFromJsonAsync<NewCustomersByRepresentativeReportDto>(
            "api/v1/reports/new-customers-by-representative?financialYear=2026&pageSize=100"))!;
        Assert.Equal(3, rpt2026All.Summary.TotalNewCustomersCount);
        Assert.Equal(new DateOnly(2026, 1, 1), rpt2026All.Summary.PeriodStartDate);
        Assert.Equal(new DateOnly(2026, 12, 31), rpt2026All.Summary.PeriodEndDate);
        Assert.Equal(2, rpt2026All.Summary.RepresentativeBreakdown.First(b => b.RepresentativeId == repA.Id).NewCustomersCount);
        Assert.Equal(1, rpt2026All.Summary.RepresentativeBreakdown.First(b => b.RepresentativeId == repB.Id).NewCustomersCount);
        Assert.DoesNotContain(rpt2026All.PagedRows.Items, r => r.CustomerId == c4.Id);

        // Reassigned customer c2 retains historical AcquisitionRepresentativeId == repA while showing CurrentRepresentativeId == repB
        var c2Row = Assert.Single(rpt2026All.PagedRows.Items, r => r.CustomerId == c2.Id);
        Assert.Equal(repA.Id, c2Row.AcquisitionRepresentativeId);
        Assert.Equal(repB.Id, c2Row.CurrentRepresentativeId);

        // 2. Filtering by Rep B returns ONLY c3 (count = 1), never c2!
        var rptRepB = (await admin.GetFromJsonAsync<NewCustomersByRepresentativeReportDto>(
            $"api/v1/reports/new-customers-by-representative?financialYear=2026&representativeId={repB.Id}"))!;
        Assert.Equal(1, rptRepB.Summary.TotalNewCustomersCount);
        var onlyRepBRow = Assert.Single(rptRepB.PagedRows.Items);
        Assert.Equal(c3.Id, onlyRepBRow.CustomerId);

        // 3. Empty FY (2020) returns 0 cleanly
        var rptEmpty = (await admin.GetFromJsonAsync<NewCustomersByRepresentativeReportDto>(
            "api/v1/reports/new-customers-by-representative?financialYear=2020"))!;
        Assert.Equal(0, rptEmpty.Summary.TotalNewCustomersCount);
        Assert.Empty(rptEmpty.Summary.RepresentativeBreakdown);
        Assert.Empty(rptEmpty.PagedRows.Items);

        // 4. Custom FY mode in SystemSettings (2026-07-01 .. 2027-06-30): omits dates -> returns ONLY c2 (Aug 2026) and c3 (Sep 2026), excludes c1 (Mar 2026)
        var settings = (await admin.GetFromJsonAsync<SalesSystem.Contracts.Settings.SystemSettingsDto>("api/v1/settings"))!;
        var customReq = new SalesSystem.Contracts.Settings.UpdateSystemSettingsRequest(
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
        (await admin.PutAsJsonAsync("api/v1/settings", customReq)).EnsureSuccessStatusCode();

        var rptCustomFy = (await admin.GetFromJsonAsync<NewCustomersByRepresentativeReportDto>(
            "api/v1/reports/new-customers-by-representative"))!;
        Assert.Equal(2026, rptCustomFy.Summary.FinancialYear);
        Assert.Equal(new DateOnly(2026, 7, 1), rptCustomFy.Summary.PeriodStartDate);
        Assert.Equal(new DateOnly(2027, 6, 30), rptCustomFy.Summary.PeriodEndDate);
        Assert.Equal(2, rptCustomFy.Summary.TotalNewCustomersCount);
        Assert.DoesNotContain(rptCustomFy.PagedRows.Items, r => r.CustomerId == c1.Id);
        Assert.Contains(rptCustomFy.PagedRows.Items, r => r.CustomerId == c2.Id);
        Assert.Contains(rptCustomFy.PagedRows.Items, r => r.CustomerId == c3.Id);

        // 5. Excel & PDF Exports
        var excelResp = await admin.GetAsync("api/v1/reports/new-customers-by-representative/export/excel");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        using (var ms = new MemoryStream(await excelResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var hRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Customer ID");
            var dataRows = ws.RowsUsed().Where(r => r.RowNumber() > hRow.RowNumber()).ToList();
            Assert.Equal(2, dataRows.Count);
        }

        var pdfEn = await admin.GetAsync("api/v1/reports/new-customers-by-representative/export/pdf?lang=en");
        Assert.Equal(HttpStatusCode.OK, pdfEn.StatusCode);
        Assert.NotEmpty(await pdfEn.Content.ReadAsByteArrayAsync());

        var pdfAr = await admin.GetAsync("api/v1/reports/new-customers-by-representative/export/pdf?lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfAr.StatusCode);
        Assert.NotEmpty(await pdfAr.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task RepresentativePerformance_MultiLineInvoice_HeaderDiscount_PartialReturn_CalculatesProportionalRoundingAndAchievement()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));

        // 1. Setup master data
        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>())!;
        var rep = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "D5-ML-R1", "مندوب متعدد", "MultiLine Rep", null, null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var cust = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "D5-ML-C1", "عميل متعدد", "MultiLine Cust", "0101112223", null, area.Id, "Maadi", 500000m, true, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>())!;
        var supplier = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "D5-ML-SUP", "مورد", "Supplier", "0121112223", null, area.Id, "Maadi", true)))
            .Content.ReadFromJsonAsync<SupplierDto>())!;
        var cat = (await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة", "Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>())!;
        var prod1 = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "D5-ML-P1", "صنف 1", "Product 1", null, cat.Id, unit.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var prod2 = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "D5-ML-P2", "صنف 2", "Product 2", null, cat.Id, unit.Id, 200m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var wh = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "D5-ML-WH", "مستودع", "Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;

        // 2. Stock via approved purchase invoice: prod1 @ 40, prod2 @ 80
        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, today, wh.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [
                new PurchaseInvoiceLineRequest(prod1.Id, null, unit.Id, 50m, 40m, 0m, null),
                new PurchaseInvoiceLineRequest(prod2.Id, null, unit.Id, 50m, 80m, 0m, null)
            ], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Monthly target for current month = 1,000.00
        var targetAmounts = Enumerable.Range(1, 12).Select(m => m == today.Month ? 1000m : 0m).ToArray();
        var tgtResp = await client.PostAsJsonAsync("api/v1/sales-targets", new SetSalesRepresentativeTargetRequest(
            rep.Id, today.Year,
            targetAmounts[0], targetAmounts[1], targetAmounts[2], targetAmounts[3],
            targetAmounts[4], targetAmounts[5], targetAmounts[6], targetAmounts[7],
            targetAmounts[8], targetAmounts[9], targetAmounts[10], targetAmounts[11],
            "D5 Multi-line target"));
        tgtResp.EnsureSuccessStatusCode();

        // 4. Multi-line invoice with mixed line discounts + fixed header discount + 14% VAT:
        //    Line 1 (prod1): 3 x 100 = 300, line discount 10% (30) -> LineNet = 270.00, COGS = 120.00
        //    Line 2 (prod2): 2 x 200 = 400, line discount fixed 50 -> LineNet = 350.00, COGS = 160.00
        //    GoodsSubtotal = 620.00, HeaderDiscount = 100.00 (fixed) -> NetGoods = 520.00
        //    Proportional header discount:
        //      Line 1 = Round(100 * 270 / 620, 4) = 43.5484 -> EffectiveNetAmount = 226.4516
        //      Line 2 = 100 - 43.5484 = 56.4516             -> EffectiveNetAmount = 293.5484
        //    Tax (14% of 520) = 72.80, GrandTotal = 592.80
        var inv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, rep.Id, wh.Id, null, today, DiscountType.FixedAmount, 100m, 14m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [
                new SalesInvoiceLineRequest(prod1.Id, null, unit.Id, 3m, 100m, DiscountType.Percentage, 10m, null),
                new SalesInvoiceLineRequest(prod2.Id, null, unit.Id, 2m, 200m, DiscountType.FixedAmount, 50m, null)
            ], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        inv = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv.Id}/approve", new ApproveDocumentRequest(inv.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        Assert.Equal(620m, inv.GoodsSubtotal);
        Assert.Equal(100m, inv.HeaderDiscountAmount);
        Assert.Equal(520m, inv.NetGoodsTotal);
        Assert.Equal(72.80m, inv.TaxAmount);
        Assert.Equal(592.80m, inv.GrandTotal);

        // 5. Partial return on Line 1 only (qty 1 out of 3):
        //    unitPrice = Round(226.4516 / 3, 4) = 75.4839
        //    lineSub   = Round(1 * 75.4839, 4)  = 75.4839 (ex-tax)
        //    taxAmount = Round(75.4839 * 0.14, 4) = 10.5677
        //    totalRet  = 86.0516
        //    returnedCogs = 1 * 40 = 40.00
        var line1 = inv.Lines.Single(l => l.ProductId == prod1.Id);
        var ret = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            inv.Id, wh.Id, null, today, "Partial return on line 1", null,
            [new SalesReturnLineRequest(line1.Id, 1m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        ret = (await (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret.Id}/approve", new ApproveDocumentRequest(ret.RowVersion)))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;

        Assert.Equal(75.4839m, ret.Subtotal);
        Assert.Equal(10.5677m, ret.TaxAmount);
        Assert.Equal(86.0516m, ret.TotalReturnAmount);

        // 6. Verify Representative Performance against independently computed expected values
        var rpt = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?fromDate={monthStart:yyyy-MM-dd}&toDate={monthEnd:yyyy-MM-dd}&representativeId={rep.Id}"))!;
        var row = Assert.Single(rpt.PagedRows.Items);

        const decimal expectedGross = 620m;
        const decimal expectedDiscounts = 100m;
        const decimal expectedReturns = 75.4839m;
        const decimal expectedNet = expectedGross - expectedDiscounts - expectedReturns; // 444.5161
        const decimal expectedGrossProfit = (520m - 75.4839m) - (280m - 40m);            // 204.5161
        const decimal expectedTarget = 1000m;
        const decimal expectedAchievementPct = 44.45m;                                   // Round(44.45161, 2)
        const decimal expectedRemaining = expectedTarget - expectedNet;                  // 555.4839

        Assert.Equal(expectedGross, row.GrossSales);
        Assert.Equal(expectedDiscounts, row.DiscountsAmount);
        Assert.Equal(expectedReturns, row.ReturnsAmount);
        Assert.Equal(expectedNet, row.NetSales);
        Assert.Equal(expectedGrossProfit, row.GrossProfit);
        Assert.True(row.IsTargetDefined);
        Assert.Equal(expectedTarget, row.TargetAmount);
        Assert.Equal(expectedAchievementPct, row.AchievementPercentage);
        Assert.Equal(expectedRemaining, row.RemainingTargetAmount);

        Assert.Equal(expectedGross, rpt.Summary.TotalGrossSales);
        Assert.Equal(expectedDiscounts, rpt.Summary.TotalDiscountsAmount);
        Assert.Equal(expectedReturns, rpt.Summary.TotalReturnsAmount);
        Assert.Equal(expectedNet, rpt.Summary.TotalNetSales);
        Assert.Equal(expectedGrossProfit, rpt.Summary.TotalGrossProfit);
        Assert.Equal(expectedAchievementPct, rpt.Summary.OverallAchievementPercentage);
        Assert.Equal(expectedRemaining, rpt.Summary.TotalRemainingTargetAmount);
    }

    [Fact]
    public async Task RepresentativePerformance_CrossPeriodReturn_AndPartialMonthTargetProration_ExceedingTarget()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var m1Start = new DateOnly(2026, 1, 1);
        var m1End = new DateOnly(2026, 1, 31);
        var m2Start = new DateOnly(2026, 2, 1);
        var m2End = new DateOnly(2026, 2, 28);
        var partialEnd = new DateOnly(2026, 1, 10); // 10 of 31 days in January

        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "مدينة نصر", "Nasr City", true)))
            .Content.ReadFromJsonAsync<AreaDto>())!;
        var rep = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "D5-XP-R1", "مندوب فترة", "CrossPeriod Rep", null, null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var cust = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "D5-XP-C1", "عميل فترة", "CrossPeriod Cust", "0102223334", null, area.Id, "Nasr City", 500000m, true, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>())!;
        var supplier = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "D5-XP-SUP", "مورد", "Supplier", "0122223334", null, area.Id, "Nasr City", true)))
            .Content.ReadFromJsonAsync<SupplierDto>())!;
        var cat = (await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة", "Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>())!;
        var prod = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "D5-XP-P1", "صنف فترة", "CrossPeriod Product", null, cat.Id, unit.Id, 200m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var wh = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "D5-XP-WH", "مستودع", "Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;

        // Stock 100 units @ 50 on 2026-01-01
        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, m1Start, wh.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 100m, 50m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // Monthly targets: Jan = 3,100 (100/day for 31 days), Feb = 2,800 (100/day for 28 days)
        (await client.PostAsJsonAsync("api/v1/sales-targets", new SetSalesRepresentativeTargetRequest(
            rep.Id, 2026, 3100m, 2800m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, "D5 cross-period target")))
            .EnsureSuccessStatusCode();

        // Invoice in January (2026-01-10): 10 x 200 = 2,000, Fixed header discount = 200 -> NetGoods = 1,800, 14% VAT, COGS = 500
        var inv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, rep.Id, wh.Id, null, new DateOnly(2026, 1, 10), DiscountType.FixedAmount, 200m, 14m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 10m, 200m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        inv = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv.Id}/approve", new ApproveDocumentRequest(inv.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        // Return in February (2026-02-05): qty 2 -> unitPrice = 1800 / 10 = 180 -> Subtotal = 360 ex-tax, ReturnedCogs = 100
        var ret = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            inv.Id, wh.Id, null, new DateOnly(2026, 2, 5), "Cross-period return", null,
            [new SalesReturnLineRequest(inv.Lines[0].Id, 2m, StockStatus.Available, "Returned next month", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret.Id}/approve", new ApproveDocumentRequest(ret.RowVersion)))
            .EnsureSuccessStatusCode();

        // A. Invoice period only (Jan 2026)
        var janRpt = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?fromDate={m1Start:yyyy-MM-dd}&toDate={m1End:yyyy-MM-dd}&representativeId={rep.Id}"))!;
        var janRow = Assert.Single(janRpt.PagedRows.Items);
        Assert.Equal(2000m, janRow.GrossSales);
        Assert.Equal(200m, janRow.DiscountsAmount);
        Assert.Equal(0m, janRow.ReturnsAmount);
        Assert.Equal(1800m, janRow.NetSales);
        Assert.Equal(1300m, janRow.GrossProfit);
        Assert.Equal(3100m, janRow.TargetAmount);
        Assert.Equal(58.06m, janRow.AchievementPercentage); // Round(1800/3100 * 100, 2)
        Assert.Equal(1300m, janRow.RemainingTargetAmount);

        // B. Return period only (Feb 2026)
        var febRpt = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?fromDate={m2Start:yyyy-MM-dd}&toDate={m2End:yyyy-MM-dd}&representativeId={rep.Id}"))!;
        var febRow = Assert.Single(febRpt.PagedRows.Items);
        Assert.Equal(0m, febRow.GrossSales);
        Assert.Equal(0m, febRow.DiscountsAmount);
        Assert.Equal(360m, febRow.ReturnsAmount);
        Assert.Equal(-360m, febRow.NetSales);
        Assert.Equal(-260m, febRow.GrossProfit); // -(360 - 100)
        Assert.Equal(2800m, febRow.TargetAmount);
        Assert.Equal(-12.86m, febRow.AchievementPercentage); // Round(-360/2800 * 100, 2)
        Assert.Equal(3160m, febRow.RemainingTargetAmount);  // 2800 - (-360)

        // C. Combined span (Jan-Feb 2026)
        var spanRpt = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?fromDate={m1Start:yyyy-MM-dd}&toDate={m2End:yyyy-MM-dd}&representativeId={rep.Id}"))!;
        var spanRow = Assert.Single(spanRpt.PagedRows.Items);
        Assert.Equal(2000m, spanRow.GrossSales);
        Assert.Equal(200m, spanRow.DiscountsAmount);
        Assert.Equal(360m, spanRow.ReturnsAmount);
        Assert.Equal(1440m, spanRow.NetSales);
        Assert.Equal(1040m, spanRow.GrossProfit); // (1800 - 360) - (500 - 100)
        Assert.Equal(5900m, spanRow.TargetAmount);
        Assert.Equal(24.41m, spanRow.AchievementPercentage); // Round(1440/5900 * 100, 2)
        Assert.Equal(4460m, spanRow.RemainingTargetAmount);

        // D. Partial-month window (Jan 1..Jan 10 = 10/31 of 3,100 = 1,000 prorated target) -> Net Sales exceeds target!
        var partialRpt = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?fromDate={m1Start:yyyy-MM-dd}&toDate={partialEnd:yyyy-MM-dd}&representativeId={rep.Id}"))!;
        var partialRow = Assert.Single(partialRpt.PagedRows.Items);
        Assert.Equal(1800m, partialRow.NetSales);
        Assert.Equal(1000m, partialRow.TargetAmount);
        Assert.Equal(180m, partialRow.AchievementPercentage);
        Assert.Equal(-800m, partialRow.RemainingTargetAmount);
        Assert.Equal(-800m, partialRpt.Summary.TotalRemainingTargetAmount);
    }

    [Fact]
    public async Task RepresentativePerformance_Exports_SummaryCardsAndUnassignedDiscount_MatchApiResponse()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));

        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "الدقي", "Dokki", true)))
            .Content.ReadFromJsonAsync<AreaDto>())!;
        var rep = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "D5-EXP-R1", "مندوب تصدير", "Export Rep", null, null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var cust = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "D5-EXP-C1", "عميل تصدير", "Export Cust", "0103334445", null, area.Id, "Dokki", 500000m, true, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>())!;
        var supplier = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "D5-EXP-SUP", "مورد", "Supplier", "0123334445", null, area.Id, "Dokki", true)))
            .Content.ReadFromJsonAsync<SupplierDto>())!;
        var cat = (await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة", "Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>())!;
        var prod = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "D5-EXP-P1", "صنف تصدير", "Export Product", null, cat.Id, unit.Id, 250m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var wh = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "D5-EXP-WH", "مستودع", "Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;

        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, today, wh.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 100m, 50m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // Monthly target for current month = 5,000
        var targetAmounts = Enumerable.Range(1, 12).Select(m => m == today.Month ? 5000m : 0m).ToArray();
        (await client.PostAsJsonAsync("api/v1/sales-targets", new SetSalesRepresentativeTargetRequest(
            rep.Id, today.Year,
            targetAmounts[0], targetAmounts[1], targetAmounts[2], targetAmounts[3],
            targetAmounts[4], targetAmounts[5], targetAmounts[6], targetAmounts[7],
            targetAmounts[8], targetAmounts[9], targetAmounts[10], targetAmounts[11],
            "D5 export test target")))
            .EnsureSuccessStatusCode();

        // Assigned rep invoice: Gross = 3,000, Discount = 300 -> Net = 2,700
        var assignedInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, rep.Id, wh.Id, null, today, DiscountType.FixedAmount, 300m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 12m, 250m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{assignedInv.Id}/approve", new ApproveDocumentRequest(assignedInv.RowVersion)))
            .EnsureSuccessStatusCode();

        // Legacy unassigned invoice: Gross = 1,000, Discount = 200, Return = 200 -> Net = 600
        var legacyInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust.Id, rep.Id, wh.Id, null, today, DiscountType.FixedAmount, 200m, 14m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 4m, 250m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        legacyInv = (await (await client.PostAsJsonAsync($"api/v1/sales/invoices/{legacyInv.Id}/approve", new ApproveDocumentRequest(legacyInv.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var legacyRet = (await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            legacyInv.Id, wh.Id, null, today, "Unassigned return", null,
            [new SalesReturnLineRequest(legacyInv.Lines[0].Id, 1m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{legacyRet.Id}/approve", new ApproveDocumentRequest(legacyRet.RowVersion)))
            .EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SalesInvoices
                .Where(i => i.Id == legacyInv.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.SalesRepresentativeId, (int?)null));
        }

        // 1. Fetch authoritative API response
        var apiRpt = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?fromDate={monthStart:yyyy-MM-dd}&toDate={monthEnd:yyyy-MM-dd}&pageSize=50"))!;
        Assert.Equal(4000m, apiRpt.Summary.TotalGrossSales);
        Assert.Equal(500m, apiRpt.Summary.TotalDiscountsAmount);
        Assert.Equal(200m, apiRpt.Summary.TotalReturnsAmount);
        Assert.Equal(3300m, apiRpt.Summary.TotalNetSales);
        Assert.Equal(5000m, apiRpt.Summary.TotalTargetAmount);
        // OverallAchievementPercentage uses assignedNet (2,700) / totalTarget (5,000) = 54.00%, excluding synthetic Unassigned row
        Assert.Equal(54m, apiRpt.Summary.OverallAchievementPercentage);
        var unassignedDto = apiRpt.PagedRows.Items.Single(r => r.RepresentativeId == 0);
        Assert.Equal(200m, unassignedDto.DiscountsAmount);

        // 2. Verify actual generated Excel workbook bytes (Summary Cards + Unassigned row)
        var excelResp = await client.GetAsync(
            $"api/v1/reports/representative-performance/export/excel?fromDate={monthStart:yyyy-MM-dd}&toDate={monthEnd:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        using (var ms = new MemoryStream(await excelResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);

            static string? FindSummaryValue(IXLWorksheet sheet, string label)
            {
                foreach (var cell in sheet.CellsUsed())
                {
                    if (cell.GetString() == label)
                        return sheet.Cell(cell.Address.RowNumber + 1, cell.Address.ColumnNumber).GetString();
                }
                return null;
            }

            Assert.Equal($"{apiRpt.Summary.TotalDiscountsAmount:N2}", FindSummaryValue(ws, "Discounts"));
            Assert.Equal($"{apiRpt.Summary.TotalNetSales:N2}", FindSummaryValue(ws, "Net Sales"));
            Assert.Equal($"{apiRpt.Summary.OverallAchievementPercentage:N2}%", FindSummaryValue(ws, "Achievement %"));

            var headerRow = ws.RowsUsed().First(r =>
                r.CellsUsed().Any(c => c.GetString() == "Code") &&
                r.CellsUsed().Any(c => c.GetString() == "Discounts"));
            var discountsCol = headerRow.CellsUsed().First(c => c.GetString() == "Discounts").Address.ColumnNumber;
            var codeCol = headerRow.CellsUsed().First(c => c.GetString() == "Code").Address.ColumnNumber;
            var unassignedRow = ws.RowsUsed()
                .First(r => r.RowNumber() > headerRow.RowNumber() && r.Cell(codeCol).GetString() == unassignedDto.RepresentativeCode);
            Assert.Equal(unassignedDto.DiscountsAmount, unassignedRow.Cell(discountsCol).GetValue<decimal>());
        }

        // 3. Verify HTTP PDF endpoints return real PDF bytes
        var pdfEnResp = await client.GetAsync(
            $"api/v1/reports/representative-performance/export/pdf?fromDate={monthStart:yyyy-MM-dd}&toDate={monthEnd:yyyy-MM-dd}&lang=en");
        Assert.Equal(HttpStatusCode.OK, pdfEnResp.StatusCode);
        var pdfEnBytes = await pdfEnResp.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfEnBytes, 0, 4));

        var pdfArResp = await client.GetAsync(
            $"api/v1/reports/representative-performance/export/pdf?fromDate={monthStart:yyyy-MM-dd}&toDate={monthEnd:yyyy-MM-dd}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfArResp.StatusCode);
        var pdfArBytes = await pdfArResp.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfArBytes, 0, 4));

        // 4. Verify rendered PDF Summary Cards and Unassigned row values via capturing wrapper around real QuestPdfExportService
        using var pdfScope = factory.Services.CreateScope();
        var dbCtx = pdfScope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var excelSvc = pdfScope.ServiceProvider.GetRequiredService<IExcelExportService>();
        var realPdfSvc = pdfScope.ServiceProvider.GetRequiredService<IPdfExportService>();
        var spyPdf = new D5CapturingPdfExportService(realPdfSvc);
        var currentUser = new D5TestAdminUser();
        var settingsAccessor = pdfScope.ServiceProvider.GetRequiredService<ISystemSettingsAccessor>();
        var reportSvc = new ReportService(dbCtx, currentUser, settingsAccessor, excelSvc, spyPdf, Microsoft.Extensions.Logging.Abstractions.NullLogger<ReportService>.Instance);

        var enExport = await reportSvc.ExportRepresentativePerformancePdfAsync(new RepresentativePerformanceFilterRequest
        {
            FromDate = monthStart,
            ToDate = monthEnd
        }, isRtl: false);
        Assert.True(enExport.IsSuccess);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(enExport.Value!.Content, 0, 4));
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "Discounts" && c.Value == $"{apiRpt.Summary.TotalDiscountsAmount:N2}");
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "Net Sales" && c.Value == $"{apiRpt.Summary.TotalNetSales:N2}");
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "Achievement %" && c.Value == $"{apiRpt.Summary.OverallAchievementPercentage:N2}%");
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "Current Outstanding Balance" && c.Value == $"{apiRpt.Summary.TotalOutstandingCustomerBalances:N2}");
        Assert.Contains("Current Outstanding Balance", spyPdf.LastColumnHeaders);
        Assert.Contains("Current balance as of today; not limited to the selected date range.", spyPdf.LastSubtitle);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains(unassignedDto.RepresentativeNameEn) && r.Contains($"{unassignedDto.DiscountsAmount:N2}"));

        var arExport = await reportSvc.ExportRepresentativePerformancePdfAsync(new RepresentativePerformanceFilterRequest
        {
            FromDate = monthStart,
            ToDate = monthEnd
        }, isRtl: true);
        Assert.True(arExport.IsSuccess);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(arExport.Value!.Content, 0, 4));
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "الخصومات" && c.Value == $"{apiRpt.Summary.TotalDiscountsAmount:N2}");
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "صافي المبيعات" && c.Value == $"{apiRpt.Summary.TotalNetSales:N2}");
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "نسبة الإنجاز %" && c.Value == $"{apiRpt.Summary.OverallAchievementPercentage:N2}%");
        Assert.Contains(spyPdf.LastSummaryCards, c => c.Label == "المديونية الحالية" && c.Value == $"{apiRpt.Summary.TotalOutstandingCustomerBalances:N2}");
        Assert.Contains("المديونية الحالية", spyPdf.LastColumnHeaders);
        Assert.Contains("الرصيد الحالي حتى اليوم، ولا يقتصر على الفترة المحددة.", spyPdf.LastSubtitle);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains(unassignedDto.RepresentativeNameAr) && r.Contains($"{unassignedDto.DiscountsAmount:N2}"));

        // 5. Confirm DEFECT-14 Option A: live CustomerBalances calculation unchanged on an earlier empty period (Jan 2025)
        var earlierPeriodRpt = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            "api/v1/reports/representative-performance?fromDate=2025-01-01&toDate=2025-01-31&pageSize=50"))!;
        Assert.Equal(0m, earlierPeriodRpt.Summary.TotalNetSales);
        Assert.Equal(apiRpt.Summary.TotalOutstandingCustomerBalances, earlierPeriodRpt.Summary.TotalOutstandingCustomerBalances);
    }
}
