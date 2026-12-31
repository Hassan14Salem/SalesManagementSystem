namespace SalesSystem.Contracts.Enums;

public enum ImportType
{
    Categories = 1,
    Units = 2,
    Warehouses = 3,
    Products = 4,
    Customers = 5,
    Suppliers = 6,
    InventoryOpeningBalance = 7,
    FinancialOpeningBalance = 8
}

public enum ImportJobStatus
{
    Pending = 1,
    Validated = 2,
    Completed = 3,
    Failed = 4
}

public enum FinancialOpeningType
{
    CustomerReceivable = 1,
    SupplierPayable = 2,
    CashTreasury = 3,
    BankAccount = 4
}
