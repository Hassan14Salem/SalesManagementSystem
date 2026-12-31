using System.Net;
using System.Net.Http.Json;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Settings;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class InventoryIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record SetupFixtures(
        int MainWarehouseId,
        int SubWarehouseId,
        int ProductId,
        int BaseUnitId,
        int CartonUnitId,
        int ActiveBatchId,
        int ExpiredBatchId);

    private async Task<SetupFixtures> SeedMasterDataAsync(HttpClient admin)
    {
        var cat = await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("مواد غذائية", "Food", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();

        var piece = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var carton = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("كرتونة", "Carton", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prodResp = await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-100", "عصير تفاح", "Apple Juice", null, cat!.Id, piece!.Id, 25m, true,
            [new SaveProductUnitRequest(carton!.Id, 10m, true, true)]));
        prodResp.EnsureSuccessStatusCode();
        var prod = (await prodResp.Content.ReadFromJsonAsync<ProductDetailDto>())!;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var activeBatch = await (await admin.PostAsJsonAsync("api/v1/product-batches", new CreateProductBatchRequest(
            prod.Id, "BATCH-GOOD", today.AddMonths(-1), today.AddDays(15), true)))
            .Content.ReadFromJsonAsync<ProductBatchDto>();
        var expiredBatch = await (await admin.PostAsJsonAsync("api/v1/product-batches", new CreateProductBatchRequest(
            prod.Id, "BATCH-EXP", today.AddMonths(-6), today.AddDays(-5), true)))
            .Content.ReadFromJsonAsync<ProductBatchDto>();

        var mainWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-MAIN", "المستودع الرئيسي", "Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var rep = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-01", "أحمد المندوب", "Ahmed Rep", "0100000001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var subWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-CAR1", "سيارة 1", "Car Warehouse 1", WarehouseType.SubWarehouse, rep!.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        return new SetupFixtures(mainWh!.Id, subWh!.Id, prod.Id, piece.Id, carton.Id, activeBatch!.Id, expiredBatch!.Id);
    }

    [Fact]
    public async Task GoodsReceipt_MainOnly_UnitNormalization_MWAC_Immutability_AndReversal_Works()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);

        // Goods Receipt is blocked for Sub-Warehouses
        var badSubReceipt = await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsReceipt, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.SubWarehouseId, null, null, null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 5m, 10m, StockStatus.Available, null, null, null)]));
        Assert.Equal(HttpStatusCode.BadRequest, badSubReceipt.StatusCode);

        // Receipt 1: 1 Carton (= 10 Base Pieces) @ 10.00/piece
        var grn1Create = await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsReceipt, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, "Initial receipt",
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.CartonUnitId, 1m, 10m, StockStatus.Available, null, null, null)]));
        Assert.Equal(HttpStatusCode.Created, grn1Create.StatusCode);
        var grn1 = (await grn1Create.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        Assert.Equal(10m, grn1.Lines[0].BaseQuantity);

        var grn1Approve = await admin.PostAsJsonAsync($"api/v1/inventory/documents/{grn1.Id}/approve", new ApproveDocumentRequest(grn1.RowVersion));
        Assert.Equal(HttpStatusCode.OK, grn1Approve.StatusCode);
        var grn1Approved = (await grn1Approve.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        Assert.Equal(DocumentStatus.Approved, grn1Approved.Status);

        // Approved document cannot be edited or deleted directly
        var editApproved = await admin.PutAsJsonAsync($"api/v1/inventory/documents/{grn1.Id}", new UpdateInventoryDocumentRequest(
            grn1Approved.DocumentDate, fx.MainWarehouseId, null, null, "Tamper", grn1Approved.RowVersion,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 5m, 10m, StockStatus.Available, null, null, null)]));
        Assert.Equal(HttpStatusCode.BadRequest, editApproved.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"api/v1/inventory/documents/{grn1.Id}")).StatusCode);

        // Master data used in transactions cannot be deleted
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.DeleteAsync($"api/v1/products/{fx.ProductId}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.DeleteAsync($"api/v1/warehouses/{fx.MainWarehouseId}")).StatusCode);

        // Receipt 2: 10 Pieces @ 20.00/piece -> Moving Weighted Average Cost = (10*10 + 10*20) / 20 = 15.00
        var grn2 = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsReceipt, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 10m, 20m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();

        var grn2Approved = await (await admin.PostAsJsonAsync($"api/v1/inventory/documents/{grn2!.Id}/approve", new ApproveDocumentRequest(grn2.RowVersion)))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();

        var balancesAfterGrn2 = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.MainWarehouseId}&productId={fx.ProductId}");
        var bal = Assert.Single(balancesAfterGrn2!.Items);
        Assert.Equal(20m, bal.QuantityOnHand);
        Assert.Equal(15.00m, bal.AverageCost);

        // Cancel & Reverse Receipt 2 -> restores qty = 10 and MWAC = 10.00
        var cancelResp = await admin.PostAsJsonAsync($"api/v1/inventory/documents/{grn2.Id}/cancel", new CancelDocumentRequest(grn2Approved!.RowVersion, "Wrong vendor invoice"));
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
        var cancelled = (await cancelResp.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        Assert.Equal(DocumentStatus.Cancelled, cancelled.Status);

        var balancesAfterCancel = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.MainWarehouseId}&productId={fx.ProductId}");
        var balAfterRev = Assert.Single(balancesAfterCancel!.Items);
        Assert.Equal(10m, balAfterRev.QuantityOnHand);
        Assert.Equal(10.00m, balAfterRev.AverageCost);

        // Ledger has reversal entry
        var ledger = await admin.GetFromJsonAsync<PagedResult<StockTransactionDto>>($"api/v1/inventory/ledger?productId={fx.ProductId}");
        Assert.Contains(ledger!.Items, t => t.IsReversal && t.ReferenceNumber == grn2Approved.DocumentNumber);
    }

    [Fact]
    public async Task Transfers_StatusIsolation_ExpiryPolicy_NegativeStock_AndConcurrency_AreEnforced()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);

        // Receive 10 good batch + 5 expired batch into Main
        var grn = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsReceipt, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, null,
            [
                new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 10m, 12m, StockStatus.Available, null, null, null),
                new InventoryDocumentLineRequest(fx.ProductId, fx.ExpiredBatchId, fx.BaseUnitId, 5m, 12m, StockStatus.Expired, null, null, null)
            ])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/inventory/documents/{grn!.Id}/approve", new ApproveDocumentRequest(grn.RowVersion))).EnsureSuccessStatusCode();

        // Available-for-sale query must exclude Damaged/Expired stock
        var availOnly = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.MainWarehouseId}&availableForSaleOnly=true");
        var onlyAvailRow = Assert.Single(availOnly!.Items);
        Assert.Equal(10m, onlyAvailRow.QuantityOnHand);
        Assert.Equal(StockStatus.Available, onlyAvailRow.StockStatus);

        // Configure System Settings: BlockExpiredSales + AllowNegativeStock=false
        var currentSettings = (await admin.GetFromJsonAsync<SystemSettingsDto>("api/v1/settings"))!;
        (await admin.PutAsJsonAsync("api/v1/settings", new UpdateSystemSettingsRequest(
            currentSettings.CompanyNameAr, currentSettings.CompanyNameEn, null, null, false,
            currentSettings.CompanyAddressAr, currentSettings.CompanyAddressEn, currentSettings.PrimaryPhone, currentSettings.SecondaryPhone,
            currentSettings.Email, currentSettings.Website, currentSettings.TaxRegistrationNumber,
            currentSettings.CurrencyCode, currentSettings.CurrencyNameAr, currentSettings.CurrencyNameEn, currentSettings.CurrencySymbol,
            currentSettings.CurrencyDecimalPlaces, currentSettings.CurrencySymbolPosition,
            currentSettings.FinancialYearMode, currentSettings.FinancialYearStartDate, currentSettings.FinancialYearEndDate,
            currentSettings.IsTaxEnabled, currentSettings.DefaultTaxRate, currentSettings.PricesIncludeTax,
            currentSettings.DefaultLanguage, currentSettings.DateFormat, currentSettings.NumberFormatMode, currentSettings.DocumentOutputLanguage,
            currentSettings.DefaultPageSize, currentSettings.CompactTables, currentSettings.ShowDashboardSummary,
            currentSettings.SalesInvoicePrefix, currentSettings.PurchaseInvoicePrefix, currentSettings.SalesReturnPrefix,
            currentSettings.PurchaseReturnPrefix, currentSettings.InventoryTransferPrefix, currentSettings.ReceiptPrefix,
            currentSettings.PaymentPrefix, currentSettings.DocumentSequenceDigits, currentSettings.IncludeYearInDocumentNumber,
            currentSettings.ShowCompanyLogoOnInvoices, currentSettings.ShowCompanyAddressOnInvoices,
            currentSettings.ShowCompanyPhoneOnInvoices, currentSettings.ShowTaxNumberOnInvoices,
            currentSettings.ShowBatchAndExpiryOnInvoices, currentSettings.InvoicePaperSize,
            currentSettings.InvoiceHeaderTextAr, currentSettings.InvoiceHeaderTextEn,
            currentSettings.InvoiceFooterTextAr, currentSettings.InvoiceFooterTextEn,
            false, currentSettings.EnableMinimumStockAlerts, currentSettings.DefaultMinimumStockThreshold,
            currentSettings.EnableExpiryNotifications, 30, ProductExpiryPolicy.BlockExpiredSales,
            currentSettings.NotifyLowStock, currentSettings.NotifyNearExpiry, currentSettings.NotifyOverdueCustomerBalance,
            currentSettings.NotifyOverdueSupplierPayable, currentSettings.NotifyPendingApprovals,
            currentSettings.NearExpiryReminderDays, currentSettings.OverdueBalanceReminderDays, currentSettings.NotificationRefreshMinutes,
            currentSettings.RowVersion))).EnsureSuccessStatusCode();

        // Transfer 4 active units from Main -> Car Warehouse
        var trnOut = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.WarehouseTransfer, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, fx.SubWarehouseId, "Load rep van", null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 4m, 0m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/inventory/documents/{trnOut!.Id}/approve", new ApproveDocumentRequest(trnOut.RowVersion))).EnsureSuccessStatusCode();

        // Car Warehouse marks 1 unit as Damaged via StockStatusAdjustment
        var adj = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.StockStatusAdjustment, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.SubWarehouseId, null, "Transit damage", null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 1m, 0m, StockStatus.Available, StockStatus.Damaged, "Crushed bottle", null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/inventory/documents/{adj!.Id}/approve", new ApproveDocumentRequest(adj.RowVersion))).EnsureSuccessStatusCode();

        // Sub -> Main return without reason is rejected
        var missingReasonReturn = await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.WarehouseTransfer, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.SubWarehouseId, fx.MainWarehouseId, null, null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 1m, 0m, StockStatus.Damaged, null, null, null)]));
        Assert.Equal(HttpStatusCode.BadRequest, missingReasonReturn.StatusCode);

        // Sub -> Main return of Damaged unit WITH reason succeeds
        var validReturn = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.WarehouseTransfer, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.SubWarehouseId, fx.MainWarehouseId, "Return damaged from car", null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 1m, 0m, StockStatus.Damaged, null, "Broken seal", null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"api/v1/inventory/documents/{validReturn!.Id}/approve", new ApproveDocumentRequest(validReturn.RowVersion))).StatusCode);

        // Concurrency test on Main Warehouse (6 Available units remaining): fire two concurrent Goods Issues of 5 each!
        var issA = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsIssue, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 5m, 0m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();
        var issB = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsIssue, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 5m, 0m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();

        var concurrentTaskA = admin.PostAsJsonAsync($"api/v1/inventory/documents/{issA!.Id}/approve", new ApproveDocumentRequest(issA.RowVersion));
        var concurrentTaskB = admin.PostAsJsonAsync($"api/v1/inventory/documents/{issB!.Id}/approve", new ApproveDocumentRequest(issB.RowVersion));
        var responses = await Task.WhenAll(concurrentTaskA, concurrentTaskB);

        var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(1, okCount);

        // Balance on Main Available must be 1 (6 - 5), never -4
        var finalMain = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.MainWarehouseId}&availableForSaleOnly=true");
        Assert.Equal(1m, Assert.Single(finalMain!.Items).QuantityOnHand);

        // Verify Expiry Report & Exports work
        var expiry = await admin.GetFromJsonAsync<PagedResult<BatchExpiryReportItemDto>>("api/v1/inventory/expiry-report?withinDays=30");
        Assert.NotNull(expiry);
        Assert.Contains(expiry.Items, i => i.BatchNumber == "BATCH-EXP" && i.IsExpired);
        Assert.Contains(expiry.Items, i => i.BatchNumber == "BATCH-GOOD" && !i.IsExpired);

        var excelResp = await admin.GetAsync("api/v1/inventory/ledger/export/excel");
        excelResp.EnsureSuccessStatusCode();
        Assert.True((await excelResp.Content.ReadAsByteArrayAsync()).Length > 100);
    }

    [Fact]
    public async Task ExpiryPolicy_NegativeStockToggle_AndPermissions_AreEnforced()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);

        // Seed 5 units on expired batch (as Available in stock bucket, e.g., before expiry date passed) and 2 units on active batch
        var grn = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsReceipt, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, null,
            [
                new InventoryDocumentLineRequest(fx.ProductId, fx.ExpiredBatchId, fx.BaseUnitId, 5m, 10m, StockStatus.Available, null, null, null),
                new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 2m, 10m, StockStatus.Available, null, null, null)
            ])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/inventory/documents/{grn!.Id}/approve", new ApproveDocumentRequest(grn.RowVersion))).EnsureSuccessStatusCode();

        // Issue of expired batch under BlockExpiredSales is blocked
        var s = (await admin.GetFromJsonAsync<SystemSettingsDto>("api/v1/settings"))!;
        (await admin.PutAsJsonAsync("api/v1/settings", new UpdateSystemSettingsRequest(
            s.CompanyNameAr, s.CompanyNameEn, null, null, false,
            s.CompanyAddressAr, s.CompanyAddressEn, s.PrimaryPhone, s.SecondaryPhone, s.Email, s.Website, s.TaxRegistrationNumber,
            s.CurrencyCode, s.CurrencyNameAr, s.CurrencyNameEn, s.CurrencySymbol, s.CurrencyDecimalPlaces, s.CurrencySymbolPosition,
            s.FinancialYearMode, s.FinancialYearStartDate, s.FinancialYearEndDate, s.IsTaxEnabled, s.DefaultTaxRate, s.PricesIncludeTax,
            s.DefaultLanguage, s.DateFormat, s.NumberFormatMode, s.DocumentOutputLanguage, s.DefaultPageSize, s.CompactTables, s.ShowDashboardSummary,
            s.SalesInvoicePrefix, s.PurchaseInvoicePrefix, s.SalesReturnPrefix, s.PurchaseReturnPrefix, s.InventoryTransferPrefix, s.ReceiptPrefix, s.PaymentPrefix,
            s.DocumentSequenceDigits, s.IncludeYearInDocumentNumber, s.ShowCompanyLogoOnInvoices, s.ShowCompanyAddressOnInvoices,
            s.ShowCompanyPhoneOnInvoices, s.ShowTaxNumberOnInvoices, s.ShowBatchAndExpiryOnInvoices, s.InvoicePaperSize,
            s.InvoiceHeaderTextAr, s.InvoiceHeaderTextEn, s.InvoiceFooterTextAr, s.InvoiceFooterTextEn,
            false, s.EnableMinimumStockAlerts, s.DefaultMinimumStockThreshold, s.EnableExpiryNotifications, 30, ProductExpiryPolicy.BlockExpiredSales,
            s.NotifyLowStock, s.NotifyNearExpiry, s.NotifyOverdueCustomerBalance, s.NotifyOverdueSupplierPayable, s.NotifyPendingApprovals,
            s.NearExpiryReminderDays, s.OverdueBalanceReminderDays, s.NotificationRefreshMinutes, s.RowVersion))).EnsureSuccessStatusCode();

        var expIssue = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsIssue, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ExpiredBatchId, fx.BaseUnitId, 1m, 0m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();

        var blockResp = await admin.PostAsJsonAsync($"api/v1/inventory/documents/{expIssue!.Id}/approve", new ApproveDocumentRequest(expIssue.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, blockResp.StatusCode);

        // User with Inventory.View + Inventory.Create but WITHOUT Inventory.Approve or MainWarehouse access gets 403
        var subOnlyUser = await factory.CreateUserClientAsync(
            "sub_creator", "Pass@12345",
            [Permissions.Inventory.View, Permissions.Inventory.Create],
            [fx.SubWarehouseId]);

        Assert.Equal(HttpStatusCode.Forbidden, (await subOnlyUser.PostAsJsonAsync($"api/v1/inventory/documents/{expIssue.Id}/approve", new ApproveDocumentRequest(expIssue.RowVersion))).StatusCode);

        var forbiddenCreateMain = await subOnlyUser.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsIssue, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 1m, 0m, StockStatus.Available, null, null, null)]));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenCreateMain.StatusCode);

        // Enable AllowNegativeStock = true -> issuing 5 units from 2 available yields -3
        var s2 = (await admin.GetFromJsonAsync<SystemSettingsDto>("api/v1/settings"))!;
        (await admin.PutAsJsonAsync("api/v1/settings", new UpdateSystemSettingsRequest(
            s2.CompanyNameAr, s2.CompanyNameEn, null, null, false,
            s2.CompanyAddressAr, s2.CompanyAddressEn, s2.PrimaryPhone, s2.SecondaryPhone, s2.Email, s2.Website, s2.TaxRegistrationNumber,
            s2.CurrencyCode, s2.CurrencyNameAr, s2.CurrencyNameEn, s2.CurrencySymbol, s2.CurrencyDecimalPlaces, s2.CurrencySymbolPosition,
            s2.FinancialYearMode, s2.FinancialYearStartDate, s2.FinancialYearEndDate, s2.IsTaxEnabled, s2.DefaultTaxRate, s2.PricesIncludeTax,
            s2.DefaultLanguage, s2.DateFormat, s2.NumberFormatMode, s2.DocumentOutputLanguage, s2.DefaultPageSize, s2.CompactTables, s2.ShowDashboardSummary,
            s2.SalesInvoicePrefix, s2.PurchaseInvoicePrefix, s2.SalesReturnPrefix, s2.PurchaseReturnPrefix, s2.InventoryTransferPrefix, s2.ReceiptPrefix, s2.PaymentPrefix,
            s2.DocumentSequenceDigits, s2.IncludeYearInDocumentNumber, s2.ShowCompanyLogoOnInvoices, s2.ShowCompanyAddressOnInvoices,
            s2.ShowCompanyPhoneOnInvoices, s2.ShowTaxNumberOnInvoices, s2.ShowBatchAndExpiryOnInvoices, s2.InvoicePaperSize,
            s2.InvoiceHeaderTextAr, s2.InvoiceHeaderTextEn, s2.InvoiceFooterTextAr, s2.InvoiceFooterTextEn,
            true, s2.EnableMinimumStockAlerts, s2.DefaultMinimumStockThreshold, s2.EnableExpiryNotifications, 30, ProductExpiryPolicy.BlockExpiredSales,
            s2.NotifyLowStock, s2.NotifyNearExpiry, s2.NotifyOverdueCustomerBalance, s2.NotifyOverdueSupplierPayable, s2.NotifyPendingApprovals,
            s2.NearExpiryReminderDays, s2.OverdueBalanceReminderDays, s2.NotificationRefreshMinutes, s2.RowVersion))).EnsureSuccessStatusCode();

        var negIssue = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsIssue, null, DateOnly.FromDateTime(DateTime.UtcNow),
            fx.MainWarehouseId, null, null, null,
            [new InventoryDocumentLineRequest(fx.ProductId, fx.ActiveBatchId, fx.BaseUnitId, 5m, 0m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();

        var negApprove = await admin.PostAsJsonAsync($"api/v1/inventory/documents/{negIssue!.Id}/approve", new ApproveDocumentRequest(negIssue.RowVersion));
        Assert.Equal(HttpStatusCode.OK, negApprove.StatusCode);

        var balances = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.MainWarehouseId}&productId={fx.ProductId}&availableForSaleOnly=true");
        Assert.Contains(balances!.Items, b => b.ProductBatchId == fx.ActiveBatchId && b.QuantityOnHand == -3m);
    }
}
