namespace SalesSystem.Domain.Entities.SystemOperations;

public enum BackupStatus
{
    InProgress = 1,
    Success = 2,
    Failed = 3
}

public enum FinancialPeriodStatus
{
    Open = 1,
    Closed = 2
}

public enum SystemDocumentType
{
    SalesInvoice = 1,
    PurchaseInvoice = 2,
    SalesReturn = 3,
    PurchaseReturn = 4,
    GoodsReceipt = 5,
    GoodsIssue = 6,
    WarehouseTransfer = 7,
    StockAdjustment = 8,
    Expense = 9,
    ReceiptVoucher = 10,
    PaymentVoucher = 11,
    InventoryOpening = 12,
    FinancialOpening = 13
}
