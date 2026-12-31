namespace SalesSystem.Contracts.Enums;

public enum SalesPaymentType
{
    Cash = 1,
    Credit = 2,
    Partial = 3
}

public enum DiscountType
{
    FixedAmount = 1,
    Percentage = 2
}

public enum SalesExpenseType
{
    Delivery = 1,
    Transportation = 2,
    Commission = 3,
    Packaging = 4,
    Other = 5
}

public enum CustomerTransactionType
{
    SalesInvoice = 1,
    CustomerReceipt = 2,
    SalesReturn = 3,
    InvoiceReversal = 4,
    ReceiptReversal = 5,
    ReturnReversal = 6,
    OpeningBalance = 7,
    OpeningBalanceReversal = 8,
    CustomerRefund = 9,
    CustomerRefundReversal = 10,
    CustomerCollection = 11,
    CustomerCollectionReversal = 12
}
