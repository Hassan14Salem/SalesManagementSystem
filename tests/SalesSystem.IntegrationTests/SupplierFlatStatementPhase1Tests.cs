using System.Net;
using System.Net.Http.Json;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using Xunit;
using Xunit.Abstractions;

namespace SalesSystem.IntegrationTests;

public sealed class SupplierFlatStatementPhase1Tests(SalesWebApplicationFactory factory, ITestOutputHelper output)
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
    public async Task SupplierFlatStatement_MultiItemInvoice_ExpensesExcluded_Payment_CashReturn_Pagination_AndLegacyCompat()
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
        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SP1-SUP", "مورد المرحلة 1", "Phase 1 Supplier", "01212345678", null, area!.Id, "Nasr City", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var emptySupplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SP1-EMP", "مورد فارغ", "Empty Supplier", "01212345679", null, area.Id, "Nasr City", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("تصنيف م1", "SP1 Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prodA = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "SP1-A", "صنف أ", "Product A", null, cat!.Id, unit!.Id, 500m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var prodB = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "SP1-B", "صنف ب", "Product B", null, cat.Id, unit.Id, 800m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "SP1-WH", "مخزن م1", "SP1 Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // Seed MainCashTreasury opening balance (10,000) so cash supplier payment & cash purchase succeed
        var obVoucher = await (await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 10000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, null, null, null, null,
            "Seed treasury for SP1", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>();
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{obVoucher!.Id}/approve", new ApproveDocumentRequest(obVoucher.RowVersion)))
            .EnsureSuccessStatusCode();

        // 1. Doc 1: Multi-item Credit Purchase Invoice with freight expense (300 EGP must NOT be added to supplier payable!)
        //    Item A: 2 * 500 - 100 = 900
        //    Item B: 1 * 800       = 800
        //    Subtotal = 1,700, TaxRate = 0 => GrandTotal = 1,700 (NOT 2,000!)
        var pur1 = await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, "SP1 credit invoice with freight",
            [
                new PurchaseInvoiceLineRequest(prodA!.Id, null, unit.Id, 2m, 500m, 100m, null),
                new PurchaseInvoiceLineRequest(prodB!.Id, null, unit.Id, 1m, 800m, 0m, null)
            ],
            [new PurchaseInvoiceExpenseRequest(PurchaseExpenseType.Shipping, "Freight", 300m, true)])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur1!.Id}/approve", new ApproveDocumentRequest(pur1.RowVersion)))
            .EnsureSuccessStatusCode();
        Assert.Equal(1700m, pur1.GrandTotal);
        Assert.Equal(300m, pur1.TotalExpenses);

        // 2. Doc 2: Supplier Payment (500) -> Payable = 1,200
        var pay = await (await client.PostAsJsonAsync("api/v1/purchasing/payments", new CreateSupplierPaymentRequest(
            supplier.Id, pur1.Id, null, today, 500m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury,
            null, null, "SP1 payment")))
            .Content.ReadFromJsonAsync<SupplierPaymentDto>();
        (await client.PostAsJsonAsync($"api/v1/purchasing/payments/{pay!.Id}/approve", new ApproveDocumentRequest(pay.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Doc 3: Cash Purchase Invoice with 14% tax (1 * 1,000 + 140 tax = 1,140 paid)
        var pur2 = await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, today, wh.Id, 0m, 14m, PurchasePaymentType.Cash, 1140m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, "SP1 cash invoice",
            [new PurchaseInvoiceLineRequest(prodA.Id, null, unit.Id, 1m, 1000m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur2!.Id}/approve", new ApproveDocumentRequest(pur2.RowVersion)))
            .EnsureSuccessStatusCode();

        // 4. Doc 4: Purchase Return on Cash Invoice (1 * 1,000 + 140 tax = 1,140) -> RefundReceivable = 1,140, Payable stays 1,200!
        var ret = await (await client.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            pur2.Id, null, today, "SP1 return on cash invoice", null,
            [new PurchaseReturnLineRequest(pur2.Lines[0].Id, 1m, StockStatus.Available, "Damaged", null)])))
            .Content.ReadFromJsonAsync<PurchaseReturnDetailDto>();
        (await client.PostAsJsonAsync($"api/v1/purchasing/returns/{ret!.Id}/approve", new ApproveDocumentRequest(ret.RowVersion)))
            .EnsureSuccessStatusCode();

        // Verify flat statement
        var stResp = await client.GetAsync($"api/v1/purchasing/suppliers/ledger/flat?supplierId={supplier.Id}&pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, stResp.StatusCode);
        var st = (await stResp.Content.ReadFromJsonAsync<SupplierFlatStatementDto>())!;

        Assert.Equal(4, st.TotalDocumentCount);
        Assert.Equal(0m, st.OpeningPayableBalance);
        Assert.Equal(0m, st.OpeningRefundReceivableBalance);
        Assert.Equal(1200m, st.ClosingPayableBalance);
        Assert.Equal(1140m, st.ClosingRefundReceivableBalance);

        // Doc 1: 2 Item rows (zero financial movement) + 1 DocumentTotal (GrandTotal = 1,700, NOT 2,000 with TotalExpenses!)
        var inv1Rows = st.Rows.Where(r => r.DocumentNumber == pur1.InvoiceNumber).ToList();
        Assert.Equal(3, inv1Rows.Count);
        Assert.Equal(StatementRowType.Item, inv1Rows[0].RowType);
        Assert.Equal(StatementRowType.Item, inv1Rows[1].RowType);
        Assert.Equal(StatementRowType.DocumentTotal, inv1Rows[2].RowType);
        Assert.Null(inv1Rows[0].Debit);
        Assert.Null(inv1Rows[0].Credit);
        Assert.Null(inv1Rows[0].BalanceAfter);
        Assert.Equal(1700m, inv1Rows[2].DocumentTotal);
        Assert.Equal(1700m, inv1Rows[2].Credit);
        Assert.Equal(0m, inv1Rows[2].Debit);
        Assert.Equal(1700m, inv1Rows[2].BalanceAfter);

        // Doc 4 (Purchase Return): tax-inclusive item LineTotal = 1,140, LineTaxAmount = 0, DocumentTotal Tax = 140, RefundRec = 1,140
        var retItem = Assert.Single(st.Rows, r => r.DocumentNumber == ret.ReturnNumber && r.RowType == StatementRowType.Item);
        Assert.Equal(1140m, retItem.LineTotal);
        Assert.Equal(0m, retItem.LineTaxAmount);
        var retTotal = Assert.Single(st.Rows, r => r.DocumentNumber == ret.ReturnNumber && r.RowType == StatementRowType.DocumentTotal);
        Assert.Equal(1140m, retTotal.DocumentTotal);
        Assert.Equal(140m, retTotal.DocumentTaxAmount);
        Assert.Equal(1140m, retTotal.Debit);
        Assert.Equal(1200m, retTotal.BalanceAfter);
        Assert.Equal(1140m, retTotal.RefundBalanceAfter);

        // Document-level pagination check (pageSize = 2)
        var page1 = (await client.GetFromJsonAsync<SupplierFlatStatementDto>(
            $"api/v1/purchasing/suppliers/ledger/flat?supplierId={supplier.Id}&pageNumber=1&pageSize=2"))!;
        Assert.Equal(4, page1.TotalDocumentCount);
        Assert.Equal(1200m, page1.ClosingPayableBalance);
        Assert.Equal(1140m, page1.ClosingRefundReceivableBalance);
        // Opening + Doc 1 (2 items + 1 total) + Doc 2 (1 tx) + Closing = 6 rows
        Assert.Equal(6, page1.Rows.Count);

        // Empty statement check
        var emptySt = (await client.GetFromJsonAsync<SupplierFlatStatementDto>(
            $"api/v1/purchasing/suppliers/ledger/flat?supplierId={emptySupplier!.Id}&pageNumber=1&pageSize=20"))!;
        Assert.Equal(0, emptySt.TotalDocumentCount);
        Assert.Equal(2, emptySt.Rows.Count);
        Assert.Equal(StatementRowType.OpeningBalance, emptySt.Rows[0].RowType);
        Assert.Equal(StatementRowType.ClosingBalance, emptySt.Rows[1].RowType);

        // Legacy /ledger compatibility check
        var legacy = await client.GetFromJsonAsync<PagedResult<SupplierTransactionDto>>(
            $"api/v1/purchasing/suppliers/ledger?supplierId={supplier.Id}&pageNumber=1&pageSize=20");
        Assert.NotNull(legacy);
        Assert.Equal(4, legacy!.TotalCount);
    }
}
