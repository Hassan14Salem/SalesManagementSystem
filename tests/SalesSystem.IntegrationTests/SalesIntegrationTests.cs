using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using SalesSystem.Contracts.Settings;
using SalesSystem.Infrastructure.Persistence;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class SalesIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record SetupFixtures(
        int MainWarehouseId,
        int SubWarehouseId,
        int RepId,
        int LimitedCustomerId,
        int UnlimitedCustomerId,
        int SupplierId,
        int ProductId,
        int ExpiredProductId,
        int ExpiredBatchId,
        int BaseUnitId,
        int CartonUnitId);

    private async Task<SetupFixtures> SeedMasterDataAsync(HttpClient admin)
    {
        var country = await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-S1", "مندوب مبيعات تجريبي", "Sales Rep S1", "0101112223", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var limitedCustomer = await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-LIM", "شركة النور", "Nour Trading", "0101000200", null, area!.Id, "Maadi", 500m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var unlimitedCustomer = await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-UNL", "سلسلة السلام", "Salam Stores", "0101000300", null, area.Id, "Maadi", 0m, true, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-S1", "مورد التوريد", "Supply Partner", "0102000300", null, area.Id, "Maadi", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("مشروبات", "Beverages", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var piece = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var carton = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("كرتونة", "Carton", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prod = await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-S01", "عصير تفاح", "Apple Juice", null, cat!.Id, piece!.Id, 200m, true,
            [new SaveProductUnitRequest(carton!.Id, 10m, true, true)])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var expProd = await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-SEXP", "لبن معلب", "Packaged Milk", null, cat.Id, piece.Id, 50m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var expBatch = await (await admin.PostAsJsonAsync("api/v1/product-batches", new CreateProductBatchRequest(
            expProd!.Id, "BATCH-SEXP", today.AddMonths(-6), today.AddDays(-2), true)))
            .Content.ReadFromJsonAsync<ProductBatchDto>();

        var mainWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-SMAIN", "المستودع الرئيسي", "Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var subWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-SSUB", "سيارة أحمد", "Ahmed Van", WarehouseType.SubWarehouse, rep!.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        return new SetupFixtures(
            mainWh!.Id, subWh!.Id, rep.Id,
            limitedCustomer!.Id, unlimitedCustomer!.Id, supplier!.Id,
            prod!.Id, expProd.Id, expBatch!.Id,
            piece.Id, carton.Id);
    }

    private static async Task PurchaseAndApproveAsync(
        HttpClient admin, int supplierId, int mainWarehouseId, int productId, int? batchId, int unitId, decimal qty, decimal unitPrice)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var inv = await (await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplierId, null, today, mainWarehouseId,
            0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(productId, batchId, unitId, qty, unitPrice, 0m, null)],
            []))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();

        var appResp = await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{inv!.Id}/approve", new ApproveDocumentRequest(inv.RowVersion));
        appResp.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task InvoiceDefaults_AndIndependentRepAndWarehouseSelection_WorkProperly()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Seed 5 units in MainWarehouse so we can sell from Main even when Rep is selected
        await PurchaseAndApproveAsync(admin, fx.SupplierId, fx.MainWarehouseId, fx.ProductId, null, fx.BaseUnitId, 5m, 100m);

        var withoutRep = await admin.GetFromJsonAsync<SalesInvoiceDefaultsDto>("api/v1/sales/invoices/defaults");
        Assert.Equal(fx.MainWarehouseId, withoutRep!.DefaultWarehouseId);

        var withRep = await admin.GetFromJsonAsync<SalesInvoiceDefaultsDto>($"api/v1/sales/invoices/defaults?salesRepresentativeId={fx.RepId}");
        Assert.Equal(fx.SubWarehouseId, withRep!.DefaultWarehouseId);

        // Select Rep BUT sell from MainWarehouse explicitly (independent fields)
        var createResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.UnlimitedCustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Cash, 400m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, "Sell from Main with Rep",
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 2m, 200m, DiscountType.FixedAmount, 0m, null)],
            []));
        createResp.EnsureSuccessStatusCode();
        var created = (await createResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        Assert.Equal(fx.RepId, created.SalesRepresentativeId);
        Assert.Equal(fx.MainWarehouseId, created.WarehouseId);

        // Creating an invoice without a representative is rejected (400 BadRequest)
        var noRepSubResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.UnlimitedCustomerId, null, fx.SubWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 1m, 200m, DiscountType.FixedAmount, 0m, null)],
            []));
        Assert.Equal(HttpStatusCode.BadRequest, noRepSubResp.StatusCode);

        // With an active representative + SubWarehouse is valid
        var repSubResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.UnlimitedCustomerId, fx.RepId, fx.SubWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 1m, 200m, DiscountType.FixedAmount, 0m, null)],
            []));
        repSubResp.EnsureSuccessStatusCode();
        var repSub = (await repSubResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        Assert.Equal(fx.RepId, repSub.SalesRepresentativeId);
        Assert.Equal(fx.SubWarehouseId, repSub.WarehouseId);
    }

    [Fact]
    public async Task SellingPriceOverride_PreservedHistoricallyWhenProductPriceChanges()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await PurchaseAndApproveAsync(admin, fx.SupplierId, fx.MainWarehouseId, fx.ProductId, null, fx.BaseUnitId, 10m, 100m);

        var prodBefore = (await admin.GetFromJsonAsync<ProductDetailDto>($"api/v1/products/{fx.ProductId}"))!;
        Assert.Equal(200m, prodBefore.DefaultSellingPrice);

        // Create invoice with custom selling price 175
        var inv = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.UnlimitedCustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Cash, 350m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 2m, 175m, DiscountType.FixedAmount, 0m, null)],
            []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();

        var appResp = await admin.PostAsJsonAsync($"api/v1/sales/invoices/{inv!.Id}/approve", new ApproveDocumentRequest(inv.RowVersion));
        appResp.EnsureSuccessStatusCode();

        // Product default price did not mutate
        var prodStill = (await admin.GetFromJsonAsync<ProductDetailDto>($"api/v1/products/{fx.ProductId}"))!;
        Assert.Equal(200m, prodStill.DefaultSellingPrice);

        // Update product default selling price to 260
        var catId = prodStill.CategoryId;
        var updResp = await admin.PutAsJsonAsync($"api/v1/products/{fx.ProductId}", new UpdateProductRequest(
            prodStill.Code, prodStill.NameAr, prodStill.NameEn, prodStill.Description,
            catId, fx.BaseUnitId, 260m, true, prodStill.RowVersion,
            [new SaveProductUnitRequest(fx.CartonUnitId, 10m, true, true)]));
        updResp.EnsureSuccessStatusCode();

        // Historical invoice keeps 175 price and 150 profit
        var invAfter = (await admin.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{inv.Id}"))!;
        Assert.Equal(175m, invAfter.Lines[0].UnitPrice);
        Assert.Equal(350m, invAfter.GrandTotal);
        Assert.Equal(150m, invAfter.NetHistoricalProfit);
    }

    [Fact]
    public async Task CustomerCreditLimit_EnforcedOnSaveAndApprove_AndTracksRemainingCredit()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await PurchaseAndApproveAsync(admin, fx.SupplierId, fx.MainWarehouseId, fx.ProductId, null, fx.BaseUnitId, 20m, 100m);

        var initialCredit = (await admin.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.LimitedCustomerId}/credit-status"))!;
        Assert.Equal(500m, initialCredit.RemainingAvailableCredit);

        // Partial invoice: GrandTotal 800, Paid 350 => Remaining 450 <= 500 limit -> allowed
        var partialResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.LimitedCustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Partial, 350m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 4m, 200m, DiscountType.FixedAmount, 0m, null)],
            []));
        partialResp.EnsureSuccessStatusCode();
        var partialInv = (await partialResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{partialInv.Id}/approve", new ApproveDocumentRequest(partialInv.RowVersion)))
            .EnsureSuccessStatusCode();

        var afterPartial = (await admin.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.LimitedCustomerId}/credit-status"))!;
        Assert.Equal(450m, afterPartial.ReceivableBalance);
        Assert.Equal(50m, afterPartial.RemainingAvailableCredit);

        // New Credit invoice for 100 exceeds remaining 50 -> 400 BadRequest
        var overCreditResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.LimitedCustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 1m, 100m, DiscountType.FixedAmount, 0m, null)],
            []));
        Assert.Equal(HttpStatusCode.BadRequest, overCreditResp.StatusCode);

        // Increase credit limit to 1000 -> Credit invoice 100 succeeds
        var cust = (await admin.GetFromJsonAsync<CustomerDto>($"api/v1/customers/{fx.LimitedCustomerId}"))!;
        (await admin.PutAsJsonAsync($"api/v1/customers/{cust.Id}", new UpdateCustomerRequest(
            cust.Code, cust.NameAr, cust.NameEn, cust.Phone, cust.Email, cust.AreaId, cust.DetailedAddress, 1000m, false, cust.SalesRepresentativeId!.Value, true, cust.RowVersion)))
            .EnsureSuccessStatusCode();

        var nowAllowed = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.LimitedCustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 1m, 100m, DiscountType.FixedAmount, 0m, null)],
            []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{nowAllowed!.Id}/approve", new ApproveDocumentRequest(nowAllowed.RowVersion)))
            .EnsureSuccessStatusCode();

        var afterIncrease = (await admin.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.LimitedCustomerId}/credit-status"))!;
        Assert.Equal(550m, afterIncrease.ReceivableBalance);
        Assert.Equal(450m, afterIncrease.RemainingAvailableCredit);
    }

    [Fact]
    public async Task MwacCogs_ExpiryBlock_Discounts_InternalExpenses_AndHistoricalProfit()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Enable BlockExpiredSales + AllowNegativeStock = false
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

        // Purchase 10 @ 100 and 10 @ 120 => MWAC = 110
        await PurchaseAndApproveAsync(admin, fx.SupplierId, fx.MainWarehouseId, fx.ProductId, null, fx.BaseUnitId, 10m, 100m);
        await PurchaseAndApproveAsync(admin, fx.SupplierId, fx.MainWarehouseId, fx.ProductId, null, fx.BaseUnitId, 10m, 120m);

        // Purchase expired batch on ExpiredProductId -> selling it must be blocked by BlockExpiredSales
        await PurchaseAndApproveAsync(admin, fx.SupplierId, fx.MainWarehouseId, fx.ExpiredProductId, fx.ExpiredBatchId, fx.BaseUnitId, 5m, 30m);
        var expSale = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.UnlimitedCustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ExpiredProductId, fx.ExpiredBatchId, fx.BaseUnitId, 2m, 50m, DiscountType.FixedAmount, 0m, null)],
            []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        var expApproveResp = await admin.PostAsJsonAsync($"api/v1/sales/invoices/{expSale!.Id}/approve", new ApproveDocumentRequest(expSale.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, expApproveResp.StatusCode);

        // Sale: 10 units @ 200, Line Discount 10% (-> 1800), Header Discount Fixed 100 (-> NetGoodsTotal 1700),
        // Tax 10% (-> 170), GrandTotal 1870, Delivery Expense 70 (internal, NOT in GrandTotal)
        var inv = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.UnlimitedCustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 100m, 10m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 10m, 200m, DiscountType.Percentage, 10m, null)],
            [new SalesInvoiceExpenseRequest(SalesExpenseType.Delivery, "Van delivery", 70m)])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();

        var appResp = await admin.PostAsJsonAsync($"api/v1/sales/invoices/{inv!.Id}/approve", new ApproveDocumentRequest(inv.RowVersion));
        appResp.EnsureSuccessStatusCode();
        var app = (await appResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        Assert.Equal(1800m, app.GoodsSubtotal);
        Assert.Equal(100m, app.HeaderDiscountAmount);
        Assert.Equal(1700m, app.NetGoodsTotal);
        Assert.Equal(70m, app.TotalSellingExpenses);
        Assert.Equal(170m, app.TaxAmount);
        Assert.Equal(1870m, app.GrandTotal);
        Assert.Equal(110m, app.Lines[0].UnitCostAtSale);
        Assert.Equal(1100m, app.TotalCostOfGoodsSold);
        // NetHistoricalProfit = 1700 - 1100 - 70 = 530
        Assert.Equal(530m, app.NetHistoricalProfit);

        var stockBal = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.MainWarehouseId}&productId={fx.ProductId}");
        Assert.Equal(10m, stockBal!.Items[0].QuantityOnHand);
    }

    [Fact]
    public async Task SalesReturns_DefaultWarehouse_CashRefundPayable_Reversal_AndMasterDataGuard()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Seed 10 @ 100 in Main, transfer 6 to Rep Van (SubWarehouse)
        await PurchaseAndApproveAsync(admin, fx.SupplierId, fx.MainWarehouseId, fx.ProductId, null, fx.BaseUnitId, 10m, 100m);
        var trn = await (await admin.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.WarehouseTransfer, null, today, fx.MainWarehouseId, fx.SubWarehouseId, "Load rep van", null,
            [new InventoryDocumentLineRequest(fx.ProductId, null, fx.BaseUnitId, 6m, 0m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/inventory/documents/{trn!.Id}/approve", new ApproveDocumentRequest(trn.RowVersion)))
            .EnsureSuccessStatusCode();

        // Sell 4 from Rep Van @ 200 Cash (GrandTotal = 800, Paid = 800, COGS = 400, Profit = 400)
        var cashInv = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.LimitedCustomerId, fx.RepId, fx.SubWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Cash, 800m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 4m, 200m, DiscountType.FixedAmount, 0m, null)],
            []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        cashInv = await (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{cashInv!.Id}/approve", new ApproveDocumentRequest(cashInv.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();

        // 1. Return 2 units omitting ReturnWarehouseId -> defaults to invoice source SubWarehouse; StockStatus = Damaged; RefundPayable = 400
        var ret1 = await (await admin.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            cashInv!.Id, null, null, today, "Damaged in transit", null,
            [new SalesReturnLineRequest(cashInv.Lines[0].Id, 2m, StockStatus.Damaged, "Crushed", null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>();
        Assert.Equal(fx.SubWarehouseId, ret1!.WarehouseId);

        ret1 = await (await admin.PostAsJsonAsync($"api/v1/sales/returns/{ret1.Id}/approve", new ApproveDocumentRequest(ret1.RowVersion)))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>();
        Assert.Equal(400m, ret1!.TotalReturnAmount);
        Assert.Equal(0m, ret1.ReceivableDeductionAmount);
        Assert.Equal(400m, ret1.RefundPayableAmount);
        Assert.Equal(200m, ret1.ReturnedCostOfGoodsSold);

        var creditAfterRet1 = (await admin.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.LimitedCustomerId}/credit-status"))!;
        Assert.Equal(0m, creditAfterRet1.ReceivableBalance);
        Assert.Equal(400m, creditAfterRet1.RefundPayableBalance);

        var cashInvAfterRet1 = (await admin.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{cashInv.Id}"))!;
        Assert.Equal(200m, cashInvAfterRet1.NetHistoricalProfit);
        Assert.Equal(2m, cashInvAfterRet1.Lines[0].RemainingReturnableBaseQuantity);

        // 2. Exceeding remaining returnable qty (3 > 2) must fail
        var overRetResp = await admin.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            cashInv.Id, null, null, today, "Over", null,
            [new SalesReturnLineRequest(cashInv.Lines[0].Id, 3m, StockStatus.Available, null, null)]));
        Assert.Equal(HttpStatusCode.BadRequest, overRetResp.StatusCode);

        // 3. Cannot cancel invoice while active return exists
        var blockedCancelInv = await admin.PostAsJsonAsync($"api/v1/sales/invoices/{cashInv.Id}/cancel",
            new CancelDocumentRequest(cashInvAfterRet1.RowVersion, "Cancel attempt"));
        Assert.Equal(HttpStatusCode.BadRequest, blockedCancelInv.StatusCode);

        // 4. Cancel return -> RefundPayable reverts to 0, Profit restores to 400, SubWarehouse Damaged stock reverts to 0
        var retCancelResp = await admin.PostAsJsonAsync($"api/v1/sales/returns/{ret1.Id}/cancel",
            new CancelDocumentRequest(ret1.RowVersion, "Wrong return entry"));
        retCancelResp.EnsureSuccessStatusCode();

        var creditAfterRetCancel = (await admin.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.LimitedCustomerId}/credit-status"))!;
        Assert.Equal(0m, creditAfterRetCancel.RefundPayableBalance);

        // 5. Now cancel the cash invoice -> reverses payment & receivable, restores 4 Available back to SubWarehouse (total 6)
        var invLatest = (await admin.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{cashInv.Id}"))!;
        Assert.Equal(400m, invLatest.NetHistoricalProfit);
        (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{cashInv.Id}/cancel",
            new CancelDocumentRequest(invLatest.RowVersion, "Order voided"))).EnsureSuccessStatusCode();

        var subAvail = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.SubWarehouseId}&productId={fx.ProductId}&stockStatus=1");
        Assert.Equal(6m, subAvail!.Items[0].QuantityOnHand);

        // 6. Customer with Sales history cannot be deleted (422 UnprocessableEntity)
        var delCustResp = await admin.DeleteAsync($"api/v1/customers/{fx.LimitedCustomerId}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, delCustResp.StatusCode);

        // 7. Export endpoints return valid non-empty Excel/PDF files
        var invExcel = await admin.GetAsync("api/v1/sales/invoices/export/excel?lang=en");
        Assert.Equal(HttpStatusCode.OK, invExcel.StatusCode);
        Assert.NotEmpty(await invExcel.Content.ReadAsByteArrayAsync());

        var invPdf = await admin.GetAsync("api/v1/sales/invoices/export/pdf?lang=ar");
        Assert.Equal(HttpStatusCode.OK, invPdf.StatusCode);
        Assert.NotEmpty(await invPdf.Content.ReadAsByteArrayAsync());

        var retExcel = await admin.GetAsync("api/v1/sales/returns/export/excel?lang=en");
        Assert.Equal(HttpStatusCode.OK, retExcel.StatusCode);
        Assert.NotEmpty(await retExcel.Content.ReadAsByteArrayAsync());

        var ledgerPdf = await admin.GetAsync($"api/v1/sales/customers/ledger/export/pdf?customerId={fx.LimitedCustomerId}&lang=en");
        Assert.Equal(HttpStatusCode.OK, ledgerPdf.StatusCode);
        Assert.NotEmpty(await ledgerPdf.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task MandatorySalesRepresentative_CreateAndUpdateValidation_RejectsMissingInvalidAndInactiveReps()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var inactiveRep = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-INACT", "مندوب غير نشط", "Inactive Rep", "0109998881", null, false)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var activeRep2 = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-ACT2", "مندوب نشط 2", "Active Rep 2", "0109998882", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        CreateSalesInvoiceRequest BuildCreate(int? repId) => new(
            fx.UnlimitedCustomerId, repId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 1m, 200m, DiscountType.FixedAmount, 0m, null)],
            []);

        // 1. Missing (null) representative -> 400
        var nullResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", BuildCreate(null));
        Assert.Equal(HttpStatusCode.BadRequest, nullResp.StatusCode);
        var nullBody = await nullResp.Content.ReadAsStringAsync();
        Assert.Contains("SalesRepresentativeId", nullBody, StringComparison.OrdinalIgnoreCase);

        // 2. Zero representative -> 400
        var zeroResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", BuildCreate(0));
        Assert.Equal(HttpStatusCode.BadRequest, zeroResp.StatusCode);

        // 3. Non-existent representative -> 400
        var nonexistentResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", BuildCreate(999999));
        Assert.Equal(HttpStatusCode.BadRequest, nonexistentResp.StatusCode);
        Assert.Contains("InvalidRepresentative", await nonexistentResp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        // 4. Inactive representative -> 400
        var inactiveResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", BuildCreate(inactiveRep!.Id));
        Assert.Equal(HttpStatusCode.BadRequest, inactiveResp.StatusCode);
        Assert.Contains("InvalidRepresentative", await inactiveResp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        // Nothing invalid persisted
        var listAfterInvalid = await admin.GetFromJsonAsync<PagedResult<SalesInvoiceDto>>("api/v1/sales/invoices");
        Assert.Equal(0, listAfterInvalid!.TotalCount);

        // 5. Valid active representative -> 201 Created
        var createdResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", BuildCreate(fx.RepId));
        Assert.Equal(HttpStatusCode.Created, createdResp.StatusCode);
        var created = (await createdResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        Assert.Equal(fx.RepId, created.SalesRepresentativeId);

        UpdateSalesInvoiceRequest BuildUpdate(int? repId, byte[] rowVersion) => new(
            created.CustomerId, repId, created.WarehouseId, created.InvoiceDate,
            created.HeaderDiscountType, created.HeaderDiscountValue, null,
            created.PaymentType, created.PaidAmount, created.PaymentMethod, created.PaymentAccountType,
            created.BankAccountName, created.PaymentReference, created.Notes, rowVersion,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 1m, 200m, DiscountType.FixedAmount, 0m, null)],
            []);

        // 6. Editing draft cannot remove representative (null / 0)
        var editNullResp = await admin.PutAsJsonAsync($"api/v1/sales/invoices/{created.Id}", BuildUpdate(null, created.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, editNullResp.StatusCode);

        // 7. Editing draft cannot assign inactive or invalid representative
        var editInactiveResp = await admin.PutAsJsonAsync($"api/v1/sales/invoices/{created.Id}", BuildUpdate(inactiveRep.Id, created.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, editInactiveResp.StatusCode);

        // 8. Editing draft to another active representative succeeds
        var editValidResp = await admin.PutAsJsonAsync($"api/v1/sales/invoices/{created.Id}", BuildUpdate(activeRep2!.Id, created.RowVersion));
        Assert.Equal(HttpStatusCode.OK, editValidResp.StatusCode);
        var updated = (await editValidResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        Assert.Equal(activeRep2.Id, updated.SalesRepresentativeId);
    }

    [Fact]
    public async Task MandatorySalesRepresentative_ApproveLegacyDraftWithoutRepresentative_FailsUntilAssigned()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await PurchaseAndApproveAsync(admin, fx.SupplierId, fx.MainWarehouseId, fx.ProductId, null, fx.BaseUnitId, 5m, 100m);

        // Create a draft first via API, then clear SalesRepresentativeId directly to simulate a pre-enforcement legacy draft
        var createResp = await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.UnlimitedCustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 2m, 200m, DiscountType.FixedAmount, 0m, null)],
            []));
        createResp.EnsureSuccessStatusCode();
        var draft = (await createResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.SalesInvoices.FirstAsync(x => x.Id == draft.Id);
            entity.SalesRepresentativeId = null;
            await db.SaveChangesAsync();
        }

        var legacyDraft = (await admin.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{draft.Id}"))!;
        Assert.Null(legacyDraft.SalesRepresentativeId);

        // Approving a legacy draft without a representative must fail
        var approveFailResp = await admin.PostAsJsonAsync($"api/v1/sales/invoices/{draft.Id}/approve",
            new ApproveDocumentRequest(legacyDraft.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, approveFailResp.StatusCode);
        var approveFailBody = await approveFailResp.Content.ReadAsStringAsync();
        Assert.Contains("RepresentativeRequired", approveFailBody, StringComparison.OrdinalIgnoreCase);

        // Remains Draft and stock is untouched
        var stillDraft = (await admin.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{draft.Id}"))!;
        Assert.Equal(DocumentStatus.Draft, stillDraft.Status);
        var stockBal = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={fx.MainWarehouseId}&productId={fx.ProductId}");
        Assert.Equal(5m, stockBal!.Items[0].QuantityOnHand);

        // Assign an active representative, then approve succeeds
        var assignResp = await admin.PutAsJsonAsync($"api/v1/sales/invoices/{draft.Id}", new UpdateSalesInvoiceRequest(
            stillDraft.CustomerId, fx.RepId, stillDraft.WarehouseId, stillDraft.InvoiceDate,
            stillDraft.HeaderDiscountType, stillDraft.HeaderDiscountValue, null,
            stillDraft.PaymentType, stillDraft.PaidAmount, stillDraft.PaymentMethod, stillDraft.PaymentAccountType,
            stillDraft.BankAccountName, stillDraft.PaymentReference, stillDraft.Notes, stillDraft.RowVersion,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 2m, 200m, DiscountType.FixedAmount, 0m, null)],
            []));
        assignResp.EnsureSuccessStatusCode();
        var assigned = (await assignResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        var approveOkResp = await admin.PostAsJsonAsync($"api/v1/sales/invoices/{draft.Id}/approve",
            new ApproveDocumentRequest(assigned.RowVersion));
        approveOkResp.EnsureSuccessStatusCode();
        var approved = (await approveOkResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        Assert.Equal(DocumentStatus.Approved, approved.Status);
        Assert.Equal(fx.RepId, approved.SalesRepresentativeId);
    }
}
