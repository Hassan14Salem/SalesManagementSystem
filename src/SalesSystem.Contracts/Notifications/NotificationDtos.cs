namespace SalesSystem.Contracts.Notifications;

public enum NotificationCategory
{
    Inventory = 1,
    CustomerFinancial = 2,
    SupplierFinancial = 3,
    Backup = 4,
    System = 5
}

public enum NotificationType
{
    // Inventory
    StockBelowMinimum = 1,
    StockZero = 2,
    ProductNearExpiration = 3,
    ProductExpired = 4,

    // Customer Financial
    CustomerPaymentOverdue = 5,
    CustomerPaymentDueSoon = 6,
    CustomerCreditLimitWarning = 7,

    // Supplier Financial
    SupplierPaymentDue = 8,
    SupplierPayableReminder = 9,

    // Backup
    BackupReminder = 10,
    BackupWarning = 11,

    // System
    SystemAlert = 12
}

public enum NotificationSeverity
{
    Info = 1,
    Warning = 2,
    Critical = 3
}

public sealed record NotificationDto(
    int Id,
    NotificationCategory Category,
    NotificationType Type,
    NotificationSeverity Severity,
    string TitleAr,
    string TitleEn,
    string DescriptionAr,
    string DescriptionEn,
    DateTimeOffset TimestampUtc,
    int? WarehouseId,
    string? WarehouseNameAr,
    string? WarehouseNameEn,
    string? RequiredPermission,
    int? TargetUserId,
    string? EntityType,
    string? EntityId,
    string? ReferenceNumber,
    bool IsRead,
    DateTimeOffset? ReadAtUtc);

public sealed record NotificationFilterRequest
{
    public NotificationCategory? Category { get; init; }
    public NotificationType? Type { get; init; }
    public NotificationSeverity? Severity { get; init; }
    public bool? IsRead { get; init; }
    public int? WarehouseId { get; init; }
    public string? SearchTerm { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed record NotificationSummaryDto(
    int TotalUnreadCount,
    int InventoryUnreadCount,
    int CustomerFinancialUnreadCount,
    int SupplierFinancialUnreadCount,
    int BackupUnreadCount,
    int CriticalCount);

public sealed record NotificationSettingsDto(
    // Categories
    bool EnableInventoryNotifications,
    bool EnableCustomerFinancialNotifications,
    bool EnableSupplierFinancialNotifications,
    bool EnableBackupNotifications,

    // Inventory Alerts & Thresholds
    bool NotifyStockBelowMinimum,
    bool NotifyStockZero,
    bool NotifyProductNearExpiration,
    bool NotifyProductExpired,
    decimal DefaultMinimumStockThreshold,
    int ExpiryWarningDays,

    // Customer Financial Alerts & Thresholds
    bool NotifyCustomerPaymentOverdue,
    bool NotifyCustomerPaymentDueSoon,
    bool NotifyCustomerCreditLimitWarning,
    int CustomerPaymentDueSoonDays,

    // Supplier Financial Alerts & Thresholds
    bool NotifySupplierPaymentDue,
    bool NotifySupplierPayableReminder,
    int SupplierPaymentDueSoonDays,

    // Backup Alerts & Thresholds
    bool NotifyBackupReminder,
    int BackupReminderDays,
    DateTimeOffset? LastBackupAtUtc,

    // General
    int NotificationRefreshMinutes);

public sealed record UpdateNotificationSettingsRequest(
    bool EnableInventoryNotifications,
    bool EnableCustomerFinancialNotifications,
    bool EnableSupplierFinancialNotifications,
    bool EnableBackupNotifications,

    bool NotifyStockBelowMinimum,
    bool NotifyStockZero,
    bool NotifyProductNearExpiration,
    bool NotifyProductExpired,
    decimal DefaultMinimumStockThreshold,
    int ExpiryWarningDays,

    bool NotifyCustomerPaymentOverdue,
    bool NotifyCustomerPaymentDueSoon,
    bool NotifyCustomerCreditLimitWarning,
    int CustomerPaymentDueSoonDays,

    bool NotifySupplierPaymentDue,
    bool NotifySupplierPayableReminder,
    int SupplierPaymentDueSoonDays,

    bool NotifyBackupReminder,
    int BackupReminderDays,

    int NotificationRefreshMinutes);
