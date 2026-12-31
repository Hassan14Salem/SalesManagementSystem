using SalesSystem.Application.Modules.Sales;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Sales;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class SalesTests
{
    [Fact]
    public void RecalculateTotals_SupportsFixedAndPercentageDiscounts_AndKeepsSellingExpensesOutOfGrandTotal()
    {
        var invoice = new SalesInvoice
        {
            InvoiceNumber = "SINV-001",
            HeaderDiscountType = DiscountType.Percentage,
            HeaderDiscountValue = 10m, // 10% of 1800 = 180
            TaxRate = 10m,
            PaymentType = SalesPaymentType.Partial,
            PaidAmount = 782m,
            Lines =
            [
                new SalesInvoiceLine
                {
                    ProductId = 1,
                    UnitId = 1,
                    Quantity = 10m,
                    BaseQuantity = 10m,
                    UnitPrice = 100m,
                    DiscountType = DiscountType.Percentage,
                    DiscountValue = 10m // 100 discount -> 900 net
                },
                new SalesInvoiceLine
                {
                    ProductId = 2,
                    UnitId = 1,
                    Quantity = 5m,
                    BaseQuantity = 5m,
                    UnitPrice = 200m,
                    DiscountType = DiscountType.FixedAmount,
                    DiscountValue = 100m // 100 discount -> 900 net
                }
            ],
            Expenses =
            [
                new SalesInvoiceExpense { ExpenseType = SalesExpenseType.Delivery, Description = "Courier", Amount = 75m },
                new SalesInvoiceExpense { ExpenseType = SalesExpenseType.Commission, Description = "Rep Bonus", Amount = 25m }
            ]
        };

        invoice.RecalculateTotals();

        Assert.Equal(1800m, invoice.GoodsSubtotal);
        Assert.Equal(180m, invoice.HeaderDiscountAmount);
        Assert.Equal(1620m, invoice.NetGoodsTotal);
        Assert.Equal(100m, invoice.TotalSellingExpenses);
        Assert.Equal(162m, invoice.TaxAmount);
        // Selling expenses are internal and excluded from customer GrandTotal
        Assert.Equal(1782m, invoice.GrandTotal);
        Assert.Equal(782m, invoice.PaidAmount);
        Assert.Equal(1000m, invoice.RemainingAmount);

        var lines = invoice.Lines.ToList();
        Assert.Equal(810m, lines[0].EffectiveNetAmount);
        Assert.Equal(810m, lines[1].EffectiveNetAmount);
        Assert.Equal(invoice.NetGoodsTotal, lines.Sum(l => l.EffectiveNetAmount));
    }

    [Fact]
    public void HistoricalProfit_PreservesSaleCost_UpdatesOnPartialReturn_AndRestoresOnReturnReversal()
    {
        var invoice = new SalesInvoice
        {
            InvoiceNumber = "SINV-002",
            SalesRepresentativeId = 1,
            HeaderDiscountType = DiscountType.FixedAmount,
            HeaderDiscountValue = 0m,
            TaxRate = 10m,
            PaymentType = SalesPaymentType.Credit,
            Lines =
            [
                new SalesInvoiceLine { ProductId = 1, UnitId = 1, Quantity = 10m, BaseQuantity = 10m, UnitPrice = 162m },
                new SalesInvoiceLine { ProductId = 2, UnitId = 1, Quantity = 5m, BaseQuantity = 5m, UnitPrice = 100m }
            ],
            Expenses =
            [
                new SalesInvoiceExpense { ExpenseType = SalesExpenseType.Packaging, Description = "Boxes", Amount = 100m }
            ]
        };

        invoice.RecalculateTotals(); // NetGoodsTotal = 2120, Tax = 212, GrandTotal = 2332
        var lines = invoice.Lines.ToList();
        lines[0].RecordHistoricalCost(80m); // COGS = 800
        lines[1].RecordHistoricalCost(50m); // COGS = 250
        invoice.MarkApproved(DateTimeOffset.UtcNow, "admin");

        Assert.Equal(1050m, invoice.TotalCostOfGoodsSold);
        // Profit = 2120 - 1050 - 100 = 970
        Assert.Equal(970m, invoice.NetHistoricalProfit);

        // Return 4 of line 0: subtotal = 4 * 162 = 648, tax = 64.80, total = 712.80, cogs = 4 * 80 = 320
        lines[0].RecordReturnedBaseQuantity(4m);
        invoice.ApplyReturn(648m, 64.80m, 712.80m, 320m, 712.80m);

        Assert.Equal(6m, lines[0].GetRemainingReturnableBaseQuantity());
        Assert.Equal(1619.20m, invoice.RemainingAmount);
        Assert.Equal(648m, invoice.ReturnedSubtotalAmount);
        Assert.Equal(320m, invoice.ReturnedCostOfGoodsSold);
        // Net sales after return = 2120 - 648 = 1472; net COGS = 1050 - 320 = 730; profit = 1472 - 730 - 100 = 642
        Assert.Equal(642m, invoice.NetHistoricalProfit);

        // Exceeding remaining returnable quantity throws DomainException
        Assert.Throws<DomainException>(() => lines[0].RecordReturnedBaseQuantity(7m));

        // Reversing the return restores everything cleanly
        lines[0].ReverseReturnedBaseQuantity(4m);
        invoice.ReverseReturn(648m, 64.80m, 712.80m, 320m, 712.80m);

        Assert.Equal(10m, lines[0].GetRemainingReturnableBaseQuantity());
        Assert.Equal(2332m, invoice.RemainingAmount);
        Assert.Equal(970m, invoice.NetHistoricalProfit);
    }

    [Fact]
    public void LifecycleTransitions_EnforceDraftApprovalAndCancellationRules()
    {
        var invoice = new SalesInvoice
        {
            InvoiceNumber = "SINV-003",
            SalesRepresentativeId = 1,
            PaymentType = SalesPaymentType.Cash,
            Lines = [new SalesInvoiceLine { ProductId = 1, UnitId = 1, Quantity = 1m, BaseQuantity = 1m, UnitPrice = 100m }]
        };
        invoice.RecalculateTotals();
        invoice.EnsureDraft();

        Assert.Throws<DomainException>(() => invoice.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Cannot cancel draft"));

        invoice.Lines.First().RecordHistoricalCost(40m);
        invoice.MarkApproved(DateTimeOffset.UtcNow, "admin");

        Assert.Throws<DomainException>(() => invoice.EnsureDraft());
        Assert.Throws<DomainException>(() => invoice.MarkCancelled(DateTimeOffset.UtcNow, "admin", " "));

        invoice.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Customer cancelled order");
        Assert.Equal(DocumentStatus.Cancelled, invoice.Status);
        Assert.Equal(0m, invoice.NetHistoricalProfit);
    }

    [Fact]
    public void MarkApproved_ThrowsDomainException_WhenSalesRepresentativeIsMissing()
    {
        var invoiceWithoutRep = new SalesInvoice
        {
            InvoiceNumber = "SINV-NO-REP",
            SalesRepresentativeId = null,
            PaymentType = SalesPaymentType.Cash,
            Lines = [new SalesInvoiceLine { ProductId = 1, UnitId = 1, Quantity = 1m, BaseQuantity = 1m, UnitPrice = 100m }]
        };
        invoiceWithoutRep.RecalculateTotals();

        Assert.Throws<DomainException>(() => invoiceWithoutRep.MarkApproved(DateTimeOffset.UtcNow, "admin"));

        invoiceWithoutRep.SalesRepresentativeId = 0;
        Assert.Throws<DomainException>(() => invoiceWithoutRep.MarkApproved(DateTimeOffset.UtcNow, "admin"));
    }

    [Fact]
    public void Validators_EnforceDiscounts_BankAccount_PartialPaidAmount_AndReturnStockStatus()
    {
        var invoiceValidator = new CreateSalesInvoiceRequestValidator();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var badPercent = new CreateSalesInvoiceRequest(
            1, 1, 1, null, today,
            DiscountType.Percentage, 105m, null,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(1, null, 1, 1m, 100m, DiscountType.FixedAmount, 0m, null)],
            []);
        Assert.False(invoiceValidator.Validate(badPercent).IsValid);

        var badLineFixed = badPercent with
        {
            HeaderDiscountType = DiscountType.FixedAmount,
            HeaderDiscountValue = 0m,
            Lines = [new SalesInvoiceLineRequest(1, null, 1, 2m, 50m, DiscountType.FixedAmount, 120m, null)]
        };
        Assert.False(invoiceValidator.Validate(badLineFixed).IsValid);

        var missingBank = badPercent with
        {
            HeaderDiscountType = DiscountType.FixedAmount,
            HeaderDiscountValue = 0m,
            PaymentType = SalesPaymentType.Cash,
            PaidAmount = 100m,
            PaymentMethod = PaymentMethod.BankTransfer,
            PaymentAccountType = PaymentAccountType.BankAccount,
            BankAccountName = ""
        };
        Assert.False(invoiceValidator.Validate(missingBank).IsValid);

        var badPartial = badPercent with
        {
            HeaderDiscountType = DiscountType.FixedAmount,
            HeaderDiscountValue = 0m,
            PaymentType = SalesPaymentType.Partial,
            PaidAmount = 0m,
            PaymentMethod = PaymentMethod.Cash,
            PaymentAccountType = PaymentAccountType.MainCashTreasury
        };
        Assert.False(invoiceValidator.Validate(badPartial).IsValid);

        var returnValidator = new CreateSalesReturnRequestValidator();
        var badReturnStatus = new CreateSalesReturnRequest(
            1, null, null, today, "Defective", null,
            [new SalesReturnLineRequest(1, 1m, (StockStatus)99, null, null)]);
        Assert.False(returnValidator.Validate(badReturnStatus).IsValid);

        var goodReturnStatus = badReturnStatus with
        {
            Lines = [new SalesReturnLineRequest(1, 1m, StockStatus.Damaged, "Cracked", null)]
        };
        Assert.True(returnValidator.Validate(goodReturnStatus).IsValid);
    }

    [Fact]
    public void Validators_RequireSalesRepresentativeOnCreateAndUpdate()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var createValidator = new CreateSalesInvoiceRequestValidator();
        var updateValidator = new UpdateSalesInvoiceRequestValidator();

        var validCreate = new CreateSalesInvoiceRequest(
            1, 1, 1, null, today,
            DiscountType.FixedAmount, 0m, null,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(1, null, 1, 1m, 100m, DiscountType.FixedAmount, 0m, null)],
            []);
        Assert.True(createValidator.Validate(validCreate).IsValid);

        var missingCreate = validCreate with { SalesRepresentativeId = null };
        var missingCreateRes = createValidator.Validate(missingCreate);
        Assert.False(missingCreateRes.IsValid);
        Assert.Contains(missingCreateRes.Errors, e => e.PropertyName == nameof(CreateSalesInvoiceRequest.SalesRepresentativeId));

        var zeroCreate = validCreate with { SalesRepresentativeId = 0 };
        Assert.False(createValidator.Validate(zeroCreate).IsValid);

        var validUpdate = new UpdateSalesInvoiceRequest(
            1, 1, 1, today,
            DiscountType.FixedAmount, 0m, null,
            SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [1],
            [new SalesInvoiceLineRequest(1, null, 1, 1m, 100m, DiscountType.FixedAmount, 0m, null)],
            []);
        Assert.True(updateValidator.Validate(validUpdate).IsValid);

        var missingUpdate = validUpdate with { SalesRepresentativeId = null };
        var missingUpdateRes = updateValidator.Validate(missingUpdate);
        Assert.False(missingUpdateRes.IsValid);
        Assert.Contains(missingUpdateRes.Errors, e => e.PropertyName == nameof(UpdateSalesInvoiceRequest.SalesRepresentativeId));

        var zeroUpdate = validUpdate with { SalesRepresentativeId = 0 };
        Assert.False(updateValidator.Validate(zeroUpdate).IsValid);
    }
}
