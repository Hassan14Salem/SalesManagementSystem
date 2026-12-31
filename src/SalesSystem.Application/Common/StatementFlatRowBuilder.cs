using SalesSystem.Contracts.Common;

namespace SalesSystem.Application.Common;

public sealed record StatementItemDetailInput(
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string UnitNameAr,
    string UnitNameEn,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineDiscountAmount,
    decimal TaxRate,
    decimal LineTaxAmount,
    decimal LineNetAmount);

public sealed record StatementDocumentInput(
    long DocumentId,
    DateTimeOffset TransactionDateUtc,
    string DocumentNumber,
    string TransactionTypeCode,
    string DescriptionAr,
    string DescriptionEn,
    bool IsReversal,
    decimal AuthoritativeDocumentTotal,
    decimal HeaderDiscountAmount,
    decimal DocumentTaxAmount,
    decimal Debit,
    decimal Credit,
    decimal NormalBalanceAfter,
    decimal RefundBalanceAfter,
    string? Notes,
    IReadOnlyList<StatementItemDetailInput>? Items = null);

/// <summary>
/// Pure shared row builder that flattens Customer and Supplier statement documents
/// into a uniform tabular structure suitable for UI, Print, PDF, and Excel.
/// Preserves:
///   - Authoritative document totals (never sums item lines to replace GrandTotal / TotalReturnAmount).
///   - Single balance update per financial document (after the final item row).
///   - Separate normal Receivable/Payable and Refund Payable/Receivable balances.
///   - Null Debit/Credit on Item, OpeningBalance, and ClosingBalance rows to avoid Excel double-counting.
/// </summary>
public static class StatementFlatRowBuilder
{
    public static IReadOnlyList<StatementFlatRowDto> BuildStatement(
        decimal openingNormalBalance,
        decimal openingRefundBalance,
        decimal closingNormalBalance,
        decimal closingRefundBalance,
        IReadOnlyList<StatementDocumentInput> documents,
        DateTimeOffset? periodStartUtc = null,
        DateTimeOffset? periodEndUtc = null)
    {
        var rows = new List<StatementFlatRowDto>(documents.Count + 2)
        {
            new(
                RowType: StatementRowType.OpeningBalance,
                DocumentId: null,
                DocumentNumber: null,
                TransactionDateUtc: periodStartUtc,
                TransactionTypeCode: nameof(StatementRowType.OpeningBalance),
                DescriptionAr: "الرصيد الافتتاحي",
                DescriptionEn: "Opening Balance",
                IsReversal: false,
                BalanceAfter: Round4(openingNormalBalance),
                RefundBalanceAfter: Round4(openingRefundBalance))
        };

        rows.AddRange(BuildDocumentRows(documents));

        rows.Add(new StatementFlatRowDto(
            RowType: StatementRowType.ClosingBalance,
            DocumentId: null,
            DocumentNumber: null,
            TransactionDateUtc: periodEndUtc,
            TransactionTypeCode: nameof(StatementRowType.ClosingBalance),
            DescriptionAr: "الرصيد الختامي",
            DescriptionEn: "Closing Balance",
            IsReversal: false,
            BalanceAfter: Round4(closingNormalBalance),
            RefundBalanceAfter: Round4(closingRefundBalance)));

        return rows;
    }

    public static IReadOnlyList<StatementFlatRowDto> BuildDocumentRows(
        IReadOnlyList<StatementDocumentInput> documents)
    {
        var ordered = documents
            .OrderBy(d => d.TransactionDateUtc)
            .ThenBy(d => d.DocumentId)
            .ToList();

        var rows = new List<StatementFlatRowDto>();

        foreach (var doc in ordered)
        {
            if (doc.Items is { Count: > 0 })
            {
                // 1. One flat row per item — NO financial debit/credit or balance values
                foreach (var item in doc.Items)
                {
                    rows.Add(new StatementFlatRowDto(
                        RowType: StatementRowType.Item,
                        DocumentId: doc.DocumentId,
                        DocumentNumber: doc.DocumentNumber,
                        TransactionDateUtc: doc.TransactionDateUtc,
                        TransactionTypeCode: doc.TransactionTypeCode,
                        DescriptionAr: doc.DescriptionAr,
                        DescriptionEn: doc.DescriptionEn,
                        IsReversal: doc.IsReversal,
                        ProductCode: item.ProductCode,
                        ProductNameAr: item.ProductNameAr,
                        ProductNameEn: item.ProductNameEn,
                        UnitNameAr: item.UnitNameAr,
                        UnitNameEn: item.UnitNameEn,
                        Quantity: item.Quantity,
                        UnitPrice: Round4(item.UnitPrice),
                        LineDiscountAmount: Round4(item.LineDiscountAmount),
                        TaxRate: item.TaxRate,
                        LineTaxAmount: Round4(item.LineTaxAmount),
                        LineTotal: Round4(item.LineNetAmount)));
                }

                // 2. Single authoritative DocumentTotal row immediately after the final item
                rows.Add(new StatementFlatRowDto(
                    RowType: StatementRowType.DocumentTotal,
                    DocumentId: doc.DocumentId,
                    DocumentNumber: doc.DocumentNumber,
                    TransactionDateUtc: doc.TransactionDateUtc,
                    TransactionTypeCode: doc.TransactionTypeCode,
                    DescriptionAr: $"إجمالي {doc.DescriptionAr}",
                    DescriptionEn: $"{doc.DescriptionEn} Total",
                    IsReversal: doc.IsReversal,
                    HeaderDiscountAmount: doc.HeaderDiscountAmount != 0m ? Round4(doc.HeaderDiscountAmount) : null,
                    DocumentTaxAmount: doc.DocumentTaxAmount != 0m ? Round4(doc.DocumentTaxAmount) : null,
                    DocumentTotal: Round4(doc.AuthoritativeDocumentTotal),
                    Debit: Round4(doc.Debit),
                    Credit: Round4(doc.Credit),
                    BalanceAfter: Round4(doc.NormalBalanceAfter),
                    RefundBalanceAfter: Round4(doc.RefundBalanceAfter),
                    Notes: doc.Notes));
            }
            else
            {
                // Single-row non-item transaction (receipt, collection, payment, refund, opening, reversal)
                rows.Add(new StatementFlatRowDto(
                    RowType: StatementRowType.Transaction,
                    DocumentId: doc.DocumentId,
                    DocumentNumber: doc.DocumentNumber,
                    TransactionDateUtc: doc.TransactionDateUtc,
                    TransactionTypeCode: doc.TransactionTypeCode,
                    DescriptionAr: doc.DescriptionAr,
                    DescriptionEn: doc.DescriptionEn,
                    IsReversal: doc.IsReversal,
                    DocumentTotal: Round4(doc.AuthoritativeDocumentTotal),
                    Debit: Round4(doc.Debit),
                    Credit: Round4(doc.Credit),
                    BalanceAfter: Round4(doc.NormalBalanceAfter),
                    RefundBalanceAfter: Round4(doc.RefundBalanceAfter),
                    Notes: doc.Notes));
            }
        }

        return rows;
    }

    private static decimal Round4(decimal value) =>
        decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}
