namespace SalesSystem.Contracts.Enums;

public enum PurchasePaymentType
{
    Cash = 1,
    Credit = 2,
    Partial = 3
}

public enum PaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    Cheque = 3,
    Card = 4
}

public enum PaymentAccountType
{
    MainCashTreasury = 1,
    BankAccount = 2
}

public enum PurchaseExpenseType
{
    Transportation = 1,
    Shipping = 2,
    Loading = 3,
    Unloading = 4,
    Customs = 5,
    Other = 6
}

public enum SupplierTransactionType
{
    PurchaseInvoice = 1,
    SupplierPayment = 2,
    PurchaseReturn = 3,
    InvoiceReversal = 4,
    PaymentReversal = 5,
    ReturnReversal = 6,
    OpeningBalance = 7,
    OpeningBalanceReversal = 8,
    SupplierRefund = 9,
    SupplierRefundReversal = 10
}
