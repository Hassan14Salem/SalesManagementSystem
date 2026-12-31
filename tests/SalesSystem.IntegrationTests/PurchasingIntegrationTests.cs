using System.Net;
using System.Net.Http.Json;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class PurchasingIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record SetupFixtures(
        int MainWarehouseId,
        int SubWarehouseId,
        int SupplierId,
        int ProductId,
        int BaseUnitId,
        int CartonUnitId,
        int ExpiredBatchId);

    private async Task<SetupFixtures> SeedMasterDataAsync(HttpClient admin)
    {
        var country = await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "مدينة نصر", "Nasr City", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var supplier = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-01", "مورد الأمل", "Al-Amal Trading", "0101234567", null, area!.Id, "Nasr City", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("مواد غذائية", "Food", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();

        var piece = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var carton = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("كرتونة", "Carton", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prod = await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-P01", "زيت نباتي", "Vegetable Oil", null, cat!.Id, piece!.Id, 150m, true,
            [new SaveProductUnitRequest(carton!.Id, 10m, true, true)])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var expBatch = await (await admin.PostAsJsonAsync("api/v1/product-batches", new CreateProductBatchRequest(
            prod!.Id, "BATCH-PEXP", today.AddMonths(-6), today.AddDays(-3), true)))
            .Content.ReadFromJsonAsync<ProductBatchDto>();

        var mainWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-MAIN", "المستودع الرئيسي", "Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var rep = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-P1", "سعيد", "Saeed", "0102223334", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var subWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-SUB", "سيارة 1", "Van 1", WarehouseType.SubWarehouse, rep!.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var openVoucherResp = await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance,
            null,
            today,
            50000m,
            PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury,
            null, null, null, null, null, null, null, null, null,
            "Opening cash balance for purchasing tests",
            null));
        openVoucherResp.EnsureSuccessStatusCode();
        var openVoucher = await openVoucherResp.Content.ReadFromJsonAsync<FinancialVoucherDto>();
        (await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{openVoucher!.Id}/approve", new ApproveDocumentRequest(openVoucher.RowVersion)))
            .EnsureSuccessStatusCode();

        return new SetupFixtures(mainWh!.Id, subWh!.Id, supplier!.Id, prod.Id, piece.Id, carton.Id, expBatch!.Id);
    }

    [Fact]
    public async Task PurchaseInvoice_RejectsSubWarehouse_RequiresMainWarehouseOnly()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);

        var resp = await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, DateOnly.FromDateTime(DateTime.UtcNow), fx.SubWarehouseId,
            0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 5m, 100m, 0m, null)],
            []));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task PurchaseInvoice_LandedCost_Mwac_PartialPayment_SubsequentPayment_AndOverpaymentBlock()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Invoice #1: 10 Pieces @ 100 + 100 Shipping (Inventory Cost) => Landed 110/unit, Tax 0%, Total 1000, Partial Paid 400
        var inv1Resp = await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Partial, 400m,
            PaymentMethod.BankTransfer, PaymentAccountType.BankAccount, "NBE Main", "TR-100", "First batch",
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 10m, 100m, 0m, null)],
            [new PurchaseInvoiceExpenseRequest(PurchaseExpenseType.Shipping, "Freight", 100m, true)]));
        inv1Resp.EnsureSuccessStatusCode();
        var inv1 = (await inv1Resp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        var app1Resp = await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{inv1.Id}/approve", new ApproveDocumentRequest(inv1.RowVersion));
        app1Resp.EnsureSuccessStatusCode();
        var app1 = (await app1Resp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        Assert.Equal(DocumentStatus.Approved, app1.Status);
        Assert.Equal(110m, app1.Lines[0].LandedBaseUnitCost);
        Assert.Equal(600m, app1.RemainingAmount);

        // Supplier balance after partial payment: Payable = 1000 - 400 = 600
        var balPage = await admin.GetFromJsonAsync<PagedResult<SupplierBalanceDto>>("api/v1/purchasing/suppliers/balances?nonZeroOnly=true");
        Assert.Single(balPage!.Items);
        Assert.Equal(600m, balPage.Items[0].PayableBalance);

        // Auto payment created and approved
        var payPage = await admin.GetFromJsonAsync<PagedResult<SupplierPaymentDto>>($"api/v1/purchasing/payments?purchaseInvoiceId={inv1.Id}");
        Assert.Single(payPage!.Items);
        Assert.True(payPage.Items[0].IsAutoGeneratedFromInvoice);
        Assert.Equal(400m, payPage.Items[0].Amount);

        // 2. Invoice #2: 1 Carton (=10 base) @ 1300 (=130/base), no expenses => MWAC moves (10*110 + 10*130)/20 = 120
        var inv2 = await (await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.CartonUnitId, 1m, 1300m, 0m, null)],
            []))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        await (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{inv2!.Id}/approve", new ApproveDocumentRequest(inv2.RowVersion)))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();

        var stockBal = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.MainWarehouseId}&productId={fx.ProductId}");
        Assert.Equal(20m, stockBal!.Items[0].QuantityOnHand);
        Assert.Equal(120m, stockBal.Items[0].AverageCost);

        // 3. Overpayment against inv1 remaining (600) must be rejected
        var overResp = await admin.PostAsJsonAsync("api/v1/purchasing/payments", new CreateSupplierPaymentRequest(
            fx.SupplierId, inv1.Id, null, today, 700m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null));
        Assert.Equal(HttpStatusCode.BadRequest, overResp.StatusCode);

        // 4. Subsequent settlement payment of 600 against inv1
        var laterPay = await (await admin.PostAsJsonAsync("api/v1/purchasing/payments", new CreateSupplierPaymentRequest(
            fx.SupplierId, inv1.Id, null, today, 600m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "CASH-2", "Clear remaining")))
            .Content.ReadFromJsonAsync<SupplierPaymentDto>();
        var appLater = await (await admin.PostAsJsonAsync($"api/v1/purchasing/payments/{laterPay!.Id}/approve", new ApproveDocumentRequest(laterPay.RowVersion)))
            .Content.ReadFromJsonAsync<SupplierPaymentDto>();
        Assert.Equal(DocumentStatus.Approved, appLater!.Status);

        var inv1After = await admin.GetFromJsonAsync<PurchaseInvoiceDetailDto>($"api/v1/purchasing/invoices/{inv1.Id}");
        Assert.Equal(1000m, inv1After!.PaidAmount);
        Assert.Equal(0m, inv1After.RemainingAmount);
    }

    [Fact]
    public async Task PurchaseReturn_MultipleReturns_CashRefundReceivable_AndReversal()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Cash invoice: 5 expired batch pieces @ 100 = 500, Paid 500, Remaining 0
        var invCreateResp = await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Cash, 500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, fx.ExpiredBatchId, fx.BaseUnitId, 5m, 100m, 0m, null)],
            []));
        invCreateResp.EnsureSuccessStatusCode();
        var inv = (await invCreateResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        var invApproveResp = await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{inv.Id}/approve", new ApproveDocumentRequest(inv.RowVersion));
        invApproveResp.EnsureSuccessStatusCode();
        inv = (await invApproveResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        // Mark 2 pieces as Expired in Main Warehouse via StockStatusAdjustment before returning Expired stock
        var adjCreateResp = await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.StockStatusAdjustment, null, today, fx.MainWarehouseId, null, "Expired upon inspection", null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ExpiredBatchId, fx.BaseUnitId, 2m, 0m, StockStatus.Available, StockStatus.Expired, "Expired", null)]));
        adjCreateResp.EnsureSuccessStatusCode();
        var adj = (await adjCreateResp.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        var adjApproveResp = await admin.PostAsJsonAsync($"api/v1/inventory/documents/{adj.Id}/approve", new ApproveDocumentRequest(adj.RowVersion));
        adjApproveResp.EnsureSuccessStatusCode();
        adj = (await adjApproveResp.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;

        var invLineId = inv.Lines[0].Id;

        // First return: 2 expired pieces -> succeeds even though batch is expired! Creates RefundReceivable = 200
        var retCreateResp = await admin.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            inv.Id, null, today, "Expired batch returned", null,
            [new PurchaseReturnLineRequest(invLineId, 2m, StockStatus.Expired, "Expired upon inspection", null)]));
        retCreateResp.EnsureSuccessStatusCode();
        var ret1 = (await retCreateResp.Content.ReadFromJsonAsync<PurchaseReturnDetailDto>())!;

        var retApproveResp = await admin.PostAsJsonAsync($"api/v1/purchasing/returns/{ret1.Id}/approve", new ApproveDocumentRequest(ret1.RowVersion));
        retApproveResp.EnsureSuccessStatusCode();
        ret1 = (await retApproveResp.Content.ReadFromJsonAsync<PurchaseReturnDetailDto>())!;

        Assert.Equal(200m, ret1!.TotalReturnAmount);
        Assert.Equal(0m, ret1.PayableDeductionAmount);
        Assert.Equal(200m, ret1.RefundReceivableAmount);

        // Cannot cancel invoice while active return exists
        var cancelBlockedResp = await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{inv.Id}/cancel", new CancelDocumentRequest(inv.RowVersion, "Attempt"));
        Assert.Equal(HttpStatusCode.BadRequest, cancelBlockedResp.StatusCode);

        // Exceeding remaining returnable quantity (3 left, requesting 4) fails
        var exceedResp = await admin.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            inv.Id, null, today, "Too much", null,
            [new PurchaseReturnLineRequest(invLineId, 4m, StockStatus.Available, null, null)]));
        Assert.Equal(HttpStatusCode.BadRequest, exceedResp.StatusCode);

        // Supplier deletion must be blocked while purchase records exist
        var supDelResp = await admin.DeleteAsync($"api/v1/suppliers/{fx.SupplierId}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, supDelResp.StatusCode);

        // Reverse purchase return -> restores Expired stock to 2 and clears RefundReceivable to 0
        var revRetResp = await admin.PostAsJsonAsync($"api/v1/purchasing/returns/{ret1.Id}/cancel", new CancelDocumentRequest(ret1.RowVersion, "Mistake"));
        revRetResp.EnsureSuccessStatusCode();

        // Reverse status adjustment so all 5 units are back in Available stock before voiding the invoice
        var revAdjResp = await admin.PostAsJsonAsync($"api/v1/inventory/documents/{adj.Id}/cancel", new CancelDocumentRequest(adj.RowVersion, "Undo status split"));
        revAdjResp.EnsureSuccessStatusCode();

        // Now invoice cancellation succeeds cleanly and reverses stock + auto-payment + ledger
        var invLatest = await admin.GetFromJsonAsync<PurchaseInvoiceDetailDto>($"api/v1/purchasing/invoices/{inv.Id}");
        var revInvResp = await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{inv.Id}/cancel", new CancelDocumentRequest(invLatest!.RowVersion, "Voided"));
        revInvResp.EnsureSuccessStatusCode();
        var cancelledInv = (await revInvResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        Assert.Equal(DocumentStatus.Cancelled, cancelledInv.Status);

        var balAfter = await admin.GetFromJsonAsync<PagedResult<SupplierBalanceDto>>("api/v1/purchasing/suppliers/balances?nonZeroOnly=true");
        Assert.Empty(balAfter!.Items);

        // Exports work cleanly
        var excelResp = await admin.GetAsync("api/v1/purchasing/invoices/export/excel?lang=ar");
        excelResp.EnsureSuccessStatusCode();
        var pdfResp = await admin.GetAsync("api/v1/purchasing/suppliers/ledger/export/pdf?lang=ar");
        pdfResp.EnsureSuccessStatusCode();
    }
}
