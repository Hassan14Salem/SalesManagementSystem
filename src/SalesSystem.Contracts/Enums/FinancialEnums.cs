namespace SalesSystem.Contracts.Enums;

public enum FinancialTransactionDirection
{
    Inflow = 1,
    Outflow = 2
}

public enum FinancialTransactionType
{
    OpeningBalance = 1,
    CustomerCollection = 2,
    SalesReceipt = 3,
    SupplierPayment = 4,
    ExpensePayment = 5,
    CustomerRefund = 6,
    SupplierRefund = 7,
    AdjustmentIn = 8,
    AdjustmentOut = 9,
    AccountTransfer = 10,
    Reversal = 11,
    CustodyDisbursement = 12,
    CustodySupplement = 13,
    CustodyReturn = 14,
    VehicleExpenseSettlement = 15
}

public enum FinancialVoucherType
{
    CustomerCollection = 1,
    CustomerRefund = 2,
    SupplierRefund = 3,
    ExpensePayment = 4,
    TreasuryOpeningBalance = 5,
    CustomerOpeningBalance = 6,
    SupplierOpeningBalance = 7,
    Adjustment = 8,
    AccountTransfer = 9
}

public enum FinancialExpenseCategory
{
    Rent = 1,
    Utilities = 2,
    Salaries = 3,
    Marketing = 4,
    Maintenance = 5,
    Transportation = 6,
    Administrative = 7,
    Other = 8,
    Incentives = 9
}
