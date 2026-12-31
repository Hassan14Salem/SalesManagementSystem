using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Sales;
using SalesSystem.Contracts.SystemOperations;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class SystemOperationsIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SystemOperations_AnonymousRequest_Returns401Unauthorized()
    {
        var anonymousClient = factory.CreateClient();

        var seqResp = await anonymousClient.GetAsync("api/v1/system-operations/sequences");
        Assert.Equal(HttpStatusCode.Unauthorized, seqResp.StatusCode);

        var auditResp = await anonymousClient.GetAsync("api/v1/system-operations/audit-logs");
        Assert.Equal(HttpStatusCode.Unauthorized, auditResp.StatusCode);

        var backupResp = await anonymousClient.GetAsync("api/v1/system-operations/backups");
        Assert.Equal(HttpStatusCode.Unauthorized, backupResp.StatusCode);

        var periodsResp = await anonymousClient.GetAsync("api/v1/system-operations/periods");
        Assert.Equal(HttpStatusCode.Unauthorized, periodsResp.StatusCode);
    }

    [Fact]
    public async Task SystemOperations_DocumentNumbering_GetAndUpdate_Succeeds()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Get Sequences
        var getResp = await client.GetAsync("api/v1/system-operations/sequences");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var sequences = await getResp.Content.ReadFromJsonAsync<List<DocumentSequenceDto>>();
        Assert.NotNull(sequences);
        Assert.NotEmpty(sequences);

        var salesSeq = sequences.First(s => s.DocumentType == SystemDocumentTypeContract.SalesInvoice);
        Assert.Equal("INV-", salesSeq.Prefix);

        // 2. Update Sales Invoice Sequence
        var updateReq = new UpdateDocumentSequenceRequest(
            Prefix: "FACT-",
            Digits: 5,
            IncludeYear: true,
            NextSequence: 50);

        var putResp = await client.PutAsJsonAsync(
            $"api/v1/system-operations/sequences/{(int)SystemDocumentTypeContract.SalesInvoice}/{salesSeq.Year}",
            updateReq);
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
        var updated = await putResp.Content.ReadFromJsonAsync<DocumentSequenceDto>();
        Assert.NotNull(updated);
        Assert.Equal("FACT-", updated.Prefix);
        Assert.Equal(5, updated.Digits);
        Assert.Equal(49, updated.LastSequence);
        Assert.Equal($"FACT-{salesSeq.Year}-00050", updated.NextNumberPreview);
    }

    [Fact]
    public async Task SystemOperations_AuditLogs_QueryAndExport_Succeeds()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Trigger an operation that writes to audit log
        var updateReq = new UpdateDocumentSequenceRequest("AUD-", 6, true, 10);
        await client.PutAsJsonAsync(
            $"api/v1/system-operations/sequences/{(int)SystemDocumentTypeContract.Expense}/2026",
            updateReq);

        // 2. Query Audit Logs
        var auditResp = await client.GetAsync("api/v1/system-operations/audit-logs?pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);
        var pagedLogs = await auditResp.Content.ReadFromJsonAsync<PagedResult<AuditLogDto>>();
        Assert.NotNull(pagedLogs);
        Assert.True(pagedLogs.TotalCount >= 0);

        // 3. Export Audit Logs
        var exportResp = await client.GetAsync("api/v1/system-operations/audit-logs/export?isArabic=true");
        Assert.Equal(HttpStatusCode.OK, exportResp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", exportResp.Content.Headers.ContentType?.MediaType);
        var bytes = await exportResp.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(bytes);
    }

    [Fact]
    public async Task SystemOperations_BackupAndRestore_Workflow_Succeeds()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Create Backup
        var backupReq = new CreateBackupRequest(null, "Automated test backup");
        var createResp = await client.PostAsJsonAsync("api/v1/system-operations/backups", backupReq);
        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
        var record = await createResp.Content.ReadFromJsonAsync<BackupRecordDto>();
        Assert.NotNull(record);
        Assert.Equal(BackupStatusContract.Success, record.Status);
        Assert.True(record.FileSizeBytes > 0);

        // 2. Query Backup History
        var historyResp = await client.GetAsync("api/v1/system-operations/backups?pageSize=10");
        Assert.Equal(HttpStatusCode.OK, historyResp.StatusCode);
        var pagedHistory = await historyResp.Content.ReadFromJsonAsync<PagedResult<BackupRecordDto>>();
        Assert.NotNull(pagedHistory);
        Assert.True(pagedHistory.TotalCount >= 1);

        // 3. Query Backup Summary
        var summaryResp = await client.GetAsync("api/v1/system-operations/backups/summary");
        Assert.Equal(HttpStatusCode.OK, summaryResp.StatusCode);
        var summary = await summaryResp.Content.ReadFromJsonAsync<BackupSummaryDto>();
        Assert.NotNull(summary);
        Assert.True(summary.TotalBackups >= 1);
        Assert.Equal(BackupStatusContract.Success, summary.LastBackupStatus);

        // 4. Restore: Invalid confirmation returns 400
        var badRestore = new RestoreBackupRequest(record.FilePath, "WRONG");
        var badRestoreResp = await client.PostAsJsonAsync("api/v1/system-operations/restore", badRestore);
        Assert.Equal(HttpStatusCode.BadRequest, badRestoreResp.StatusCode);

        // 5. Restore: Valid confirmation succeeds
        var goodRestore = new RestoreBackupRequest(record.FilePath, "RESTORE");
        var goodRestoreResp = await client.PostAsJsonAsync("api/v1/system-operations/restore", goodRestore);
        Assert.True(goodRestoreResp.IsSuccessStatusCode);
    }

    [Fact]
    public async Task SystemOperations_FiscalYearClosing_ValidationAndClosing_Succeeds()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Get active period
        var activeResp = await client.GetAsync("api/v1/system-operations/periods/active");
        Assert.Equal(HttpStatusCode.OK, activeResp.StatusCode);
        var activePeriod = await activeResp.Content.ReadFromJsonAsync<FinancialPeriodDto>();
        Assert.NotNull(activePeriod);
        Assert.Equal(FinancialPeriodStatusContract.Open, activePeriod.Status);

        // 2. Setup master data
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-MAIN-CLOSING", "المستودع الرئيسي", "Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("مواد", "Materials", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();

        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("حبة", "Item", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-CLOSE-01", "صنف تجريبي", "Test Item", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-CLOSE-01", "مندوب الإقفال", "Close Rep", "0101112223", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var cust = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUST-CLOSE-01", "عميل تجريبي", "Test Customer", null, null, area!.Id, null, 1000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // 3. Create a Draft Sales Invoice in the current year
        var invoiceDate = new DateOnly(activePeriod.Year, 3, 15);
        var createInvReq = new CreateSalesInvoiceRequest(
            CustomerId: cust!.Id,
            SalesRepresentativeId: rep!.Id,
            WarehouseId: wh!.Id,
            InvoiceNumber: null,
            InvoiceDate: invoiceDate,
            HeaderDiscountType: DiscountType.FixedAmount,
            HeaderDiscountValue: 0m,
            TaxRateOverride: 0m,
            PaymentType: SalesPaymentType.Credit,
            PaidAmount: 0m,
            PaymentMethod: null,
            PaymentAccountType: null,
            BankAccountName: null,
            PaymentReference: null,
            Notes: "Draft for closing audit check",
            Lines: [
                new SalesInvoiceLineRequest(prod!.Id, null, unit!.Id, 2m, 100m, DiscountType.FixedAmount, 0m, null)
            ],
            Expenses: []);

        var invResp = await client.PostAsJsonAsync("api/v1/sales/invoices", createInvReq);
        Assert.Equal(HttpStatusCode.Created, invResp.StatusCode);
        var invoice = (await invResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        Assert.Equal(DocumentStatus.Draft, invoice.Status);

        // 4. Pre-Close Check: MUST be Ineligible to close because of Draft Invoice!
        var preCloseResp = await client.GetAsync($"api/v1/system-operations/periods/{activePeriod.Year}/pre-close-check");
        Assert.Equal(HttpStatusCode.OK, preCloseResp.StatusCode);
        var preClose = await preCloseResp.Content.ReadFromJsonAsync<PreCloseValidationResultDto>();
        Assert.NotNull(preClose);
        Assert.False(preClose.IsEligibleToClose);
        Assert.NotEmpty(preClose.PendingDocuments);
        Assert.Contains(preClose.PendingDocuments, p => p.DocumentNumber == invoice.InvoiceNumber);

        // 5. Attempting to close period while unapproved operations exist MUST FAIL
        var closeAttemptReq = new CloseFinancialPeriodRequest(activePeriod.Id, "Attempted close", "CLOSE");
        var badCloseResp = await client.PostAsJsonAsync("api/v1/system-operations/periods/close", closeAttemptReq);
        Assert.Equal(HttpStatusCode.BadRequest, badCloseResp.StatusCode);

        // 6. Delete/Cancel the Draft Invoice to resolve outstanding operations
        var cancelResp = await client.DeleteAsync($"api/v1/sales/invoices/{invoice.Id}");
        Assert.True(cancelResp.IsSuccessStatusCode);

        // 7. Re-run Pre-Close Check: MUST be Eligible now!
        var recheckResp = await client.GetAsync($"api/v1/system-operations/periods/{activePeriod.Year}/pre-close-check");
        Assert.Equal(HttpStatusCode.OK, recheckResp.StatusCode);
        var recheck = await recheckResp.Content.ReadFromJsonAsync<PreCloseValidationResultDto>();
        Assert.NotNull(recheck);
        Assert.True(recheck.IsEligibleToClose);
        Assert.Empty(recheck.PendingDocuments);

        // 8. Close Period with confirmation text "CLOSE"
        var goodCloseResp = await client.PostAsJsonAsync("api/v1/system-operations/periods/close", closeAttemptReq);
        Assert.Equal(HttpStatusCode.OK, goodCloseResp.StatusCode);
        var closedPeriod = await goodCloseResp.Content.ReadFromJsonAsync<FinancialPeriodDto>();
        Assert.NotNull(closedPeriod);
        Assert.Equal(FinancialPeriodStatusContract.Closed, closedPeriod.Status);
        Assert.NotNull(closedPeriod.ClosedAtUtc);

        // 9. Verify that a new period was created and is active
        var nextActiveResp = await client.GetAsync("api/v1/system-operations/periods/active");
        Assert.Equal(HttpStatusCode.OK, nextActiveResp.StatusCode);
        var nextActive = await nextActiveResp.Content.ReadFromJsonAsync<FinancialPeriodDto>();
        Assert.NotNull(nextActive);
        Assert.Equal(activePeriod.Year + 1, nextActive.Year);
        Assert.Equal(FinancialPeriodStatusContract.Open, nextActive.Status);
    }

    [Fact]
    public async Task SystemOperations_AuditLogsAndPreClose_RbacEnforcement_EnforcesPermissionsWith403()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var activePeriod = (await admin.GetFromJsonAsync<FinancialPeriodDto>("api/v1/system-operations/periods/active"))!;

        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("api/v1/system-operations/audit-logs/export")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"api/v1/system-operations/periods/{activePeriod.Year}/pre-close-check")).StatusCode);

        // User with only System.Settings.Manage (lacking AuditLog.View and FiscalYear.Close) must get 403, NOT 200
        var settingsOnly = await factory.CreateUserClientAsync("sys_settings_only", "User@12345", [Permissions.SystemAdmin.SettingsManage], []);
        Assert.Equal(HttpStatusCode.Forbidden, (await settingsOnly.GetAsync("api/v1/system-operations/audit-logs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await settingsOnly.GetAsync("api/v1/system-operations/audit-logs/export")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await settingsOnly.GetAsync($"api/v1/system-operations/periods/{activePeriod.Year}/pre-close-check")).StatusCode);

        // User with System.AuditLog.View gets 200 on audit logs and export, but 403 on pre-close-check
        var auditViewer = await factory.CreateUserClientAsync("sys_audit_only", "User@12345", [Permissions.SystemAdmin.AuditLogView], []);
        Assert.Equal(HttpStatusCode.OK, (await auditViewer.GetAsync("api/v1/system-operations/audit-logs")).StatusCode);
        var auditExport = await auditViewer.GetAsync("api/v1/system-operations/audit-logs/export");
        Assert.Equal(HttpStatusCode.OK, auditExport.StatusCode);
        Assert.NotEmpty(await auditExport.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await auditViewer.GetAsync($"api/v1/system-operations/periods/{activePeriod.Year}/pre-close-check")).StatusCode);

        // User with System.FiscalYear.Close gets 200 on pre-close-check, but 403 on audit logs
        var closer = await factory.CreateUserClientAsync("sys_closer_only", "User@12345", [Permissions.SystemAdmin.FiscalYearClose], []);
        Assert.Equal(HttpStatusCode.OK, (await closer.GetAsync($"api/v1/system-operations/periods/{activePeriod.Year}/pre-close-check")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await closer.GetAsync("api/v1/system-operations/audit-logs")).StatusCode);
    }

    [Fact]
    public async Task SystemOperations_ClosePeriod_WithCustomFinancialYear_PreservesCustomCycleAndDoesNotModifySettings()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // Configure Custom FY in SystemSettings: 2026-07-01 .. 2027-06-30
        var settingsBefore = (await admin.GetFromJsonAsync<SalesSystem.Contracts.Settings.SystemSettingsDto>("api/v1/settings"))!;
        var updateReq = new SalesSystem.Contracts.Settings.UpdateSystemSettingsRequest(
            settingsBefore.CompanyNameAr, settingsBefore.CompanyNameEn, null, null, false,
            settingsBefore.CompanyAddressAr, settingsBefore.CompanyAddressEn, settingsBefore.PrimaryPhone, settingsBefore.SecondaryPhone,
            settingsBefore.Email, settingsBefore.Website, settingsBefore.TaxRegistrationNumber,
            settingsBefore.CurrencyCode, settingsBefore.CurrencyNameAr, settingsBefore.CurrencyNameEn, settingsBefore.CurrencySymbol,
            settingsBefore.CurrencyDecimalPlaces, settingsBefore.CurrencySymbolPosition,
            FinancialYearMode.Custom, new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30),
            settingsBefore.IsTaxEnabled, settingsBefore.DefaultTaxRate, settingsBefore.PricesIncludeTax,
            settingsBefore.DefaultLanguage, settingsBefore.DateFormat, settingsBefore.NumberFormatMode, settingsBefore.DocumentOutputLanguage,
            settingsBefore.DefaultPageSize, settingsBefore.CompactTables, settingsBefore.ShowDashboardSummary,
            settingsBefore.SalesInvoicePrefix, settingsBefore.PurchaseInvoicePrefix, settingsBefore.SalesReturnPrefix,
            settingsBefore.PurchaseReturnPrefix, settingsBefore.InventoryTransferPrefix, settingsBefore.ReceiptPrefix,
            settingsBefore.PaymentPrefix, settingsBefore.DocumentSequenceDigits, settingsBefore.IncludeYearInDocumentNumber,
            settingsBefore.ShowCompanyLogoOnInvoices, settingsBefore.ShowCompanyAddressOnInvoices,
            settingsBefore.ShowCompanyPhoneOnInvoices, settingsBefore.ShowTaxNumberOnInvoices,
            settingsBefore.ShowBatchAndExpiryOnInvoices, settingsBefore.InvoicePaperSize,
            settingsBefore.InvoiceHeaderTextAr, settingsBefore.InvoiceHeaderTextEn,
            settingsBefore.InvoiceFooterTextAr, settingsBefore.InvoiceFooterTextEn,
            settingsBefore.AllowNegativeStock, settingsBefore.EnableMinimumStockAlerts, settingsBefore.DefaultMinimumStockThreshold,
            settingsBefore.EnableExpiryNotifications, settingsBefore.ExpiryWarningDays, settingsBefore.ExpiryPolicy,
            settingsBefore.NotifyLowStock, settingsBefore.NotifyNearExpiry, settingsBefore.NotifyOverdueCustomerBalance,
            settingsBefore.NotifyOverdueSupplierPayable, settingsBefore.NotifyPendingApprovals,
            settingsBefore.NearExpiryReminderDays, settingsBefore.OverdueBalanceReminderDays, settingsBefore.NotificationRefreshMinutes,
            settingsBefore.RowVersion);
        (await admin.PutAsJsonAsync("api/v1/settings", updateReq)).EnsureSuccessStatusCode();

        // Update active FinancialPeriod to custom cycle 2026-07-01 .. 2027-06-30 for closing test
        var activePeriod = (await admin.GetFromJsonAsync<FinancialPeriodDto>("api/v1/system-operations/periods/active"))!;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SalesSystem.Infrastructure.Persistence.AppDbContext>();
            var entity = await db.FinancialPeriods.FindAsync(activePeriod.Id);
            entity!.StartDate = new DateOnly(2026, 7, 1);
            entity.EndDate = new DateOnly(2027, 6, 30);
            await db.SaveChangesAsync();
        }

        // Close custom period
        var closeResp = await admin.PostAsJsonAsync("api/v1/system-operations/periods/close",
            new CloseFinancialPeriodRequest(activePeriod.Id, "Custom cycle close", "CLOSE"));
        Assert.Equal(HttpStatusCode.OK, closeResp.StatusCode);

        // Next period preserves Custom fiscal cycle (2027-07-01 .. 2028-06-30), NOT overwritten to Jan 1..Dec 31
        var nextActive = (await admin.GetFromJsonAsync<FinancialPeriodDto>("api/v1/system-operations/periods/active"))!;
        Assert.Equal(activePeriod.Year + 1, nextActive.Year);
        Assert.Equal(new DateOnly(2027, 7, 1), nextActive.StartDate);
        Assert.Equal(new DateOnly(2028, 6, 30), nextActive.EndDate);

        // Design B: SystemSettings Financial Year default remains untouched by closing
        var settingsAfter = (await admin.GetFromJsonAsync<SalesSystem.Contracts.Settings.SystemSettingsDto>("api/v1/settings"))!;
        Assert.Equal(FinancialYearMode.Custom, settingsAfter.FinancialYearMode);
        Assert.Equal(new DateOnly(2026, 7, 1), settingsAfter.FinancialYearStartDate);
        Assert.Equal(new DateOnly(2027, 6, 30), settingsAfter.FinancialYearEndDate);
    }

    [Fact]
    public async Task SystemOperations_BackupEndpoints_Enforce403_PathRestrictions_AndSanitizedErrors()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // 1. Anonymous requests return 401
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("api/v1/system-operations/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("api/v1/system-operations/backups/summary")).StatusCode);

        // 2. Authenticated user lacking BackupManage receives 403 (NOT empty 200 OK)
        var settingsOnly = await factory.CreateUserClientAsync("backup_unauth_user", "User@12345", [Permissions.SystemAdmin.SettingsManage], []);
        Assert.Equal(HttpStatusCode.Forbidden, (await settingsOnly.GetAsync("api/v1/system-operations/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await settingsOnly.GetAsync("api/v1/system-operations/backups/summary")).StatusCode);

        // 3. Authenticated user with BackupManage can read history and summary
        var backupViewer = await factory.CreateUserClientAsync("backup_mgr_user", "User@12345", [Permissions.SystemAdmin.BackupManage], []);
        Assert.Equal(HttpStatusCode.OK, (await backupViewer.GetAsync("api/v1/system-operations/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await backupViewer.GetAsync("api/v1/system-operations/backups/summary")).StatusCode);

        // 4. Backup destination path traversal / outside root / UNC rejected with 400 and no raw filesystem path leak
        var traversalBackup = await admin.PostAsJsonAsync("api/v1/system-operations/backups", new CreateBackupRequest(@"..\escape", "bad"));
        Assert.Equal(HttpStatusCode.BadRequest, traversalBackup.StatusCode);

        var outsidePath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "UnauthorizedOutsideBackupDir"));
        var outsideBackup = await admin.PostAsJsonAsync("api/v1/system-operations/backups", new CreateBackupRequest(outsidePath, "bad"));
        Assert.Equal(HttpStatusCode.BadRequest, outsideBackup.StatusCode);
        var outsideBody = await outsideBackup.Content.ReadAsStringAsync();
        Assert.DoesNotContain(outsidePath, outsideBody, StringComparison.OrdinalIgnoreCase);

        var uncBackup = await admin.PostAsJsonAsync("api/v1/system-operations/backups", new CreateBackupRequest(@"\\server\share\backups", "bad"));
        Assert.Equal(HttpStatusCode.BadRequest, uncBackup.StatusCode);

        // 5. Restore path traversal / non-.bak / outside root rejected with 400
        var traversalRestore = await admin.PostAsJsonAsync("api/v1/system-operations/restore", new RestoreBackupRequest(@"..\evil.bak", "RESTORE"));
        Assert.Equal(HttpStatusCode.BadRequest, traversalRestore.StatusCode);

        var badExtRestore = await admin.PostAsJsonAsync("api/v1/system-operations/restore", new RestoreBackupRequest("notabackup.txt", "RESTORE"));
        Assert.Equal(HttpStatusCode.BadRequest, badExtRestore.StatusCode);

        var outsideRestore = await admin.PostAsJsonAsync("api/v1/system-operations/restore", new RestoreBackupRequest(Path.Combine(outsidePath, "evil.bak"), "RESTORE"));
        Assert.Equal(HttpStatusCode.BadRequest, outsideRestore.StatusCode);
    }
}
