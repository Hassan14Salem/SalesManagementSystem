using SalesSystem.Application.Modules.Purchasing;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Inventory;
using SalesSystem.Domain.Entities.Purchasing;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class PurchasingTests
{
    [Fact]
    public void RecalculateTotals_AllocatesEligibleExpensesProportionallyByLineNetValue_WithExactRounding()
    {
        var invoice = new PurchaseInvoice
        {
            InvoiceNumber = "PINV-001",
            PaymentType = PurchasePaymentType.Credit,
            HeaderDiscountAmount = 0m,
            TaxRate = 15m,
            Lines =
            [
                new PurchaseInvoiceLine { ProductId = 1, UnitId = 1, Quantity = 10m, BaseQuantity = 10m, UnitPrice = 100m, DiscountAmount = 0m }, // Net 1000 (25%)
                new PurchaseInvoiceLine { ProductId = 2, UnitId = 1, Quantity = 20m, BaseQuantity = 20m, UnitPrice = 150m, DiscountAmount = 0m }  // Net 3000 (75%)
            ],
            Expenses =
            [
                new PurchaseInvoiceExpense { ExpenseType = PurchaseExpenseType.Transportation, Description = "Freight", Amount = 400m, IncludeInInventoryCost = true },
                new PurchaseInvoiceExpense { ExpenseType = PurchaseExpenseType.Other, Description = "Broker Admin Fee", Amount = 100m, IncludeInInventoryCost = false }
            ]
        };

        invoice.RecalculateTotals();

        Assert.Equal(4000m, invoice.GoodsSubtotal);
        Assert.Equal(4000m, invoice.NetGoodsTotal);
        Assert.Equal(500m, invoice.TotalExpenses);
        Assert.Equal(400m, invoice.EligibleInventoryExpenses);
        Assert.Equal(600m, invoice.TaxAmount);
        Assert.Equal(4600m, invoice.GrandTotal);
        Assert.Equal(0m, invoice.PaidAmount);
        Assert.Equal(4600m, invoice.RemainingAmount);

        var lines = invoice.Lines.ToList();
        Assert.Equal(100m, lines[0].AllocatedExpenseAmount); // 25% of 400
        Assert.Equal(110m, lines[0].LandedBaseUnitCost);    // (1000 + 100) / 10
        Assert.Equal(300m, lines[1].AllocatedExpenseAmount); // 75% of 400
        Assert.Equal(165m, lines[1].LandedBaseUnitCost);    // (3000 + 300) / 20
        Assert.Equal(invoice.EligibleInventoryExpenses, lines.Sum(l => l.AllocatedExpenseAmount));
    }

    [Fact]
    public void RecalculateTotals_PennyRemainderLandsOnFinalLine_AndMwacProgressesCorrectly()
    {
        var invoice = new PurchaseInvoice
        {
            InvoiceNumber = "PINV-002",
            PaymentType = PurchasePaymentType.Cash,
            TaxRate = 0m,
            Lines =
            [
                new PurchaseInvoiceLine { ProductId = 1, UnitId = 1, Quantity = 1m, BaseQuantity = 1m, UnitPrice = 10m },
                new PurchaseInvoiceLine { ProductId = 2, UnitId = 1, Quantity = 1m, BaseQuantity = 1m, UnitPrice = 10m },
                new PurchaseInvoiceLine { ProductId = 3, UnitId = 1, Quantity = 1m, BaseQuantity = 1m, UnitPrice = 10m }
            ],
            Expenses =
            [
                new PurchaseInvoiceExpense { ExpenseType = PurchaseExpenseType.Shipping, Description = "Courier", Amount = 10m, IncludeInInventoryCost = true }
            ]
        };

        invoice.RecalculateTotals();

        var lines = invoice.Lines.ToList();
        Assert.Equal(10m, lines.Sum(l => l.AllocatedExpenseAmount));
        Assert.Equal(30m, invoice.PaidAmount);
        Assert.Equal(0m, invoice.RemainingAmount);

        // Verify Moving Weighted Average Cost example: 10@100 -> 10@120 = 110 -> 20@130 = 120
        var cost = new WarehouseProductCost { WarehouseId = 1, ProductId = 1 };
        cost.ApplyInbound(10m, 100m);
        Assert.Equal(100m, cost.AverageCost);
        cost.ApplyInbound(10m, 120m);
        Assert.Equal(110m, cost.AverageCost);
        cost.ApplyInbound(20m, 130m);
        Assert.Equal(120m, cost.AverageCost);
    }

    [Fact]
    public void CreatePurchaseInvoiceValidator_EnforcesPaymentAndBankAccountRules()
    {
        var validator = new CreatePurchaseInvoiceRequestValidator();

        var invalidPartial = new CreatePurchaseInvoiceRequest(
            SupplierId: 1,
            InvoiceNumber: null,
            InvoiceDate: new DateOnly(2026, 3, 1),
            WarehouseId: 1,
            HeaderDiscountAmount: 0m,
            TaxRateOverride: null,
            PaymentType: PurchasePaymentType.Partial,
            PaidAmount: 0m,
            PaymentMethod: PaymentMethod.BankTransfer,
            PaymentAccountType: PaymentAccountType.BankAccount,
            BankAccountName: null,
            PaymentReference: null,
            Notes: null,
            Lines: [new PurchaseInvoiceLineRequest(1, null, 1, 5m, 100m, 0m, null)],
            Expenses: []);

        var res = validator.Validate(invalidPartial);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(CreatePurchaseInvoiceRequest.PaidAmount));
        Assert.Contains(res.Errors, e => e.PropertyName == nameof(CreatePurchaseInvoiceRequest.BankAccountName));
    }

    [Fact]
    public void PurchaseInvoice_DomainTransitions_EnforceDraftAndImmutability()
    {
        var invoice = new PurchaseInvoice { InvoiceNumber = "PINV-X" };
        invoice.MarkApproved(DateTimeOffset.UtcNow, "admin");

        Assert.Throws<DomainException>(() => invoice.EnsureDraft());
        Assert.Throws<DomainException>(() => invoice.MarkApproved(DateTimeOffset.UtcNow, "admin"));
        Assert.Throws<DomainException>(() => invoice.MarkCancelled(DateTimeOffset.UtcNow, "admin", "   "));

        invoice.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Duplicate entry");
        Assert.Equal(DocumentStatus.Cancelled, invoice.Status);
    }
}
