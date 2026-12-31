namespace SalesSystem.Contracts.Enums;

public enum InventoryDocumentType
{
    GoodsReceipt = 1,
    GoodsIssue = 2,
    WarehouseTransfer = 3,
    StockStatusAdjustment = 4,
    OpeningBalance = 5
}

public enum DocumentStatus
{
    Draft = 1,
    Approved = 2,
    Cancelled = 3
}

public enum StockStatus
{
    Available = 1,
    Damaged = 2,
    Expired = 3
}

public enum StockMovementDirection
{
    Inbound = 1,
    Outbound = 2
}

public enum StockReferenceType
{
    GoodsReceipt = 1,
    GoodsIssue = 2,
    WarehouseTransfer = 3,
    StockStatusAdjustment = 4,
    PurchaseInvoice = 5,
    SupplierReturn = 6,
    SalesInvoice = 7,
    CustomerReturn = 8,
    InventoryOpeningBalance = 9,
    FractionalRemainderCorrection = 10
}

public enum TransferDirection
{
    MainToSub = 1,
    SubToMain = 2
}
