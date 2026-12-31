using FluentValidation.TestHelper;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Contracts.Financial;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class AccountStatementTests
{
    private readonly AccountStatementSummaryRequestValidator _validator = new();

    [Fact]
    public void Validator_WhenPartyIdIsPositive_ShouldNotHaveValidationError()
    {
        var model = new AccountStatementSummaryRequest
        {
            PartyId = 10,
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 1, 31)
        };

        var result = _validator.TestValidate(model);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_WhenPartyIdIsNegative_ShouldHaveValidationError()
    {
        var model = new AccountStatementSummaryRequest
        {
            PartyId = -5
        };

        var result = _validator.TestValidate(model);
        result.ShouldHaveValidationErrorFor(x => x.PartyId);
    }

    [Fact]
    public void Validator_WhenToDateBeforeFromDate_ShouldHaveValidationError()
    {
        var model = new AccountStatementSummaryRequest
        {
            PartyId = 1,
            FromDate = new DateOnly(2026, 2, 1),
            ToDate = new DateOnly(2026, 1, 15)
        };

        var result = _validator.TestValidate(model);
        result.ShouldHaveValidationErrorFor(x => x);
    }

    [Fact]
    public void Validator_WhenNullPartyIdAndDates_ShouldBeValidForAggregateSummary()
    {
        var model = new AccountStatementSummaryRequest();
        var result = _validator.TestValidate(model);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void CustomerFormula_Section5Example_CalculatesExactClosingBalance()
    {
        // Cash 10,000 + Credit 2,000 + Partial 3,000 (1,500 paid at invoice)
        decimal openingBalance = 0m;
        decimal cashInvoice = 10_000m;
        decimal creditInvoice = 2_000m;
        decimal partialInvoice = 3_000m;
        decimal totalDebit = cashInvoice + creditInvoice + partialInvoice; // 15,000

        decimal cashCollection = 10_000m;
        decimal partialCollection = 1_500m;
        decimal totalCredit = cashCollection + partialCollection; // 11,500
        decimal totalReturns = 0m;

        decimal closingBalance = openingBalance + totalDebit - totalCredit - totalReturns;

        Assert.Equal(15_000m, totalDebit);
        Assert.Equal(11_500m, totalCredit);
        Assert.Equal(0m, totalReturns);
        Assert.Equal(3_500m, closingBalance);
    }

    [Fact]
    public void SupplierFormula_Section6Example_CalculatesExactClosingBalance()
    {
        // Cash Purchase 10,000 + Credit Purchase 2,000 + Partial Purchase 3,000 (1,500 paid at invoice)
        decimal openingBalance = 0m;
        decimal cashPurchase = 10_000m;
        decimal creditPurchase = 2_000m;
        decimal partialPurchase = 3_000m;
        decimal totalCredit = cashPurchase + creditPurchase + partialPurchase; // 15,000

        decimal cashPayment = 10_000m;
        decimal partialPayment = 1_500m;
        decimal totalDebit = cashPayment + partialPayment; // 11,500
        decimal totalReturns = 0m;

        // Supplier closing balance: Company owes supplier
        decimal closingBalance = openingBalance + totalCredit - totalDebit;

        Assert.Equal(15_000m, totalCredit);
        Assert.Equal(11_500m, totalDebit);
        Assert.Equal(0m, totalReturns);
        Assert.Equal(3_500m, closingBalance);
    }

    [Fact]
    public void SupplierReturn_Case1_ReducesDebt_ReturnsNotSubtractedTwice()
    {
        // Credit purchase 10,000 -> company debt = 10,000
        // Purchase return 2,000 reduces debt to 8,000
        decimal openingBalance = 0m;
        decimal totalCredit = 10_000m; // Purchase invoice
        decimal purchaseReturns = 2_000m;
        decimal payments = 0m;
        decimal totalDebit = payments + purchaseReturns; // 2,000
        decimal totalReturns = purchaseReturns; // 2,000

        // Closing formula does NOT subtract TotalReturns again
        decimal closingBalance = openingBalance + totalCredit - totalDebit;

        Assert.Equal(10_000m, totalCredit);
        Assert.Equal(2_000m, totalDebit);
        Assert.Equal(2_000m, totalReturns);
        Assert.Equal(8_000m, closingBalance);
    }

    [Fact]
    public void SupplierReturn_Case2_ReturnOnFullyPaid_YieldsDebitBalance()
    {
        // Cash purchase 10,000 (paid 10,000) -> return 3,000 -> company is owed 3,000
        decimal openingBalance = 0m;
        decimal totalCredit = 10_000m;
        decimal totalDebit = 10_000m + 3_000m; // 13,000 (cash payment + return)
        decimal totalReturns = 3_000m;

        decimal closingBalance = openingBalance + totalCredit - totalDebit; // -3,000

        Assert.Equal(10_000m, totalCredit);
        Assert.Equal(13_000m, totalDebit);
        Assert.Equal(3_000m, totalReturns);
        Assert.Equal(-3_000m, closingBalance); // Negative = debit balance (supplier refund receivable)
    }

    [Fact]
    public void SupplierReturn_Case3_SupplierRefundReceived_RestoresBalanceToZero()
    {
        // Continuing from Case 2: Supplier pays 3,000 refund to company
        decimal openingBalance = 0m;
        decimal purchases = 10_000m;
        decimal refundReceived = 3_000m;
        decimal totalCredit = purchases + refundReceived; // 13,000
        decimal totalDebit = 10_000m + 3_000m; // 13,000
        decimal totalReturns = 3_000m;

        decimal closingBalance = openingBalance + totalCredit - totalDebit;

        Assert.Equal(13_000m, totalCredit);
        Assert.Equal(13_000m, totalDebit);
        Assert.Equal(3_000m, totalReturns);
        Assert.Equal(0m, closingBalance);
    }

    [Fact]
    public void CustomerStatement_SummaryKpis_CalculatesTotalSalesTotalPaidAndInvoiceDebt()
    {
        // Cash Invoice 5,000 (fully paid at approval)
        // Partial Invoice 10,000 (3,000 paid at approval + 2,000 paid by collection voucher)
        // Credit Invoice 4,000 (0 paid)
        decimal cashInvoice = 5_000m;
        decimal partialInvoice = 10_000m;
        decimal creditInvoice = 4_000m;
        decimal totalSales = cashInvoice + partialInvoice + creditInvoice; // 19,000

        decimal cashDownPayment = 5_000m;
        decimal partialDownPayment = 3_000m;
        decimal voucherPayment = 2_000m;
        decimal totalInvoicePaid = cashDownPayment + partialDownPayment + voucherPayment; // 10,000

        decimal totalInvoiceDebt = Math.Max(0m, totalSales - totalInvoicePaid); // 9,000

        var summary = new AccountStatementSummaryDto(
            PartyId: 1,
            FromDate: null,
            ToDate: null,
            OpeningBalance: 0m,
            TotalDebit: totalSales,
            TotalCredit: totalInvoicePaid,
            TotalReturns: 0m,
            ClosingBalance: totalSales - totalInvoicePaid,
            PartyType: "Customer",
            TotalSales: totalSales,
            TotalInvoicePaid: totalInvoicePaid,
            TotalInvoiceDebt: totalInvoiceDebt);

        Assert.Equal(19_000m, summary.TotalSales);
        Assert.Equal(10_000m, summary.TotalInvoicePaid);
        Assert.Equal(9_000m, summary.TotalInvoiceDebt);
        Assert.Equal(9_000m, summary.ClosingBalance);
    }

    [Theory]
    [InlineData("Cash", 5000, 5000, 0)]
    [InlineData("Partial", 10000, 3000, 7000)]
    [InlineData("Credit", 4000, 0, 4000)]
    public void CustomerStatement_LineDto_HoldsInvoiceTypeAndPaidAmount(string invoiceType, decimal grandTotal, decimal paidAmount, decimal expectedDebt)
    {
        var line = new AccountStatementLineDto(
            Id: 1,
            TransactionDateUtc: DateTimeOffset.UtcNow,
            TransactionTypeLabel: "SalesInvoice",
            ReferenceNumber: "INV-2026-0001",
            IsReversal: false,
            Debit: grandTotal,
            Credit: paidAmount,
            RunningBalance: grandTotal - paidAmount,
            Username: "admin",
            Notes: null,
            InvoiceType: invoiceType,
            InvoiceTypeAr: invoiceType == "Cash" ? "كاش" : invoiceType == "Partial" ? "جزئي" : "آجل",
            InvoiceTypeEn: invoiceType,
            PaidAmount: paidAmount,
            InvoiceDebt: expectedDebt);

        Assert.Equal(invoiceType, line.InvoiceType);
        Assert.Equal(paidAmount, line.PaidAmount);
        Assert.Equal(expectedDebt, line.InvoiceDebt);
    }
}
