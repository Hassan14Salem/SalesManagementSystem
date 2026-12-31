namespace SalesSystem.Contracts.Common;

/// <summary>
/// Explicit row classification for flat tabular Statement of Account output
/// across UI, Print, PDF, and Excel (prevents misleading Excel SUM aggregation).
/// </summary>
public enum StatementRowType
{
    OpeningBalance = 1,
    Item = 2,
    DocumentTotal = 3,
    Transaction = 4,
    ClosingBalance = 5
}

/// <summary>
/// Flat row DTO shared by Customer Statement (Sales) and Supplier Statement (Purchasing).
/// Financial columns (Debit, Credit, DocumentTotal, BalanceAfter, RefundBalanceAfter)
/// are intentionally null on Item rows so Excel SUM formulas never double-count.
/// Normal Receivable/Payable balance and Refund Payable/Receivable balance are ALWAYS kept separate.
/// </summary>
public sealed record StatementFlatRowDto(
    StatementRowType RowType,
    long? DocumentId,
    string? DocumentNumber,
    DateTimeOffset? TransactionDateUtc,
    string TransactionTypeCode,
    string DescriptionAr,
    string DescriptionEn,
    bool IsReversal,
    // Item-level fields (populated ONLY on StatementRowType.Item rows)
    string? ProductCode = null,
    string? ProductNameAr = null,
    string? ProductNameEn = null,
    string? UnitNameAr = null,
    string? UnitNameEn = null,
    decimal? Quantity = null,
    decimal? UnitPrice = null,
    decimal? LineDiscountAmount = null,
    decimal? TaxRate = null,
    decimal? LineTaxAmount = null,
    decimal? LineTotal = null,
    // Document header adjustments (populated on StatementRowType.DocumentTotal rows when applicable)
    decimal? HeaderDiscountAmount = null,
    decimal? DocumentTaxAmount = null,
    // Authoritative financial fields (NULL on Item rows; Debit/Credit NULL on Opening/Closing rows)
    decimal? DocumentTotal = null,
    decimal? Debit = null,
    decimal? Credit = null,
    decimal? BalanceAfter = null,
    decimal? RefundBalanceAfter = null,
    string? Notes = null);
