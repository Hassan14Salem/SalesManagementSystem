using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Sales;

public sealed record CustomerCreditStatusDto(
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    decimal CreditLimit,
    bool HasUnlimitedCredit,
    decimal ReceivableBalance,
    decimal RefundPayableBalance,
    decimal? RemainingAvailableCredit);

public sealed record SalesInvoiceDefaultsDto(
    int? DefaultWarehouseId,
    string? DefaultWarehouseNameAr,
    string? DefaultWarehouseNameEn,
    decimal EffectiveTaxRate,
    bool IsTaxEnabled);

public sealed record SalesInvoiceLineRequest(
    int ProductId,
    int? ProductBatchId,
    int UnitId,
    decimal Quantity,
    decimal UnitPrice,
    DiscountType DiscountType,
    decimal DiscountValue,
    string? Notes);

public sealed record SalesInvoiceExpenseRequest(
    SalesExpenseType ExpenseType,
    string Description,
    decimal Amount);

public sealed record CreateSalesInvoiceRequest(
    int CustomerId,
    int? SalesRepresentativeId,
    int WarehouseId,
    string? InvoiceNumber,
    DateOnly InvoiceDate,
    DiscountType HeaderDiscountType,
    decimal HeaderDiscountValue,
    decimal? TaxRateOverride,
    SalesPaymentType PaymentType,
    decimal PaidAmount,
    PaymentMethod? PaymentMethod,
    PaymentAccountType? PaymentAccountType,
    string? BankAccountName,
    string? PaymentReference,
    string? Notes,
    IReadOnlyList<SalesInvoiceLineRequest> Lines,
    IReadOnlyList<SalesInvoiceExpenseRequest> Expenses,
    int? BankAccountId = null);

public sealed record UpdateSalesInvoiceRequest(
    int CustomerId,
    int? SalesRepresentativeId,
    int WarehouseId,
    DateOnly InvoiceDate,
    DiscountType HeaderDiscountType,
    decimal HeaderDiscountValue,
    decimal? TaxRateOverride,
    SalesPaymentType PaymentType,
    decimal PaidAmount,
    PaymentMethod? PaymentMethod,
    PaymentAccountType? PaymentAccountType,
    string? BankAccountName,
    string? PaymentReference,
    string? Notes,
    byte[] RowVersion,
    IReadOnlyList<SalesInvoiceLineRequest> Lines,
    IReadOnlyList<SalesInvoiceExpenseRequest> Expenses,
    int? BankAccountId = null);

public sealed record SalesInvoiceLineDto(
    int Id,
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    int? ProductBatchId,
    string? BatchNumber,
    int UnitId,
    string UnitNameAr,
    string UnitNameEn,
    decimal Quantity,
    decimal BaseQuantity,
    decimal ReturnedBaseQuantity,
    decimal RemainingReturnableBaseQuantity,
    decimal UnitPrice,
    DiscountType DiscountType,
    decimal DiscountValue,
    decimal DiscountAmount,
    decimal LineNetAmount,
    decimal UnitCostAtSale,
    decimal TotalCostAtSale,
    decimal LineProfitAtSale,
    string? Notes);

public sealed record SalesInvoiceExpenseDto(
    int Id,
    SalesExpenseType ExpenseType,
    string Description,
    decimal Amount);

public sealed record SalesInvoiceDto(
    int Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    DocumentStatus Status,
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    int? SalesRepresentativeId,
    string? SalesRepresentativeNameAr,
    string? SalesRepresentativeNameEn,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    SalesPaymentType PaymentType,
    decimal GoodsSubtotal,
    decimal HeaderDiscountAmount,
    decimal NetGoodsTotal,
    decimal TotalSellingExpenses,
    decimal TaxRate,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal RemainingAmount,
    decimal TotalCostOfGoodsSold,
    decimal ReturnedSubtotalAmount,
    decimal ReturnedTotalAmount,
    decimal ReturnedCostOfGoodsSold,
    decimal NetHistoricalProfit,
    int LineCount,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion);

public sealed record SalesInvoiceDetailDto(
    int Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    DocumentStatus Status,
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    int? SalesRepresentativeId,
    string? SalesRepresentativeNameAr,
    string? SalesRepresentativeNameEn,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    SalesPaymentType PaymentType,
    decimal GoodsSubtotal,
    DiscountType HeaderDiscountType,
    decimal HeaderDiscountValue,
    decimal HeaderDiscountAmount,
    decimal NetGoodsTotal,
    decimal TotalSellingExpenses,
    decimal TaxRate,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal RemainingAmount,
    decimal TotalCostOfGoodsSold,
    decimal ReturnedSubtotalAmount,
    decimal ReturnedTaxAmount,
    decimal ReturnedTotalAmount,
    decimal ReturnedCostOfGoodsSold,
    decimal NetHistoricalProfit,
    PaymentMethod? PaymentMethod,
    PaymentAccountType? PaymentAccountType,
    string? BankAccountName,
    string? PaymentReference,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion,
    IReadOnlyList<SalesInvoiceLineDto> Lines,
    IReadOnlyList<SalesInvoiceExpenseDto> Expenses,
    int? BankAccountId = null);

public sealed class SalesInvoiceFilterRequest : PagedRequest
{
    public int? CustomerId { get; init; }
    public int? SalesRepresentativeId { get; init; }
    public int? WarehouseId { get; init; }
    public DocumentStatus? Status { get; init; }
    public SalesPaymentType? PaymentType { get; init; }
    public bool OpenRemainingOnly { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record SalesInvoiceLineSummaryInput(
    decimal Quantity,
    decimal UnitPrice,
    DiscountType DiscountType,
    decimal DiscountValue);

public sealed record SalesInvoiceExpenseSummaryInput(
    decimal Amount);

public sealed record CalculateSalesInvoiceSummaryRequest(
    DiscountType HeaderDiscountType,
    decimal HeaderDiscountValue,
    decimal? TaxRateOverride,
    SalesPaymentType PaymentType,
    decimal PaidAmount,
    IReadOnlyList<SalesInvoiceLineSummaryInput> Lines,
    IReadOnlyList<SalesInvoiceExpenseSummaryInput> Expenses);

public sealed record InvoiceFinancialSummaryDto(
    decimal GoodsSubtotal,
    decimal LineDiscounts,
    decimal HeaderDiscountAmount,
    decimal TotalDiscount,
    decimal NetGoodsTotal,
    decimal TotalSellingExpenses,
    decimal TaxRate,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal RemainingAmount);

// Sales Returns
public sealed record SalesReturnLineRequest(
    int SalesInvoiceLineId,
    decimal Quantity,
    StockStatus StockStatus,
    string? Reason,
    string? Notes);

public sealed record CreateSalesReturnRequest(
    int SalesInvoiceId,
    int? ReturnWarehouseId,
    string? ReturnNumber,
    DateOnly ReturnDate,
    string Reason,
    string? Notes,
    IReadOnlyList<SalesReturnLineRequest> Lines);

public sealed record SalesReturnLineDto(
    int Id,
    int SalesInvoiceLineId,
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    int? ProductBatchId,
    string? BatchNumber,
    int UnitId,
    string UnitNameAr,
    string UnitNameEn,
    decimal Quantity,
    decimal BaseQuantity,
    decimal UnitPrice,
    decimal TaxRate,
    decimal LineSubtotal,
    decimal LineTotal,
    decimal UnitCostAtSale,
    decimal LineReturnedCost,
    StockStatus StockStatus,
    string? Reason,
    string? Notes);

public sealed record SalesReturnDto(
    int Id,
    string ReturnNumber,
    DateOnly ReturnDate,
    DocumentStatus Status,
    int SalesInvoiceId,
    string OriginalInvoiceNumber,
    int CustomerId,
    string CustomerNameAr,
    string CustomerNameEn,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    decimal Subtotal,
    decimal TaxAmount,
    decimal TotalReturnAmount,
    decimal ReturnedCostOfGoodsSold,
    decimal ReceivableDeductionAmount,
    decimal RefundPayableAmount,
    string Reason,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion);

public sealed record SalesReturnDetailDto(
    int Id,
    string ReturnNumber,
    DateOnly ReturnDate,
    DocumentStatus Status,
    int SalesInvoiceId,
    string OriginalInvoiceNumber,
    int CustomerId,
    string CustomerNameAr,
    string CustomerNameEn,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    decimal Subtotal,
    decimal TaxAmount,
    decimal TotalReturnAmount,
    decimal ReturnedCostOfGoodsSold,
    decimal ReceivableDeductionAmount,
    decimal RefundPayableAmount,
    string Reason,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion,
    IReadOnlyList<SalesReturnLineDto> Lines);

public sealed class SalesReturnFilterRequest : PagedRequest
{
    public int? CustomerId { get; init; }
    public int? SalesInvoiceId { get; init; }
    public DocumentStatus? Status { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

// Customer Balances & Ledger
public sealed record CustomerBalanceDto(
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    decimal CreditLimit,
    bool HasUnlimitedCredit,
    decimal ReceivableBalance,
    decimal RefundPayableBalance,
    decimal? RemainingAvailableCredit,
    decimal NetReceivableBalance);

public sealed class CustomerBalanceFilterRequest : PagedRequest
{
    public bool NonZeroOnly { get; init; }
}

public sealed record CustomerTransactionDto(
    long Id,
    int CustomerId,
    string CustomerNameAr,
    string CustomerNameEn,
    CustomerTransactionType TransactionType,
    decimal Amount,
    decimal ReceivableDelta,
    decimal ReceivableBalanceAfter,
    decimal RefundPayableDelta,
    decimal RefundPayableBalanceAfter,
    string ReferenceNumber,
    bool IsReversal,
    DateTimeOffset TransactionDateUtc,
    string? Username,
    string? Notes,
    string? InvoiceType = null,
    string? InvoiceTypeAr = null,
    string? InvoiceTypeEn = null,
    decimal? PaidAmount = null,
    decimal? InvoiceDebt = null);

public sealed record CustomerFlatStatementDto(
    int? CustomerId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal OpeningReceivableBalance,
    decimal OpeningRefundPayableBalance,
    decimal ClosingReceivableBalance,
    decimal ClosingRefundPayableBalance,
    IReadOnlyList<StatementFlatRowDto> Rows,
    int TotalDocumentCount,
    int PageNumber,
    int PageSize);

public sealed class CustomerTransactionFilterRequest : PagedRequest
{
    public int? CustomerId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}
