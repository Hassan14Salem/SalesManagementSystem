using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class StatementFlatRowBuilderTests
{
    [Fact]
    public void BuildStatement_MultiItemCustomerInvoiceWithDiscountsAndTax_PreservesAuthoritativeTotalAndSingleBalance()
    {
        var t1 = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

        var docs = new List<StatementDocumentInput>
        {
            // Inserted out of order on purpose to verify ascending sort
            new(
                DocumentId: 2,
                TransactionDateUtc: t2,
                DocumentNumber: "REC-001",
                TransactionTypeCode: "CustomerCollection",
                DescriptionAr: "تحصيل عميل",
                DescriptionEn: "Customer Collection",
                IsReversal: false,
                AuthoritativeDocumentTotal: 1000m,
                HeaderDiscountAmount: 0m,
                DocumentTaxAmount: 0m,
                Debit: 0m,
                Credit: 1000m,
                NormalBalanceAfter: 2740m,
                RefundBalanceAfter: 0m,
                Notes: "Partial cash"),
            new(
                DocumentId: 1,
                TransactionDateUtc: t1,
                DocumentNumber: "INV-002",
                TransactionTypeCode: "SalesInvoice",
                DescriptionAr: "فاتورة مبيعات",
                DescriptionEn: "Sales Invoice",
                IsReversal: false,
                // Items sum to 1,900 + 1,500 = 3,400; header discount = 200 -> 3,200; tax 14% = 448; GrandTotal = 3,740 (example authoritative value)
                AuthoritativeDocumentTotal: 3740m,
                HeaderDiscountAmount: 200m,
                DocumentTaxAmount: 540m,
                Debit: 3740m,
                Credit: 0m,
                NormalBalanceAfter: 3740m,
                RefundBalanceAfter: 0m,
                Notes: null,
                Items:
                [
                    new("PRD-A", "صنف أ", "Product A", "قطعة", "pc", 2m, 1000m, 100m, 0m, 0m, 1900m),
                    new("PRD-B", "صنف ب", "Product B", "قطعة", "pc", 1m, 1500m, 0m, 0m, 0m, 1500m)
                ])
        };

        var rows = StatementFlatRowBuilder.BuildStatement(
            openingNormalBalance: 0m,
            openingRefundBalance: 0m,
            closingNormalBalance: 2740m,
            closingRefundBalance: 0m,
            documents: docs);

        // Expected order: Opening, Item A, Item B, DocumentTotal, Receipt Transaction, Closing
        Assert.Equal(6, rows.Count);
        Assert.Equal(StatementRowType.OpeningBalance, rows[0].RowType);
        Assert.Equal(StatementRowType.Item, rows[1].RowType);
        Assert.Equal(StatementRowType.Item, rows[2].RowType);
        Assert.Equal(StatementRowType.DocumentTotal, rows[3].RowType);
        Assert.Equal(StatementRowType.Transaction, rows[4].RowType);
        Assert.Equal(StatementRowType.ClosingBalance, rows[5].RowType);

        // Item rows repeat DocumentNumber and NEVER carry financial debit/credit/balance values
        foreach (var itemRow in new[] { rows[1], rows[2] })
        {
            Assert.Equal("INV-002", itemRow.DocumentNumber);
            Assert.Null(itemRow.DocumentTotal);
            Assert.Null(itemRow.Debit);
            Assert.Null(itemRow.Credit);
            Assert.Null(itemRow.BalanceAfter);
            Assert.Null(itemRow.RefundBalanceAfter);
        }

        // DocumentTotal row carries authoritative GrandTotal (NOT sum of items!) and balance ONCE
        Assert.Equal(3740m, rows[3].DocumentTotal);
        Assert.Equal(200m, rows[3].HeaderDiscountAmount);
        Assert.Equal(540m, rows[3].DocumentTaxAmount);
        Assert.Equal(3740m, rows[3].BalanceAfter);
        Assert.Equal("إجمالي فاتورة مبيعات", rows[3].DescriptionAr);
        Assert.Equal("Sales Invoice Total", rows[3].DescriptionEn);

        // Excel SUM safety: Opening, Closing, and Item rows contribute 0 (null)
        Assert.Equal(3740m, rows.Sum(r => r.Debit ?? 0m));
        Assert.Equal(1000m, rows.Sum(r => r.Credit ?? 0m));
    }

    [Fact]
    public void BuildStatement_CustomerReturnOnCashInvoice_KeepsRefundBalanceSeparate()
    {
        var docs = new List<StatementDocumentInput>
        {
            new(
                DocumentId: 10,
                TransactionDateUtc: new DateTimeOffset(2026, 12, 27, 14, 47, 0, TimeSpan.Zero),
                DocumentNumber: "SR-2026-000002",
                TransactionTypeCode: "SalesReturn",
                DescriptionAr: "مرتجع مبيعات",
                DescriptionEn: "Sales Return",
                IsReversal: false,
                AuthoritativeDocumentTotal: 2500m,
                HeaderDiscountAmount: 0m,
                DocumentTaxAmount: 0m,
                Debit: 0m,
                Credit: 2500m,
                NormalBalanceAfter: 2500m,
                RefundBalanceAfter: 2500m,
                Notes: "Cash invoice return",
                Items:
                [
                    new("PRD-R", "صنف مرتجع", "Returned Product", "قطعة", "pc", 5m, 500m, 0m, 0m, 0m, 2500m)
                ])
        };

        var rows = StatementFlatRowBuilder.BuildStatement(2500m, 0m, 2500m, 2500m, docs);

        Assert.Equal(4, rows.Count);
        Assert.Equal(2500m, rows[0].BalanceAfter);
        Assert.Equal(0m, rows[0].RefundBalanceAfter);

        // Item row has no balance
        Assert.Null(rows[1].BalanceAfter);
        Assert.Null(rows[1].RefundBalanceAfter);

        // DocumentTotal keeps Receivable (2,500) and RefundPayable (2,500) strictly separate
        Assert.Equal(2500m, rows[2].BalanceAfter);
        Assert.Equal(2500m, rows[2].RefundBalanceAfter);

        // Closing keeps them separate
        Assert.Equal(2500m, rows[3].BalanceAfter);
        Assert.Equal(2500m, rows[3].RefundBalanceAfter);
    }

    [Fact]
    public void BuildStatement_SupplierInvoiceWithHeaderDiscount_UsesAuthoritativeGrandTotal()
    {
        var docs = new List<StatementDocumentInput>
        {
            new(
                DocumentId: 13,
                TransactionDateUtc: new DateTimeOffset(2026, 12, 27, 14, 37, 0, TimeSpan.Zero),
                DocumentNumber: "PUR-2026-000013",
                TransactionTypeCode: "PurchaseInvoice",
                DescriptionAr: "فاتورة مشتريات",
                DescriptionEn: "Purchase Invoice",
                IsReversal: false,
                AuthoritativeDocumentTotal: 4000m,
                HeaderDiscountAmount: 1250m,
                DocumentTaxAmount: 0m,
                Debit: 0m,
                Credit: 4000m,
                NormalBalanceAfter: 4000m,
                RefundBalanceAfter: 0m,
                Notes: null,
                Items:
                [
                    new("PRD-P", "خامة", "Raw Material", "كجم", "kg", 10m, 525m, 0m, 0m, 0m, 5250m)
                ])
        };

        var rows = StatementFlatRowBuilder.BuildDocumentRows(docs);

        Assert.Equal(2, rows.Count);
        Assert.Equal(5250m, rows[0].LineTotal);
        Assert.Null(rows[0].Credit);
        Assert.Equal(4000m, rows[1].DocumentTotal);
        Assert.Equal(1250m, rows[1].HeaderDiscountAmount);
        Assert.Equal(4000m, rows[1].Credit);
        Assert.Equal(0m, rows[1].Debit);
        Assert.Equal(4000m, rows[1].BalanceAfter);
    }
}
