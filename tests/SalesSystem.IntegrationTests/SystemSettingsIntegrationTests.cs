using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Settings;
using SalesSystem.Domain.Entities.Settings;
using SalesSystem.Infrastructure.Persistence;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class SystemSettingsIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task DefaultsAndAuthorization_EnforcesPermissionForManage_AllowsRuntimeRead()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var cashier = await factory.CreateUserClientAsync(
            "cashier_user",
            "Cashier@12345",
            [Permissions.Sales.View],
            []);

        // Admin sees seeded defaults (0% tax, Standard financial year, page size 20)
        var settings = await admin.GetFromJsonAsync<SystemSettingsDto>("api/v1/settings");
        Assert.NotNull(settings);
        Assert.Equal(FinancialYearMode.Standard, settings.FinancialYearMode);
        Assert.False(settings.IsTaxEnabled);
        Assert.Equal(0.00m, settings.DefaultTaxRate);
        Assert.Equal(20, settings.DefaultPageSize);

        // Non-admin cannot read or update admin settings endpoint
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("api/v1/settings")).StatusCode);

        var forbiddenUpdate = new UpdateSystemSettingsRequest(
            settings.CompanyNameAr, settings.CompanyNameEn, null, null, false,
            settings.CompanyAddressAr, settings.CompanyAddressEn, settings.PrimaryPhone, settings.SecondaryPhone,
            settings.Email, settings.Website, settings.TaxRegistrationNumber,
            settings.CurrencyCode, settings.CurrencyNameAr, settings.CurrencyNameEn, settings.CurrencySymbol,
            settings.CurrencyDecimalPlaces, settings.CurrencySymbolPosition,
            settings.FinancialYearMode, settings.FinancialYearStartDate, settings.FinancialYearEndDate,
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
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PutAsJsonAsync("api/v1/settings", forbiddenUpdate)).StatusCode);

        // Non-admin CAN read runtime settings & active financial year for reporting and UI defaults
        var runtime = await cashier.GetFromJsonAsync<RuntimeSettingsDto>("api/v1/settings/runtime");
        Assert.NotNull(runtime);
        Assert.Equal(0.00m, runtime.EffectiveTaxRate);

        var fy = await cashier.GetFromJsonAsync<FinancialYearPeriodDto>("api/v1/settings/financial-year");
        Assert.NotNull(fy);
        Assert.Equal(FinancialYearMode.Standard, fy.Mode);
        Assert.Equal(1, fy.StartDate.Month);
        Assert.Equal(1, fy.StartDate.Day);
        Assert.Equal(12, fy.EndDate.Month);
        Assert.Equal(31, fy.EndDate.Day);
    }

    [Fact]
    public async Task UpdateSettings_PersistsAllSections_HandlesLogo_InvalidatesCache_AndEnforcesConcurrency()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var cashier = await factory.CreateUserClientAsync("rep_viewer", "Rep@12345", [Permissions.Sales.View], []);

        // Prime runtime cache before update
        var initialRuntime = await cashier.GetFromJsonAsync<RuntimeSettingsDto>("api/v1/settings/runtime");
        Assert.Equal("EGP", initialRuntime!.CurrencyCode);

        var current = (await admin.GetFromJsonAsync<SystemSettingsDto>("api/v1/settings"))!;
        byte[] validPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x01];

        var updateReq = new UpdateSystemSettingsRequest(
            "شركة النيل التجارية",
            "Nile Commercial Co.",
            Convert.ToBase64String(validPng),
            "image/png",
            false,
            "القاهرة - مدينة نصر",
            "Nasr City, Cairo",
            "01011112222",
            "0222223333",
            "sales@nileco.com",
            "https://nileco.com",
            "TAX-998877",
            "SAR",
            "ريال سعودي",
            "Saudi Riyal",
            "SAR",
            2,
            CurrencySymbolPosition.BeforeAmount,
            FinancialYearMode.Custom,
            new DateOnly(2026, 7, 1),
            new DateOnly(2027, 6, 30),
            true,
            15.00m,
            false,
            "en",
            "yyyy-MM-dd",
            NumberFormatMode.Latin,
            DocumentOutputLanguage.English,
            50,
            true,
            false,
            "SINV-",
            "PINV-",
            "SRET-",
            "PRET-",
            "XFER-",
            "RCV-",
            "PMT-",
            7,
            true,
            true,
            true,
            false,
            true,
            true,
            InvoicePaperSize.Thermal80mm,
            "رأس الفاتورة",
            "Invoice Header",
            "تذييل الفاتورة",
            "Thank you",
            true,
            true,
            10m,
            true,
            45,
            ProductExpiryPolicy.BlockExpiredSales,
            true,
            false,
            true,
            true,
            true,
            21,
            30,
            10,
            current.RowVersion);

        var putResp = await admin.PutAsJsonAsync("api/v1/settings", updateReq);
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
        var updated = (await putResp.Content.ReadFromJsonAsync<SystemSettingsDto>())!;
        Assert.Equal("SAR", updated.CurrencyCode);
        Assert.Equal(FinancialYearMode.Custom, updated.FinancialYearMode);
        Assert.Equal(new DateOnly(2026, 7, 1), updated.FinancialYearStartDate);
        Assert.Equal(new DateOnly(2027, 6, 30), updated.FinancialYearEndDate);
        Assert.True(updated.IsTaxEnabled);
        Assert.Equal(15.00m, updated.DefaultTaxRate);
        Assert.Equal("image/png", updated.LogoContentType);
        Assert.NotNull(updated.LogoBase64);
        Assert.True(updated.AllowNegativeStock);
        Assert.Equal(ProductExpiryPolicy.BlockExpiredSales, updated.ExpiryPolicy);
        Assert.Equal(10m, updated.DefaultMinimumStockThreshold);

        // Fractional quantity / threshold is rejected with BadRequest
        var fractionalReq = updateReq with { DefaultMinimumStockThreshold = 10.50m, RowVersion = updated.RowVersion };
        var badResp = await admin.PutAsJsonAsync("api/v1/settings", fractionalReq);
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);

        // Cache was invalidated immediately so non-admin sees updated values on next call
        var updatedRuntime = await cashier.GetFromJsonAsync<RuntimeSettingsDto>("api/v1/settings/runtime");
        Assert.NotNull(updatedRuntime);
        Assert.Equal("SAR", updatedRuntime.CurrencyCode);
        Assert.Equal(15.00m, updatedRuntime.EffectiveTaxRate);
        Assert.Equal(new DateOnly(2026, 7, 1), updatedRuntime.FinancialYearStartDate);
        Assert.Equal(new DateOnly(2027, 6, 30), updatedRuntime.FinancialYearEndDate);
        Assert.Equal(50, updatedRuntime.DefaultPageSize);

        // Stale RowVersion is rejected with 409 Conflict
        var staleResp = await admin.PutAsJsonAsync("api/v1/settings", updateReq);
        Assert.Equal(HttpStatusCode.Conflict, staleResp.StatusCode);

        // Clearing logo works using latest RowVersion
        var clearReq = updateReq with
        {
            LogoBase64 = null,
            LogoContentType = null,
            ClearLogo = true,
            RowVersion = updated.RowVersion
        };
        var clearResp = await admin.PutAsJsonAsync("api/v1/settings", clearReq);
        Assert.Equal(HttpStatusCode.OK, clearResp.StatusCode);
        var cleared = (await clearResp.Content.ReadFromJsonAsync<SystemSettingsDto>())!;
        Assert.Null(cleared.LogoBase64);
        Assert.Null(cleared.LogoContentType);

        // AuditLog recorded the settings update
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var auditCount = await db.AuditLogs.CountAsync(a => a.EntityName == nameof(SystemSetting) && a.Action == "Update");
        Assert.Equal(2, auditCount);
    }
}
