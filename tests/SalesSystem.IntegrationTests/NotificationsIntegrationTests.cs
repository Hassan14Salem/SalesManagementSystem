using System.Net;
using System.Net.Http.Json;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Notifications;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class NotificationsIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Notifications_AnonymousRequest_Returns401Unauthorized()
    {
        var anonymousClient = factory.CreateClient();

        var getResp = await anonymousClient.GetAsync("api/v1/notifications");
        Assert.Equal(HttpStatusCode.Unauthorized, getResp.StatusCode);

        var summaryResp = await anonymousClient.GetAsync("api/v1/notifications/summary");
        Assert.Equal(HttpStatusCode.Unauthorized, summaryResp.StatusCode);

        var readResp = await anonymousClient.PostAsync("api/v1/notifications/1/read", null);
        Assert.Equal(HttpStatusCode.Unauthorized, readResp.StatusCode);

        var readAllResp = await anonymousClient.PostAsync("api/v1/notifications/read-all", null);
        Assert.Equal(HttpStatusCode.Unauthorized, readAllResp.StatusCode);
    }

    [Fact]
    public async Task Notifications_InvalidFilter_ReturnsBadRequest()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var badPage = await client.GetAsync("api/v1/notifications?pageNumber=0");
        Assert.Equal(HttpStatusCode.BadRequest, badPage.StatusCode);

        var badSize = await client.GetAsync("api/v1/notifications?pageSize=150");
        Assert.Equal(HttpStatusCode.BadRequest, badSize.StatusCode);
    }

    [Fact]
    public async Task Notifications_Settings_GetAndUpdate_Succeeds()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Get Settings
        var getResp = await client.GetAsync("api/v1/notifications/settings");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var settings = await getResp.Content.ReadFromJsonAsync<NotificationSettingsDto>();
        Assert.NotNull(settings);

        // 2. Update Settings
        var updateRequest = new UpdateNotificationSettingsRequest(
            EnableInventoryNotifications: true,
            EnableCustomerFinancialNotifications: true,
            EnableSupplierFinancialNotifications: true,
            EnableBackupNotifications: true,
            NotifyStockBelowMinimum: true,
            NotifyStockZero: true,
            NotifyProductNearExpiration: true,
            NotifyProductExpired: true,
            DefaultMinimumStockThreshold: 15m,
            ExpiryWarningDays: 45,
            NotifyCustomerPaymentOverdue: true,
            NotifyCustomerPaymentDueSoon: true,
            NotifyCustomerCreditLimitWarning: true,
            CustomerPaymentDueSoonDays: 5,
            NotifySupplierPaymentDue: true,
            NotifySupplierPayableReminder: true,
            SupplierPaymentDueSoonDays: 4,
            NotifyBackupReminder: true,
            BackupReminderDays: 10,
            NotificationRefreshMinutes: 20);

        var updateResp = await client.PutAsJsonAsync("api/v1/notifications/settings", updateRequest);
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        var updated = await updateResp.Content.ReadFromJsonAsync<NotificationSettingsDto>();
        Assert.NotNull(updated);
        Assert.Equal(15m, updated.DefaultMinimumStockThreshold);
        Assert.Equal(45, updated.ExpiryWarningDays);
        Assert.Equal(5, updated.CustomerPaymentDueSoonDays);
        Assert.Equal(4, updated.SupplierPaymentDueSoonDays);
        Assert.Equal(10, updated.BackupReminderDays);
        Assert.Equal(20, updated.NotificationRefreshMinutes);
    }

    [Fact]
    public async Task Notifications_EndToEnd_InventoryAlerts_ZeroStock_AndDeduplication()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Setup master data
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("أجهزة", "Devices", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-NOTIF-01", "طابعة ليزر", "Laser Printer", null, cat!.Id, unit!.Id, 5000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-NOTIF-01", "المستودع الأوسط", "Central Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // 2. Add an inventory receipt followed by issue to reach 0 stock
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var inResp = await client.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsReceipt, null, today, wh!.Id, null, "Stock setup in", null,
            [new InventoryDocumentLineRequest(prod!.Id, null, unit.Id, 10m, 1000m, StockStatus.Available, null, null, null)]));
        inResp.EnsureSuccessStatusCode();
        var inDoc = (await inResp.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/inventory/documents/{inDoc.Id}/approve", new ApproveDocumentRequest(inDoc.RowVersion)))
            .EnsureSuccessStatusCode();

        var outResp = await client.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsIssue, null, today, wh.Id, null, "Stock setup out", null,
            [new InventoryDocumentLineRequest(prod.Id, null, unit.Id, 10m, 1000m, StockStatus.Available, null, null, null)]));
        outResp.EnsureSuccessStatusCode();
        var outDoc = (await outResp.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/inventory/documents/{outDoc.Id}/approve", new ApproveDocumentRequest(outDoc.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Trigger notification generation
        var genResp = await client.PostAsync("api/v1/notifications/generate", null);
        Assert.Equal(HttpStatusCode.OK, genResp.StatusCode);

        // 4. Verify notifications generated
        var notifListResp = await client.GetAsync("api/v1/notifications");
        Assert.Equal(HttpStatusCode.OK, notifListResp.StatusCode);
        var notifPage = await notifListResp.Content.ReadFromJsonAsync<PagedResult<NotificationDto>>();
        Assert.NotNull(notifPage);
        Assert.NotEmpty(notifPage.Items);

        var zeroStockNotif = notifPage.Items.FirstOrDefault(n => n.Type == NotificationType.StockZero && n.EntityId == prod.Id.ToString());
        Assert.NotNull(zeroStockNotif);
        Assert.Equal(wh.Id, zeroStockNotif.WarehouseId);
        Assert.Equal(NotificationCategory.Inventory, zeroStockNotif.Category);
        Assert.False(zeroStockNotif.IsRead);

        // 5. Test Deduplication: Running generate again must not create duplicate notifications
        var genResp2 = await client.PostAsync("api/v1/notifications/generate", null);
        Assert.Equal(HttpStatusCode.OK, genResp2.StatusCode);
        var count2 = await genResp2.Content.ReadFromJsonAsync<int>();
        Assert.Equal(0, count2);

        var notifListResp2 = await client.GetAsync("api/v1/notifications");
        var notifPage2 = await notifListResp2.Content.ReadFromJsonAsync<PagedResult<NotificationDto>>();
        Assert.Equal(notifPage.TotalCount, notifPage2!.TotalCount);
    }

    [Fact]
    public async Task Notifications_MarkAsRead_And_MarkAllAsRead_Work()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // Trigger generation (backup reminder will be created at least)
        var genResp = await client.PostAsync("api/v1/notifications/generate", null);
        genResp.EnsureSuccessStatusCode();

        var notifList = (await (await client.GetAsync("api/v1/notifications")).Content.ReadFromJsonAsync<PagedResult<NotificationDto>>())!;
        Assert.NotEmpty(notifList.Items);

        var targetNotif = notifList.Items[0];
        Assert.False(targetNotif.IsRead);

        // 1. Mark single notification as read
        var readResp = await client.PostAsync($"api/v1/notifications/{targetNotif.Id}/read", null);
        Assert.True(readResp.IsSuccessStatusCode);

        var updatedNotif = (await (await client.GetAsync($"api/v1/notifications")).Content.ReadFromJsonAsync<PagedResult<NotificationDto>>())!
            .Items.First(n => n.Id == targetNotif.Id);
        Assert.True(updatedNotif.IsRead);
        Assert.NotNull(updatedNotif.ReadAtUtc);

        // 2. Mark all as read
        var markAllResp = await client.PostAsync("api/v1/notifications/read-all", null);
        Assert.True(markAllResp.IsSuccessStatusCode);

        var summary = (await (await client.GetAsync("api/v1/notifications/summary")).Content.ReadFromJsonAsync<NotificationSummaryDto>())!;
        Assert.Equal(0, summary.TotalUnreadCount);
    }

    [Fact]
    public async Task Notifications_WarehouseAccessIsolation_RestrictedUserCannotSeeOtherWarehouseAlerts()
    {
        var adminClient = await factory.CreateAuthenticatedClientAsync();

        // 1. Setup two warehouses: Main Warehouse and Sub-Warehouse
        var wh1 = await (await adminClient.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-NOTIF-ISO1", "المستودع الرئيسي", "Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var rep = await (await adminClient.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-ISO-01", "مندوب التوزيع", "Dist Rep", "0100000000", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var wh2 = await (await adminClient.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-NOTIF-ISO2", "سيارة المندوب", "Rep Van", WarehouseType.SubWarehouse, rep!.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var cat = await (await adminClient.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("مواد", "Materials", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await adminClient.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("حبة", "Item", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await adminClient.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-ISO-01", "صنف تجريبي", "Test Item", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        // 2. Create zero stock in Warehouse 1 (Main) via receipt and issue
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var inResp = await adminClient.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsReceipt, null, today, wh1!.Id, null, "In wh1", null,
            [new InventoryDocumentLineRequest(prod!.Id, null, unit.Id, 5m, 50m, StockStatus.Available, null, null, null)]));
        inResp.EnsureSuccessStatusCode();
        var inDoc = (await inResp.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        (await adminClient.PostAsJsonAsync($"api/v1/inventory/documents/{inDoc.Id}/approve", new ApproveDocumentRequest(inDoc.RowVersion)))
            .EnsureSuccessStatusCode();

        var outResp = await adminClient.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.GoodsIssue, null, today, wh1.Id, null, "Out wh1", null,
            [new InventoryDocumentLineRequest(prod.Id, null, unit.Id, 5m, 50m, StockStatus.Available, null, null, null)]));
        outResp.EnsureSuccessStatusCode();
        var outDoc = (await outResp.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        (await adminClient.PostAsJsonAsync($"api/v1/inventory/documents/{outDoc.Id}/approve", new ApproveDocumentRequest(outDoc.RowVersion)))
            .EnsureSuccessStatusCode();

        // Trigger notification generation
        (await adminClient.PostAsync("api/v1/notifications/generate", null)).EnsureSuccessStatusCode();

        // Admin sees the notification for wh1
        var adminNotifs = (await (await adminClient.GetAsync("api/v1/notifications")).Content.ReadFromJsonAsync<PagedResult<NotificationDto>>())!;
        Assert.Contains(adminNotifs.Items, n => n.WarehouseId == wh1.Id);

        // 3. Create a restricted user granted ONLY to Warehouse 2 (Rep Van) - NOT Warehouse 1 (Main)
        var restrictedClient = await factory.CreateUserClientAsync(
            "wh2_worker",
            "Worker@123",
            [Permissions.Inventory.View],
            [wh2!.Id]);

        // 4. Restricted user MUST NOT see notifications belonging to Warehouse 1
        var workerNotifs = (await (await restrictedClient.GetAsync("api/v1/notifications")).Content.ReadFromJsonAsync<PagedResult<NotificationDto>>())!;
        Assert.DoesNotContain(workerNotifs.Items, n => n.WarehouseId == wh1.Id);
    }

    [Fact]
    public async Task Notifications_OverdueAlert_TriggersForPartialInvoiceWithRemainingBalance()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var oldDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30);

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر تنبيه", "Egypt Notif", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "الجيزة", "Giza", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "الهرم", "Haram", true)))
            .Content.ReadFromJsonAsync<AreaDto>();
        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-NTF-1", "مندوب تنبيه", "Notif Rep", "0107770001", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var cust = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-NTF-1", "عميل تنبيه", "Notif Cust", "0108880001", null, area!.Id, "Haram", 50000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var sup = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-NTF-1", "مورد تنبيه", "Notif Sup", "0109990001", null, area.Id, "Haram", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة تنبيه", "Notif Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة تنبيه", "Notif Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-NTF-1", "منتج تنبيه", "Notif Prod", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-NTF-1", "مستودع تنبيه", "Notif Wh", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var pur = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            sup!.Id, null, oldDate, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit!.Id, 10m, 500m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Purchasing.PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        var partInv = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust!.Id, rep.Id, wh.Id, null, oldDate, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 2500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 5m, 1500m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesSystem.Contracts.Sales.SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{partInv.Id}/approve", new ApproveDocumentRequest(partInv.RowVersion)))
            .EnsureSuccessStatusCode();

        (await client.PostAsync("api/v1/notifications/generate", null)).EnsureSuccessStatusCode();
        var notifs = (await (await client.GetAsync("api/v1/notifications?pageSize=50")).Content.ReadFromJsonAsync<PagedResult<NotificationDto>>())!;
        Assert.Contains(notifs.Items, n => n.Type == NotificationType.CustomerPaymentOverdue && n.ReferenceNumber == partInv.InvoiceNumber);
    }
}
