using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;

namespace SalesSystem.Domain.Entities.Settings;

/// <summary>
/// Centralized company and application configuration singleton entity.
/// </summary>
public class SystemSetting : AuditableEntity
{
    public const string SingletonKeyValue = "SYSTEM";
    public const string DefaultBusinessTimeZoneId = "Africa/Cairo";

    public string SingletonKey { get; set; } = SingletonKeyValue;
    public string BusinessTimeZoneId { get; set; } = DefaultBusinessTimeZoneId;

    // 1. Company Information
    public string CompanyNameAr { get; set; } = string.Empty;
    public string CompanyNameEn { get; set; } = string.Empty;
    public byte[]? LogoBytes { get; set; }
    public string? LogoContentType { get; set; }
    public string? CompanyAddressAr { get; set; }
    public string? CompanyAddressEn { get; set; }
    public string? PrimaryPhone { get; set; }
    public string? SecondaryPhone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? TaxRegistrationNumber { get; set; }

    // 2 & 3. Financial & Financial Year Settings
    public string CurrencyCode { get; set; } = "EGP";
    public string CurrencyNameAr { get; set; } = "جنيه مصري";
    public string CurrencyNameEn { get; set; } = "Egyptian Pound";
    public string CurrencySymbol { get; set; } = "EGP";
    public int CurrencyDecimalPlaces { get; set; } = 2;
    public CurrencySymbolPosition CurrencySymbolPosition { get; set; } = CurrencySymbolPosition.AfterAmount;
    public FinancialYearMode FinancialYearMode { get; set; } = FinancialYearMode.Standard;
    public DateOnly FinancialYearStartDate { get; set; }
    public DateOnly FinancialYearEndDate { get; set; }

    // 4. Tax Settings
    public bool IsTaxEnabled { get; set; }
    public decimal DefaultTaxRate { get; set; }
    public bool PricesIncludeTax { get; set; }

    // 5 & 9. Localization & Application Preferences
    public string DefaultLanguage { get; set; } = "ar";
    public string DateFormat { get; set; } = "dd/MM/yyyy";
    public NumberFormatMode NumberFormatMode { get; set; } = NumberFormatMode.Latin;
    public DocumentOutputLanguage DocumentOutputLanguage { get; set; } = DocumentOutputLanguage.FollowUi;
    public int DefaultPageSize { get; set; } = 20;
    public bool CompactTables { get; set; }
    public bool ShowDashboardSummary { get; set; } = true;

    // 6. Invoice Settings
    public string SalesInvoicePrefix { get; set; } = "INV-";
    public string PurchaseInvoicePrefix { get; set; } = "PUR-";
    public string SalesReturnPrefix { get; set; } = "SR-";
    public string PurchaseReturnPrefix { get; set; } = "PR-";
    public string InventoryTransferPrefix { get; set; } = "TRN-";
    public string ReceiptPrefix { get; set; } = "REC-";
    public string PaymentPrefix { get; set; } = "PAY-";
    public string GoodsReceiptPrefix { get; set; } = "GR-";
    public string GoodsIssuePrefix { get; set; } = "GI-";
    public string StockAdjustmentPrefix { get; set; } = "ADJ-";
    public string ExpensePrefix { get; set; } = "EXP-";
    public string VehicleExpensePrefix { get; set; } = "VEXP-";
    public decimal DefaultVehicleWeeklyCustodyAmount { get; set; } = 1000m;
    public string? BackupDirectoryPath { get; set; }
    public int DocumentSequenceDigits { get; set; } = 6;
    public bool IncludeYearInDocumentNumber { get; set; } = true;
    public bool ShowCompanyLogoOnInvoices { get; set; } = true;
    public bool ShowCompanyAddressOnInvoices { get; set; } = true;
    public bool ShowCompanyPhoneOnInvoices { get; set; } = true;
    public bool ShowTaxNumberOnInvoices { get; set; } = true;
    public bool ShowBatchAndExpiryOnInvoices { get; set; } = true;
    public InvoicePaperSize InvoicePaperSize { get; set; } = InvoicePaperSize.A4;
    public string? InvoiceHeaderTextAr { get; set; }
    public string? InvoiceHeaderTextEn { get; set; }
    public string? InvoiceFooterTextAr { get; set; }
    public string? InvoiceFooterTextEn { get; set; }

    // 7. Inventory Settings
    public bool AllowNegativeStock { get; set; }
    public bool EnableMinimumStockAlerts { get; set; } = true;
    public decimal DefaultMinimumStockThreshold { get; set; } = 5.0000m;
    public bool EnableExpiryNotifications { get; set; } = true;
    public int ExpiryWarningDays { get; set; } = 30;
    public ProductExpiryPolicy ExpiryPolicy { get; set; } = ProductExpiryPolicy.WarnAndAllow;

    // 8. Notification Settings
    public bool EnableInventoryNotifications { get; set; } = true;
    public bool EnableCustomerFinancialNotifications { get; set; } = true;
    public bool EnableSupplierFinancialNotifications { get; set; } = true;
    public bool EnableBackupNotifications { get; set; } = true;

    public bool NotifyLowStock { get; set; } = true;
    public bool NotifyStockBelowMinimum { get; set; } = true;
    public bool NotifyStockZero { get; set; } = true;
    public bool NotifyNearExpiry { get; set; } = true;
    public bool NotifyProductNearExpiration { get; set; } = true;
    public bool NotifyProductExpired { get; set; } = true;

    public bool NotifyOverdueCustomerBalance { get; set; } = true;
    public bool NotifyCustomerPaymentOverdue { get; set; } = true;
    public bool NotifyCustomerPaymentDueSoon { get; set; } = true;
    public bool NotifyCustomerCreditLimitWarning { get; set; } = true;
    public int CustomerPaymentDueSoonDays { get; set; } = 3;

    public bool NotifyOverdueSupplierPayable { get; set; } = true;
    public bool NotifySupplierPaymentDue { get; set; } = true;
    public bool NotifySupplierPayableReminder { get; set; } = true;
    public int SupplierPaymentDueSoonDays { get; set; } = 3;

    public bool NotifyBackupReminder { get; set; } = true;
    public int BackupReminderDays { get; set; } = 7;
    public DateTimeOffset? LastBackupAtUtc { get; set; }

    public bool NotifyPendingApprovals { get; set; } = true;
    public int NearExpiryReminderDays { get; set; } = 30;
    public int OverdueBalanceReminderDays { get; set; } = 15;
    public int NotificationRefreshMinutes { get; set; } = 15;

    public static SystemSetting CreateDefault(int activeYear)
    {
        var year = Math.Clamp(activeYear, 2000, 2100);
        return new SystemSetting
        {
            SingletonKey = SingletonKeyValue,
            BusinessTimeZoneId = DefaultBusinessTimeZoneId,
            CompanyNameAr = "الشركة التجارية",
            CompanyNameEn = "Commercial Trading Co.",
            CurrencyCode = "EGP",
            CurrencyNameAr = "جنيه مصري",
            CurrencyNameEn = "Egyptian Pound",
            CurrencySymbol = "EGP",
            CurrencyDecimalPlaces = 2,
            CurrencySymbolPosition = CurrencySymbolPosition.AfterAmount,
            FinancialYearMode = FinancialYearMode.Standard,
            FinancialYearStartDate = new DateOnly(year, 1, 1),
            FinancialYearEndDate = new DateOnly(year, 12, 31),
            IsTaxEnabled = false,
            DefaultTaxRate = 0.00m,
            PricesIncludeTax = false,
            DefaultLanguage = "ar",
            DateFormat = "dd/MM/yyyy",
            NumberFormatMode = NumberFormatMode.Latin,
            DocumentOutputLanguage = DocumentOutputLanguage.FollowUi,
            DefaultPageSize = 20,
            CompactTables = false,
            ShowDashboardSummary = true,
            SalesInvoicePrefix = "INV-",
            PurchaseInvoicePrefix = "PUR-",
            SalesReturnPrefix = "SR-",
            PurchaseReturnPrefix = "PR-",
            InventoryTransferPrefix = "TRN-",
            ReceiptPrefix = "REC-",
            PaymentPrefix = "PAY-",
            GoodsReceiptPrefix = "GR-",
            GoodsIssuePrefix = "GI-",
            StockAdjustmentPrefix = "ADJ-",
            ExpensePrefix = "EXP-",
            VehicleExpensePrefix = "VEXP-",
            DefaultVehicleWeeklyCustodyAmount = 1000m,
            BackupDirectoryPath = null,
            DocumentSequenceDigits = 6,
            IncludeYearInDocumentNumber = true,
            ShowCompanyLogoOnInvoices = true,
            ShowCompanyAddressOnInvoices = true,
            ShowCompanyPhoneOnInvoices = true,
            ShowTaxNumberOnInvoices = true,
            ShowBatchAndExpiryOnInvoices = true,
            InvoicePaperSize = InvoicePaperSize.A4,
            AllowNegativeStock = false,
            EnableMinimumStockAlerts = true,
            DefaultMinimumStockThreshold = 5.0000m,
            EnableExpiryNotifications = true,
            ExpiryWarningDays = 30,
            ExpiryPolicy = ProductExpiryPolicy.WarnAndAllow,
            EnableInventoryNotifications = true,
            EnableCustomerFinancialNotifications = true,
            EnableSupplierFinancialNotifications = true,
            EnableBackupNotifications = true,
            NotifyLowStock = true,
            NotifyStockBelowMinimum = true,
            NotifyStockZero = true,
            NotifyNearExpiry = true,
            NotifyProductNearExpiration = true,
            NotifyProductExpired = true,
            NotifyOverdueCustomerBalance = true,
            NotifyCustomerPaymentOverdue = true,
            NotifyCustomerPaymentDueSoon = true,
            NotifyCustomerCreditLimitWarning = true,
            CustomerPaymentDueSoonDays = 3,
            NotifyOverdueSupplierPayable = true,
            NotifySupplierPaymentDue = true,
            NotifySupplierPayableReminder = true,
            SupplierPaymentDueSoonDays = 3,
            NotifyBackupReminder = true,
            BackupReminderDays = 7,
            LastBackupAtUtc = null,
            NotifyPendingApprovals = true,
            NearExpiryReminderDays = 30,
            OverdueBalanceReminderDays = 15,
            NotificationRefreshMinutes = 15
        };
    }

    /// <summary>
    /// Enforces financial year boundaries: Standard snaps strictly to Jan 1 - Dec 31;
    /// Custom requires EndDate after StartDate within a single configurable period.
    /// </summary>
    public void ConfigureFinancialYear(FinancialYearMode mode, DateOnly startDate, DateOnly endDate)
    {
        if (mode == FinancialYearMode.Standard)
        {
            var year = startDate.Year;
            FinancialYearMode = FinancialYearMode.Standard;
            FinancialYearStartDate = new DateOnly(year, 1, 1);
            FinancialYearEndDate = new DateOnly(year, 12, 31);
            return;
        }

        if (endDate <= startDate)
            throw new DomainException("Financial year end date must be after start date.");

        if (endDate.DayNumber - startDate.DayNumber > 731)
            throw new DomainException("Custom financial year cannot exceed 24 months.");

        FinancialYearMode = FinancialYearMode.Custom;
        FinancialYearStartDate = startDate;
        FinancialYearEndDate = endDate;
    }

    public (DateOnly StartDate, DateOnly EndDate) ResolveFinancialYearPeriod() =>
        FinancialYearMode == FinancialYearMode.Standard
            ? (new DateOnly(FinancialYearStartDate.Year, 1, 1), new DateOnly(FinancialYearStartDate.Year, 12, 31))
            : (FinancialYearStartDate, FinancialYearEndDate);

    public decimal ResolveEffectiveTaxRate() => IsTaxEnabled ? DefaultTaxRate : 0.00m;
}
