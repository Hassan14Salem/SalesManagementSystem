using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Settings;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Settings;

namespace SalesSystem.Application.Modules.Settings;

public interface ISystemSettingsService
{
    Task<Result<SystemSettingsDto>> GetAsync(CancellationToken cancellationToken = default);
    Task<Result<RuntimeSettingsDto>> GetRuntimeAsync(CancellationToken cancellationToken = default);
    Task<Result<SystemSettingsDto>> UpdateAsync(UpdateSystemSettingsRequest request, CancellationToken cancellationToken = default);
}

public sealed class SystemSettingsService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsCache cache,
    IValidator<UpdateSystemSettingsRequest> updateValidator,
    ILogger<SystemSettingsService> logger) : ISystemSettingsService, ISystemSettingsAccessor
{
    public async Task<Result<SystemSettingsDto>> GetAsync(CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<SystemSettingsDto>(Permissions.SystemAdmin.SettingsManage) is { } authError)
            return authError;

        var entity = await db.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.SingletonKey == SystemSetting.SingletonKeyValue, cancellationToken);

        if (entity is null)
            entity = await EnsureInitializedAsync(cancellationToken);

        return Result<SystemSettingsDto>.Success(MapToDto(entity));
    }

    public async Task<Result<RuntimeSettingsDto>> GetRuntimeAsync(CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated)
            return Result<RuntimeSettingsDto>.Failure("Auth.Unauthorized", "Authentication required.", ErrorType.Unauthorized);

        var runtime = await GetRuntimeSettingsAsync(cancellationToken);
        return Result<RuntimeSettingsDto>.Success(runtime);
    }

    public async Task<RuntimeSettingsDto> GetRuntimeSettingsAsync(CancellationToken ct = default)
    {
        if (cache.Get() is { } cached)
            return cached;

        var entity = await db.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.SingletonKey == SystemSetting.SingletonKeyValue, ct);

        if (entity is null)
            entity = await EnsureInitializedAsync(ct);

        var runtime = MapToRuntimeDto(entity);
        cache.Set(runtime);
        return runtime;
    }

    public async Task<FinancialYearPeriodDto> GetActiveFinancialYearPeriodAsync(CancellationToken ct = default)
    {
        var runtime = await GetRuntimeSettingsAsync(ct);
        return new FinancialYearPeriodDto(
            runtime.FinancialYearMode,
            runtime.FinancialYearStartDate,
            runtime.FinancialYearEndDate);
    }

    public Task<Result<SystemSettingsDto>> UpdateAsync(UpdateSystemSettingsRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<SystemSettingsDto>(Permissions.SystemAdmin.SettingsManage) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.SystemSettings
                .FirstOrDefaultAsync(x => x.SingletonKey == SystemSetting.SingletonKeyValue, cancellationToken);

            if (entity is null)
            {
                return Result<SystemSettingsDto>.Failure(
                    "Settings.NotInitialized",
                    "System settings record was not found.",
                    ErrorType.NotFound);
            }

            byte[]? decodedLogoBytes = null;
            string? decodedLogoType = null;
            if (!request.ClearLogo && !string.IsNullOrWhiteSpace(request.LogoBase64))
            {
                var logoCheck = SettingsFormattingHelper.ValidateAndDecodeLogo(request.LogoBase64, request.LogoContentType);
                if (!logoCheck.IsValid)
                {
                    return Result<SystemSettingsDto>.Failure(
                        "Settings.InvalidLogo",
                        logoCheck.ErrorMessage ?? "Invalid logo file.",
                        ErrorType.Validation);
                }

                decodedLogoBytes = logoCheck.Bytes;
                decodedLogoType = logoCheck.NormalizedContentType;
            }

            var oldSnapshot = CreateAuditSnapshot(entity);
            db.SetOriginalRowVersion(entity, request.RowVersion);

            try
            {
                entity.ConfigureFinancialYear(request.FinancialYearMode, request.FinancialYearStartDate, request.FinancialYearEndDate);
            }
            catch (DomainException ex)
            {
                return Result<SystemSettingsDto>.Failure("Settings.InvalidFinancialYear", ex.Message, ErrorType.Validation);
            }

            ApplyRequest(entity, request, decodedLogoBytes, decodedLogoType);

            try
            {
                await db.ExecuteInTransactionAsync(async ct =>
                {
                    await db.SaveChangesAsync(ct);
                    await auditLogger.LogAsync(
                        "Update",
                        nameof(SystemSetting),
                        entity.Id.ToString(),
                        oldSnapshot,
                        CreateAuditSnapshot(entity),
                        ct);
                }, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<SystemSettingsDto>.Failure(
                    "Concurrency.Conflict",
                    "System settings were updated by another administrator. Please reload and try again.",
                    ErrorType.Conflict);
            }

            cache.Invalidate();
            logger.LogInformation(
                "System settings updated by {Username}. FinancialYear={Mode} ({Start}..{End}), Currency={Currency}, TaxRate={TaxRate}%",
                currentUser.Username ?? "System",
                entity.FinancialYearMode,
                entity.FinancialYearStartDate,
                entity.FinancialYearEndDate,
                entity.CurrencyCode,
                entity.DefaultTaxRate);

            return Result<SystemSettingsDto>.Success(MapToDto(entity));
        }, cancellationToken);
    }

    private async Task<SystemSetting> EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        var entity = SystemSetting.CreateDefault(dateTime.UtcNow.Year);
        db.SystemSettings.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return entity;
    }

    private static void ApplyRequest(
        SystemSetting entity,
        UpdateSystemSettingsRequest request,
        byte[]? newLogoBytes,
        string? newLogoContentType)
    {
        entity.CompanyNameAr = request.CompanyNameAr.Trim();
        entity.CompanyNameEn = request.CompanyNameEn.Trim();

        if (request.ClearLogo)
        {
            entity.LogoBytes = null;
            entity.LogoContentType = null;
        }
        else if (newLogoBytes is not null)
        {
            entity.LogoBytes = newLogoBytes;
            entity.LogoContentType = newLogoContentType;
        }

        entity.CompanyAddressAr = TrimOrNull(request.CompanyAddressAr);
        entity.CompanyAddressEn = TrimOrNull(request.CompanyAddressEn);
        entity.PrimaryPhone = TrimOrNull(request.PrimaryPhone);
        entity.SecondaryPhone = TrimOrNull(request.SecondaryPhone);
        entity.Email = TrimOrNull(request.Email);
        entity.Website = TrimOrNull(request.Website);
        entity.TaxRegistrationNumber = TrimOrNull(request.TaxRegistrationNumber);

        entity.CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant();
        entity.CurrencyNameAr = request.CurrencyNameAr.Trim();
        entity.CurrencyNameEn = request.CurrencyNameEn.Trim();
        entity.CurrencySymbol = request.CurrencySymbol.Trim();
        entity.CurrencyDecimalPlaces = request.CurrencyDecimalPlaces;
        entity.CurrencySymbolPosition = request.CurrencySymbolPosition;

        entity.IsTaxEnabled = request.IsTaxEnabled;
        entity.DefaultTaxRate = decimal.Round(request.DefaultTaxRate, 2, MidpointRounding.AwayFromZero);
        entity.PricesIncludeTax = request.PricesIncludeTax;

        entity.DefaultLanguage = request.DefaultLanguage.Trim().ToLowerInvariant();
        entity.DateFormat = request.DateFormat.Trim();
        if (request.BusinessTimeZoneId is not null)
        {
            BusinessTimeZoneResolver.ResolveOrThrow(request.BusinessTimeZoneId);
            entity.BusinessTimeZoneId = request.BusinessTimeZoneId.Trim();
        }
        entity.NumberFormatMode = request.NumberFormatMode;
        entity.DocumentOutputLanguage = request.DocumentOutputLanguage;
        entity.DefaultPageSize = request.DefaultPageSize;
        entity.CompactTables = request.CompactTables;
        entity.ShowDashboardSummary = request.ShowDashboardSummary;

        entity.SalesInvoicePrefix = request.SalesInvoicePrefix.Trim();
        entity.PurchaseInvoicePrefix = request.PurchaseInvoicePrefix.Trim();
        entity.SalesReturnPrefix = request.SalesReturnPrefix.Trim();
        entity.PurchaseReturnPrefix = request.PurchaseReturnPrefix.Trim();
        entity.InventoryTransferPrefix = request.InventoryTransferPrefix.Trim();
        entity.ReceiptPrefix = request.ReceiptPrefix.Trim();
        entity.PaymentPrefix = request.PaymentPrefix.Trim();
        entity.DocumentSequenceDigits = request.DocumentSequenceDigits;
        entity.IncludeYearInDocumentNumber = request.IncludeYearInDocumentNumber;
        entity.ShowCompanyLogoOnInvoices = request.ShowCompanyLogoOnInvoices;
        entity.ShowCompanyAddressOnInvoices = request.ShowCompanyAddressOnInvoices;
        entity.ShowCompanyPhoneOnInvoices = request.ShowCompanyPhoneOnInvoices;
        entity.ShowTaxNumberOnInvoices = request.ShowTaxNumberOnInvoices;
        entity.ShowBatchAndExpiryOnInvoices = request.ShowBatchAndExpiryOnInvoices;
        entity.InvoicePaperSize = request.InvoicePaperSize;
        entity.InvoiceHeaderTextAr = TrimOrNull(request.InvoiceHeaderTextAr);
        entity.InvoiceHeaderTextEn = TrimOrNull(request.InvoiceHeaderTextEn);
        entity.InvoiceFooterTextAr = TrimOrNull(request.InvoiceFooterTextAr);
        entity.InvoiceFooterTextEn = TrimOrNull(request.InvoiceFooterTextEn);

        entity.AllowNegativeStock = request.AllowNegativeStock;
        entity.EnableMinimumStockAlerts = request.EnableMinimumStockAlerts;
        entity.DefaultMinimumStockThreshold = decimal.Round(request.DefaultMinimumStockThreshold, 4, MidpointRounding.AwayFromZero);
        entity.EnableExpiryNotifications = request.EnableExpiryNotifications;
        entity.ExpiryWarningDays = request.ExpiryWarningDays;
        entity.ExpiryPolicy = request.ExpiryPolicy;

        entity.NotifyLowStock = request.NotifyLowStock;
        entity.NotifyNearExpiry = request.NotifyNearExpiry;
        entity.NotifyOverdueCustomerBalance = request.NotifyOverdueCustomerBalance;
        entity.NotifyOverdueSupplierPayable = request.NotifyOverdueSupplierPayable;
        entity.NotifyPendingApprovals = request.NotifyPendingApprovals;
        entity.NearExpiryReminderDays = request.NearExpiryReminderDays;
        entity.OverdueBalanceReminderDays = request.OverdueBalanceReminderDays;
        entity.NotificationRefreshMinutes = request.NotificationRefreshMinutes;
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static object CreateAuditSnapshot(SystemSetting s) => new
    {
        s.CompanyNameAr,
        s.CompanyNameEn,
        HasLogo = s.LogoBytes is { Length: > 0 },
        LogoBytesLength = s.LogoBytes?.Length ?? 0,
        s.LogoContentType,
        s.TaxRegistrationNumber,
        s.CurrencyCode,
        s.CurrencyDecimalPlaces,
        s.CurrencySymbolPosition,
        s.FinancialYearMode,
        s.FinancialYearStartDate,
        s.FinancialYearEndDate,
        s.IsTaxEnabled,
        s.DefaultTaxRate,
        s.PricesIncludeTax,
        s.DefaultLanguage,
        s.DateFormat,
        s.BusinessTimeZoneId,
        s.NumberFormatMode,
        s.DocumentOutputLanguage,
        s.DefaultPageSize,
        s.SalesInvoicePrefix,
        s.AllowNegativeStock,
        s.DefaultMinimumStockThreshold,
        s.ExpiryWarningDays,
        s.ExpiryPolicy,
        s.NotifyLowStock,
        s.NotifyNearExpiry,
        s.NotifyOverdueCustomerBalance,
        s.NotifyOverdueSupplierPayable,
        s.NotifyPendingApprovals
    };

    private static SystemSettingsDto MapToDto(SystemSetting s)
    {
        BusinessTimeZoneResolver.ResolveOrThrow(s.BusinessTimeZoneId);
        var (startDate, endDate) = s.ResolveFinancialYearPeriod();
        var logoBase64 = s.LogoBytes is { Length: > 0 } ? Convert.ToBase64String(s.LogoBytes) : null;

        return new SystemSettingsDto(
            s.Id,
            s.CompanyNameAr,
            s.CompanyNameEn,
            logoBase64,
            s.LogoContentType,
            s.CompanyAddressAr,
            s.CompanyAddressEn,
            s.PrimaryPhone,
            s.SecondaryPhone,
            s.Email,
            s.Website,
            s.TaxRegistrationNumber,
            s.CurrencyCode,
            s.CurrencyNameAr,
            s.CurrencyNameEn,
            s.CurrencySymbol,
            s.CurrencyDecimalPlaces,
            s.CurrencySymbolPosition,
            s.FinancialYearMode,
            startDate,
            endDate,
            s.IsTaxEnabled,
            s.DefaultTaxRate,
            s.PricesIncludeTax,
            s.DefaultLanguage,
            s.DateFormat,
            s.NumberFormatMode,
            s.DocumentOutputLanguage,
            s.DefaultPageSize,
            s.CompactTables,
            s.ShowDashboardSummary,
            s.SalesInvoicePrefix,
            s.PurchaseInvoicePrefix,
            s.SalesReturnPrefix,
            s.PurchaseReturnPrefix,
            s.InventoryTransferPrefix,
            s.ReceiptPrefix,
            s.PaymentPrefix,
            s.DocumentSequenceDigits,
            s.IncludeYearInDocumentNumber,
            s.ShowCompanyLogoOnInvoices,
            s.ShowCompanyAddressOnInvoices,
            s.ShowCompanyPhoneOnInvoices,
            s.ShowTaxNumberOnInvoices,
            s.ShowBatchAndExpiryOnInvoices,
            s.InvoicePaperSize,
            s.InvoiceHeaderTextAr,
            s.InvoiceHeaderTextEn,
            s.InvoiceFooterTextAr,
            s.InvoiceFooterTextEn,
            s.AllowNegativeStock,
            s.EnableMinimumStockAlerts,
            s.DefaultMinimumStockThreshold,
            s.EnableExpiryNotifications,
            s.ExpiryWarningDays,
            s.ExpiryPolicy,
            s.NotifyLowStock,
            s.NotifyNearExpiry,
            s.NotifyOverdueCustomerBalance,
            s.NotifyOverdueSupplierPayable,
            s.NotifyPendingApprovals,
            s.NearExpiryReminderDays,
            s.OverdueBalanceReminderDays,
            s.NotificationRefreshMinutes,
            s.RowVersion,
            s.BusinessTimeZoneId);
    }

    private static RuntimeSettingsDto MapToRuntimeDto(SystemSetting s)
    {
        BusinessTimeZoneResolver.ResolveOrThrow(s.BusinessTimeZoneId);
        var (startDate, endDate) = s.ResolveFinancialYearPeriod();
        var logoBase64 = s.LogoBytes is { Length: > 0 } ? Convert.ToBase64String(s.LogoBytes) : null;

        return new RuntimeSettingsDto(
            s.CompanyNameAr,
            s.CompanyNameEn,
            logoBase64,
            s.LogoContentType,
            s.CompanyAddressAr,
            s.CompanyAddressEn,
            s.PrimaryPhone,
            s.SecondaryPhone,
            s.TaxRegistrationNumber,
            s.CurrencyCode,
            s.CurrencySymbol,
            s.CurrencyDecimalPlaces,
            s.CurrencySymbolPosition,
            s.FinancialYearMode,
            startDate,
            endDate,
            s.IsTaxEnabled,
            s.DefaultTaxRate,
            s.ResolveEffectiveTaxRate(),
            s.PricesIncludeTax,
            s.DefaultLanguage,
            s.DateFormat,
            s.NumberFormatMode,
            s.DocumentOutputLanguage,
            s.DefaultPageSize,
            s.CompactTables,
            s.ShowDashboardSummary,
            s.SalesInvoicePrefix,
            s.PurchaseInvoicePrefix,
            s.SalesReturnPrefix,
            s.PurchaseReturnPrefix,
            s.InventoryTransferPrefix,
            s.ReceiptPrefix,
            s.PaymentPrefix,
            s.DocumentSequenceDigits,
            s.IncludeYearInDocumentNumber,
            s.ShowCompanyLogoOnInvoices,
            s.ShowCompanyAddressOnInvoices,
            s.ShowCompanyPhoneOnInvoices,
            s.ShowTaxNumberOnInvoices,
            s.ShowBatchAndExpiryOnInvoices,
            s.InvoicePaperSize,
            s.InvoiceHeaderTextAr,
            s.InvoiceHeaderTextEn,
            s.InvoiceFooterTextAr,
            s.InvoiceFooterTextEn,
            s.AllowNegativeStock,
            s.EnableMinimumStockAlerts,
            s.DefaultMinimumStockThreshold,
            s.EnableExpiryNotifications,
            s.ExpiryWarningDays,
            s.ExpiryPolicy,
            s.NotifyLowStock,
            s.NotifyNearExpiry,
            s.NotifyOverdueCustomerBalance,
            s.NotifyOverdueSupplierPayable,
            s.NotifyPendingApprovals,
            s.NearExpiryReminderDays,
            s.OverdueBalanceReminderDays,
            s.NotificationRefreshMinutes,
            s.BusinessTimeZoneId);
    }
}
