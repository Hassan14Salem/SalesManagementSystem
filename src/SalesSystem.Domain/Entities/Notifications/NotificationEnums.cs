namespace SalesSystem.Domain.Entities.Notifications;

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
