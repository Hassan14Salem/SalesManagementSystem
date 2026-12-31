using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Purchasing;

public sealed record PurchaseInvoiceLineRequest(
    int ProductId,
    int? ProductBatchId,
    int UnitId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? Notes);

public sealed record PurchaseInvoiceExpenseRequest(
    PurchaseExpenseType ExpenseType,
    string Description,
    decimal Amount,
    bool IncludeInInventoryCost = true);

public sealed record CreatePurchaseInvoiceRequest(
    int SupplierId,
    string? InvoiceNumber,
    DateOnly InvoiceDate,
    int WarehouseId,
    decimal HeaderDiscountAmount,
    decimal? TaxRateOverride,
    PurchasePaymentType PaymentType,
    decimal PaidAmount,
    PaymentMethod? PaymentMethod,
    PaymentAccountType? PaymentAccountType,
    string? BankAccountName,
    string? PaymentReference,
    string? Notes,
    IReadOnlyList<PurchaseInvoiceLineRequest> Lines,
    IReadOnlyList<PurchaseInvoiceExpenseRequest> Expenses,
    int? BankAccountId = null);

public sealed record UpdatePurchaseInvoiceRequest(
    int SupplierId,
    DateOnly InvoiceDate,
    int WarehouseId,
    decimal HeaderDiscountAmount,
    decimal? TaxRateOverride,
    PurchasePaymentType PaymentType,
    decimal PaidAmount,
    PaymentMethod? PaymentMethod,
    PaymentAccountType? PaymentAccountType,
    string? BankAccountName,
    string? PaymentReference,
    string? Notes,
    byte[] RowVersion,
    IReadOnlyList<PurchaseInvoiceLineRequest> Lines,
    IReadOnlyList<PurchaseInvoiceExpenseRequest> Expenses,
    int? BankAccountId = null);

public sealed record PurchaseInvoiceLineDto(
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
    decimal DiscountAmount,
    decimal LineNetAmount,
    decimal AllocatedExpenseAmount,
    decimal LandedBaseUnitCost,
    string? Notes);

public sealed record PurchaseInvoiceExpenseDto(
    int Id,
    PurchaseExpenseType ExpenseType,
    string Description,
    decimal Amount,
    bool IncludeInInventoryCost);

public sealed record PurchaseInvoiceDto(
    int Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    DocumentStatus Status,
    int SupplierId,
    string SupplierCode,
    string SupplierNameAr,
    string SupplierNameEn,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    PurchasePaymentType PaymentType,
    decimal GoodsSubtotal,
    decimal HeaderDiscountAmount,
    decimal NetGoodsTotal,
    decimal TotalExpenses,
    decimal EligibleInventoryExpenses,
    decimal TaxRate,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal RemainingAmount,
    int LineCount,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion);

public sealed record PurchaseInvoiceDetailDto(
    int Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    DocumentStatus Status,
    int SupplierId,
    string SupplierCode,
    string SupplierNameAr,
    string SupplierNameEn,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    PurchasePaymentType PaymentType,
    decimal GoodsSubtotal,
    decimal HeaderDiscountAmount,
    decimal NetGoodsTotal,
    decimal TotalExpenses,
    decimal EligibleInventoryExpenses,
    decimal TaxRate,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal RemainingAmount,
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
    IReadOnlyList<PurchaseInvoiceLineDto> Lines,
    IReadOnlyList<PurchaseInvoiceExpenseDto> Expenses,
    int? BankAccountId = null);

public sealed class PurchaseInvoiceFilterRequest : PagedRequest
{
    public int? SupplierId { get; init; }
    public DocumentStatus? Status { get; init; }
    public PurchasePaymentType? PaymentType { get; init; }
    public bool OpenRemainingOnly { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record PurchaseInvoiceLineSummaryInput(
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount);

public sealed record PurchaseInvoiceExpenseSummaryInput(
    decimal Amount,
    bool IncludeInInventoryCost);

public sealed record CalculatePurchaseInvoiceSummaryRequest(
    decimal HeaderDiscountAmount,
    decimal? TaxRateOverride,
    PurchasePaymentType PaymentType,
    decimal PaidAmount,
    IReadOnlyList<PurchaseInvoiceLineSummaryInput> Lines,
    IReadOnlyList<PurchaseInvoiceExpenseSummaryInput> Expenses);

public sealed record PurchaseInvoiceFinancialSummaryDto(
    decimal GoodsSubtotal,
    decimal LineDiscounts,
    decimal HeaderDiscountAmount,
    decimal TotalDiscount,
    decimal NetGoodsTotal,
    decimal TotalExpenses,
    decimal EligibleInventoryExpenses,
    decimal TaxRate,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal RemainingAmount);

// Purchase Returns
public sealed record PurchaseReturnLineRequest(
    int PurchaseInvoiceLineId,
    decimal Quantity,
    StockStatus StockStatus,
    string? Reason,
    string? Notes);

public sealed record CreatePurchaseReturnRequest(
    int PurchaseInvoiceId,
    string? ReturnNumber,
    DateOnly ReturnDate,
    string Reason,
    string? Notes,
    IReadOnlyList<PurchaseReturnLineRequest> Lines);

public sealed record PurchaseReturnLineDto(
    int Id,
    int PurchaseInvoiceLineId,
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
    decimal LineTotal,
    StockStatus StockStatus,
    string? Reason,
    string? Notes);

public sealed record PurchaseReturnDto(
    int Id,
    string ReturnNumber,
    DateOnly ReturnDate,
    DocumentStatus Status,
    int PurchaseInvoiceId,
    string OriginalInvoiceNumber,
    int SupplierId,
    string SupplierNameAr,
    string SupplierNameEn,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    decimal Subtotal,
    decimal TaxAmount,
    decimal TotalReturnAmount,
    decimal PayableDeductionAmount,
    decimal RefundReceivableAmount,
    string Reason,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion);

public sealed record PurchaseReturnDetailDto(
    int Id,
    string ReturnNumber,
    DateOnly ReturnDate,
    DocumentStatus Status,
    int PurchaseInvoiceId,
    string OriginalInvoiceNumber,
    int SupplierId,
    string SupplierNameAr,
    string SupplierNameEn,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    decimal Subtotal,
    decimal TaxAmount,
    decimal TotalReturnAmount,
    decimal PayableDeductionAmount,
    decimal RefundReceivableAmount,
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
    IReadOnlyList<PurchaseReturnLineDto> Lines);

public sealed class PurchaseReturnFilterRequest : PagedRequest
{
    public int? SupplierId { get; init; }
    public int? PurchaseInvoiceId { get; init; }
    public DocumentStatus? Status { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

// Supplier Payments & Balances
public sealed record CreateSupplierPaymentRequest(
    int SupplierId,
    int? PurchaseInvoiceId,
    string? PaymentNumber,
    DateOnly PaymentDate,
    decimal Amount,
    PaymentMethod PaymentMethod,
    PaymentAccountType AccountType,
    string? BankAccountName,
    string? ReferenceNumber,
    string? Notes,
    int? BankAccountId = null);

public sealed record SupplierPaymentDto(
    int Id,
    string PaymentNumber,
    DateOnly PaymentDate,
    DocumentStatus Status,
    int SupplierId,
    string SupplierCode,
    string SupplierNameAr,
    string SupplierNameEn,
    int? PurchaseInvoiceId,
    string? InvoiceNumber,
    decimal Amount,
    PaymentMethod PaymentMethod,
    PaymentAccountType AccountType,
    string? BankAccountName,
    string? ReferenceNumber,
    string? Notes,
    bool IsAutoGeneratedFromInvoice,
    DateTimeOffset CreatedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    byte[] RowVersion,
    int? BankAccountId = null);

public sealed class SupplierPaymentFilterRequest : PagedRequest
{
    public int? SupplierId { get; init; }
    public int? PurchaseInvoiceId { get; init; }
    public DocumentStatus? Status { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public PaymentMethod? PaymentMethod { get; init; }
    public PaymentAccountType? AccountType { get; init; }
    public string? ReferenceNumber { get; init; }
}

public sealed record SupplierPaymentSummaryDto(
    int TotalCount,
    decimal TotalAmount);

public sealed record SupplierBalanceDto(
    int SupplierId,
    string SupplierCode,
    string SupplierNameAr,
    string SupplierNameEn,
    decimal PayableBalance,
    decimal RefundReceivableBalance,
    decimal NetPayableBalance);

public sealed class SupplierBalanceFilterRequest : PagedRequest
{
    public bool NonZeroOnly { get; init; }
}

public sealed record SupplierTransactionDto(
    long Id,
    int SupplierId,
    string SupplierNameAr,
    string SupplierNameEn,
    SupplierTransactionType TransactionType,
    decimal Amount,
    decimal PayableDelta,
    decimal PayableBalanceAfter,
    decimal RefundReceivableDelta,
    decimal RefundReceivableBalanceAfter,
    string ReferenceNumber,
    bool IsReversal,
    DateTimeOffset TransactionDateUtc,
    string? Username,
    string? Notes);

public sealed class SupplierTransactionFilterRequest : PagedRequest
{
    public int? SupplierId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record SupplierFlatStatementDto(
    int? SupplierId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal OpeningPayableBalance,
    decimal OpeningRefundReceivableBalance,
    decimal ClosingPayableBalance,
    decimal ClosingRefundReceivableBalance,
    IReadOnlyList<StatementFlatRowDto> Rows,
    int TotalDocumentCount,
    int PageNumber,
    int PageSize);
