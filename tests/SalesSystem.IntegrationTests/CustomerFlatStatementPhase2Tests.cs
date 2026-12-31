using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using Xunit;
using Xunit.Abstractions;

namespace SalesSystem.IntegrationTests;

public sealed class CustomerFlatStatementPhase2Tests(SalesWebApplicationFactory factory, ITestOutputHelper output)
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
    public async Task CustomerFlatStatement_MultiItemInvoice_Return_Collection_Pagination_AndExports_Reconcile()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Master data
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "مدينة نصر", "Nasr City", true)))
            .Content.ReadFromJsonAsync<AreaDto>();
        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "P2-REP", "مندوب 2", "P2 Rep", "01012345678", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "P2-CUS", "عميل المرحلة 2", "Phase 2 Customer", "01112345678", null, area!.Id, "Nasr City", 200000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "P2-SUP", "مورد المرحلة 2", "Phase 2 Supplier", "01212345678", null, area.Id, "Nasr City", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("تصنيف 2", "P2 Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prodA = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "P2-A", "صنف أ", "Product A", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var prodB = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "P2-B", "صنف ب", "Product B", null, cat.Id, unit.Id, 1500m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "P2-WH", "مخزن 2", "P2 Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Stock in via approved purchase invoice
        var pur = await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [
                new PurchaseInvoiceLineRequest(prodA!.Id, null, unit.Id, 20m, 500m, 0m, null),
                new PurchaseInvoiceLineRequest(prodB!.Id, null, unit.Id, 20m, 800m, 0m, null)
            ], []))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur!.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // Doc 1: Multi-item Credit Sales Invoice with line discount (100) + header discount (200)
        //   Item A: 2 * 1000 - 100 = 1,900
        //   Item B: 1 * 1500       = 1,500
        //   Subtotal = 3,400, Header Discount = 200 => Authoritative GrandTotal = 3,200
        var sale1 = await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer!.Id, rep!.Id, wh.Id, null, today, DiscountType.FixedAmount, 200m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, "P2 multi-item credit",
            [
                new SalesInvoiceLineRequest(prodA.Id, null, unit.Id, 2m, 1000m, DiscountType.FixedAmount, 100m, null),
                new SalesInvoiceLineRequest(prodB.Id, null, unit.Id, 1m, 1500m, DiscountType.FixedAmount, 0m, null)
            ], []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{sale1!.Id}/approve", new ApproveDocumentRequest(sale1.RowVersion)))
            .EnsureSuccessStatusCode();

        // Doc 2: Customer collection (1,000) -> Receivable = 2,200
        var col = await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 1000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            customer.Id, sale1.Id, null, null, "P2 collection", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>();
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{col!.Id}/approve", new ApproveDocumentRequest(col.RowVersion)))
            .EnsureSuccessStatusCode();

        // Doc 3: Cash sales invoice (1 * 1000 = 1,000)
        var sale2 = await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer.Id, rep.Id, wh.Id, null, today, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 1000m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, "P2 cash sale",
            [new SalesInvoiceLineRequest(prodA.Id, null, unit.Id, 1m, 1000m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{sale2!.Id}/approve", new ApproveDocumentRequest(sale2.RowVersion)))
            .EnsureSuccessStatusCode();

        // Doc 4: Sales Return on Cash invoice (1 * 1000 = 1,000) -> RefundPayable = 1,000, Receivable stays 2,200!
        var ret = await (await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            sale2.Id, wh.Id, null, today, "P2 return on cash sale", null,
            [new SalesReturnLineRequest(sale2.Lines[0].Id, 1m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{ret!.Id}/approve", new ApproveDocumentRequest(ret.RowVersion)))
            .EnsureSuccessStatusCode();

        // 1. Query full flat statement
        var stResp = await client.GetAsync($"api/v1/sales/customers/ledger/flat?customerId={customer.Id}&pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, stResp.StatusCode);
        var st = (await stResp.Content.ReadFromJsonAsync<CustomerFlatStatementDto>())!;

        Assert.Equal(4, st.TotalDocumentCount);
        Assert.Equal(0m, st.OpeningReceivableBalance);
        Assert.Equal(0m, st.OpeningRefundPayableBalance);
        Assert.Equal(2200m, st.ClosingReceivableBalance);
        Assert.Equal(1000m, st.ClosingRefundPayableBalance);

        // Verify Doc 1 (sale1) has 2 Item rows + 1 DocumentTotal row with authoritative 3,200 (NOT 3,400!)
        var inv1Rows = st.Rows.Where(r => r.DocumentNumber == sale1.InvoiceNumber).ToList();
        Assert.Equal(3, inv1Rows.Count);
        Assert.Equal(StatementRowType.Item, inv1Rows[0].RowType);
        Assert.Equal(StatementRowType.Item, inv1Rows[1].RowType);
        Assert.Equal(StatementRowType.DocumentTotal, inv1Rows[2].RowType);
        Assert.Null(inv1Rows[0].Debit);
        Assert.Null(inv1Rows[0].BalanceAfter);
        Assert.Null(inv1Rows[1].Debit);
        Assert.Null(inv1Rows[1].BalanceAfter);
        Assert.Equal(3200m, inv1Rows[2].DocumentTotal);
        Assert.Equal(200m, inv1Rows[2].HeaderDiscountAmount);
        Assert.Equal(3200m, inv1Rows[2].BalanceAfter);

        // Verify RefundPayable kept strictly separate on Doc 4
        var retTotalRow = Assert.Single(st.Rows, r => r.DocumentNumber == ret.ReturnNumber && r.RowType == StatementRowType.DocumentTotal);
        Assert.Equal(2200m, retTotalRow.BalanceAfter);
        Assert.Equal(1000m, retTotalRow.RefundBalanceAfter);

        // Verify Excel SUM safety across all rows
        Assert.Equal(4200m, st.Rows.Sum(r => r.Debit ?? 0m));  // 3,200 + 1,000
        Assert.Equal(3000m, st.Rows.Sum(r => r.Credit ?? 0m)); // 1,000 (col) + 1,000 (cash paid) + 1,000 (return)

        // 2. Document-level pagination check (pageSize = 2)
        var page1 = (await client.GetFromJsonAsync<CustomerFlatStatementDto>(
            $"api/v1/sales/customers/ledger/flat?customerId={customer.Id}&pageNumber=1&pageSize=2"))!;
        Assert.Equal(4, page1.TotalDocumentCount);
        Assert.Equal(2200m, page1.ClosingReceivableBalance);
        Assert.Equal(1000m, page1.ClosingRefundPayableBalance);
        // Page 1 contains Doc 1 (2 items + 1 total) + Doc 2 (1 tx) + Opening + Closing = 6 rows
        Assert.Equal(6, page1.Rows.Count);

        // 3. Excel Export check (numeric cells + zero double counting)
        var excelResp = await client.GetAsync($"api/v1/sales/customers/ledger/export/excel?customerId={customer.Id}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        var excelBytes = await excelResp.Content.ReadAsByteArrayAsync();
        using (var ms = new MemoryStream(excelBytes))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheets.First();
            Assert.True(ws.RightToLeft);
            Assert.Equal(15, ws.LastColumnUsed()!.ColumnNumber());
            Assert.Equal("بيانات المستند", ws.Cell(4, 1).GetString());
            Assert.Equal("تفاصيل الصنف", ws.Cell(4, 5).GetString());
            Assert.Equal("الملخص المالي", ws.Cell(4, 12).GetString());
            Assert.Equal("مستحق للعميل", ws.Cell(5, 15).GetString());

            // Data starts at row 6; Debit column is col 12, Credit column is col 13
            var sumDebit = 0m;
            var sumCredit = 0m;
            for (var r = 6; r <= ws.LastRowUsed()!.RowNumber(); r++)
            {
                if (ws.Cell(r, 12).DataType == XLDataType.Number) sumDebit += (decimal)ws.Cell(r, 12).GetDouble();
                if (ws.Cell(r, 13).DataType == XLDataType.Number) sumCredit += (decimal)ws.Cell(r, 13).GetDouble();
            }
            Assert.Equal(4200m, sumDebit);
            Assert.Equal(3000m, sumCredit);
        }

        // 4. PDF Export check
        var pdfResp = await client.GetAsync($"api/v1/sales/customers/ledger/export/pdf?customerId={customer.Id}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal((byte)'%', pdfBytes[0]);
    }
}
