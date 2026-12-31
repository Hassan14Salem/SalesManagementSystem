using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Domain.Entities.Sales;

public class SalesInvoice : AuditableEntity
{
    public string InvoiceNumber { get; set; } = string.Empty;
    public DateOnly InvoiceDate { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public int? SalesRepresentativeId { get; set; }
    public SalesRepresentative? SalesRepresentative { get; set; }

    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public SalesPaymentType PaymentType { get; set; }
    public decimal GoodsSubtotal { get; set; }
    public DiscountType HeaderDiscountType { get; set; } = DiscountType.FixedAmount;
    public decimal HeaderDiscountValue { get; set; }
    public decimal HeaderDiscountAmount { get; set; }
    public decimal NetGoodsTotal { get; set; }
    public decimal TotalSellingExpenses { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount { get; set; }

    // Preserved historical cost, return & profit snapshots
    public decimal TotalCostOfGoodsSold { get; set; }
    public decimal ReturnedSubtotalAmount { get; set; }
    public decimal ReturnedTaxAmount { get; set; }
    public decimal ReturnedTotalAmount { get; set; }
    public decimal ReturnedCostOfGoodsSold { get; set; }
    public decimal NetHistoricalProfit { get; set; }

    public PaymentMethod? PaymentMethod { get; set; }
    public PaymentAccountType? PaymentAccountType { get; set; }
    public int? BankAccountId { get; set; }
    public string? BankAccountName { get; set; }
    public string? PaymentReference { get; set; }
    public string? Notes { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public ICollection<SalesInvoiceLine> Lines { get; set; } = new List<SalesInvoiceLine>();
    public ICollection<SalesInvoiceExpense> Expenses { get; set; } = new List<SalesInvoiceExpense>();

    public void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Sales invoice '{InvoiceNumber}' is {Status} and cannot be modified or deleted.");
    }

    public void RecalculateTotals()
    {
        if (Lines.Count == 0)
            throw new DomainException("Sales invoice must contain at least one line.");

        var orderedLines = Lines.ToList();
        decimal goodsSubtotal = 0m;

        foreach (var line in orderedLines)
        {
            if (line.Quantity <= 0m || line.BaseQuantity <= 0m)
                throw new DomainException("Sales line quantity must be greater than zero.");
            if (line.UnitPrice < 0m || line.DiscountValue < 0m)
                throw new DomainException("Sales unit price and discount cannot be negative.");

            var gross = RoundMoney(line.Quantity * line.UnitPrice);
            decimal lineDiscount;
            if (line.DiscountType == DiscountType.Percentage)
            {
                if (line.DiscountValue > 100m)
                    throw new DomainException("Line percentage discount cannot exceed 100%.");
                lineDiscount = RoundMoney(gross * (line.DiscountValue / 100m));
            }
            else
            {
                lineDiscount = RoundMoney(line.DiscountValue);
            }

            if (lineDiscount > gross)
                throw new DomainException("Line discount cannot exceed gross line total.");

            line.DiscountAmount = lineDiscount;
            line.LineNetAmount = RoundMoney(gross - lineDiscount);
            goodsSubtotal += line.LineNetAmount;
        }

        GoodsSubtotal = RoundMoney(goodsSubtotal);

        if (HeaderDiscountValue < 0m)
            throw new DomainException("Header discount cannot be negative.");

        if (HeaderDiscountType == DiscountType.Percentage)
        {
            if (HeaderDiscountValue > 100m)
                throw new DomainException("Header percentage discount cannot exceed 100%.");
            HeaderDiscountAmount = RoundMoney(GoodsSubtotal * (HeaderDiscountValue / 100m));
        }
        else
        {
            HeaderDiscountAmount = RoundMoney(HeaderDiscountValue);
        }

        if (HeaderDiscountAmount > GoodsSubtotal)
            throw new DomainException("Header discount cannot exceed goods subtotal.");

        NetGoodsTotal = RoundMoney(GoodsSubtotal - HeaderDiscountAmount);

        decimal allocatedHeaderDiscount = 0m;
        for (var i = 0; i < orderedLines.Count; i++)
        {
            decimal lineHeaderDiscount;
            if (HeaderDiscountAmount == 0m || GoodsSubtotal == 0m)
            {
                lineHeaderDiscount = 0m;
            }
            else if (i == orderedLines.Count - 1)
            {
                lineHeaderDiscount = RoundMoney(HeaderDiscountAmount - allocatedHeaderDiscount);
            }
            else
            {
                lineHeaderDiscount = RoundMoney(HeaderDiscountAmount * (orderedLines[i].LineNetAmount / GoodsSubtotal));
                allocatedHeaderDiscount += lineHeaderDiscount;
            }

            orderedLines[i].EffectiveNetAmount = RoundMoney(orderedLines[i].LineNetAmount - lineHeaderDiscount);
        }

        decimal totalExpenses = 0m;
        foreach (var expense in Expenses)
        {
            if (expense.Amount < 0m)
                throw new DomainException("Additional selling expense amount cannot be negative.");
            expense.Amount = RoundMoney(expense.Amount);
            totalExpenses += expense.Amount;
        }

        // Additional selling expenses are internal selling costs deducted from profit, not added to customer invoice total.
        TotalSellingExpenses = RoundMoney(totalExpenses);

        if (TaxRate < 0m || TaxRate > 100m)
            throw new DomainException("Tax rate must be between 0 and 100.");

        TaxAmount = RoundMoney(NetGoodsTotal * (TaxRate / 100m));
        GrandTotal = RoundMoney(NetGoodsTotal + TaxAmount);

        switch (PaymentType)
        {
            case SalesPaymentType.Cash:
                PaidAmount = GrandTotal;
                RemainingAmount = 0m;
                break;
            case SalesPaymentType.Credit:
                PaidAmount = 0m;
                RemainingAmount = GrandTotal;
                break;
            case SalesPaymentType.Partial:
                PaidAmount = RoundMoney(PaidAmount);
                if (PaidAmount <= 0m || PaidAmount >= GrandTotal)
                    throw new DomainException("Partial payment paid amount must be greater than zero and less than invoice grand total.");
                RemainingAmount = RoundMoney(GrandTotal - PaidAmount);
                break;
            default:
                throw new DomainException($"Unsupported payment type '{PaymentType}'.");
        }
    }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only Draft sales invoices can be approved. Current status is {Status}.");
        if (!SalesRepresentativeId.HasValue || SalesRepresentativeId.Value <= 0)
            throw new DomainException("Sales representative is required to approve a sales invoice.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
        TotalCostOfGoodsSold = RoundMoney(Lines.Sum(l => l.TotalCostAtSale));
        RecalculateHistoricalProfit();
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only Approved sales invoices can be cancelled via reversal. Current status is {Status}.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required to cancel an approved sales invoice.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
        NetHistoricalProfit = 0m;
    }

    public void ApplyPayment(decimal amount)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException("Collections can only be applied to approved sales invoices.");
        if (amount <= 0m || amount > RemainingAmount)
            throw new DomainException($"Collection amount {amount:N4} exceeds remaining invoice receivable {RemainingAmount:N4}.");

        PaidAmount = RoundMoney(PaidAmount + amount);
        RemainingAmount = RoundMoney(RemainingAmount - amount);
    }

    public void ReversePayment(decimal amount)
    {
        if (amount <= 0m || amount > PaidAmount)
            throw new DomainException($"Cannot reverse collection of {amount:N4} when invoice paid amount is {PaidAmount:N4}.");

        PaidAmount = RoundMoney(PaidAmount - amount);
        RemainingAmount = RoundMoney(RemainingAmount + amount);
    }

    public void ApplyReturn(decimal subtotal, decimal taxAmount, decimal totalReturnAmount, decimal costOfReturnedGoods, decimal receivableDeduction)
    {
        if (receivableDeduction < 0m || receivableDeduction > RemainingAmount)
            throw new DomainException($"Return deduction {receivableDeduction:N4} exceeds remaining invoice receivable {RemainingAmount:N4}.");

        RemainingAmount = RoundMoney(RemainingAmount - receivableDeduction);
        ReturnedSubtotalAmount = RoundMoney(ReturnedSubtotalAmount + subtotal);
        ReturnedTaxAmount = RoundMoney(ReturnedTaxAmount + taxAmount);
        ReturnedTotalAmount = RoundMoney(ReturnedTotalAmount + totalReturnAmount);
        ReturnedCostOfGoodsSold = RoundMoney(ReturnedCostOfGoodsSold + costOfReturnedGoods);
        RecalculateHistoricalProfit();
    }

    public void ReverseReturn(decimal subtotal, decimal taxAmount, decimal totalReturnAmount, decimal costOfReturnedGoods, decimal receivableDeduction)
    {
        RemainingAmount = RoundMoney(RemainingAmount + receivableDeduction);
        ReturnedSubtotalAmount = Math.Max(0m, RoundMoney(ReturnedSubtotalAmount - subtotal));
        ReturnedTaxAmount = Math.Max(0m, RoundMoney(ReturnedTaxAmount - taxAmount));
        ReturnedTotalAmount = Math.Max(0m, RoundMoney(ReturnedTotalAmount - totalReturnAmount));
        ReturnedCostOfGoodsSold = Math.Max(0m, RoundMoney(ReturnedCostOfGoodsSold - costOfReturnedGoods));
        RecalculateHistoricalProfit();
    }

    public void RecalculateHistoricalProfit()
    {
        if (Status != DocumentStatus.Approved)
        {
            NetHistoricalProfit = 0m;
            return;
        }

        var netSalesAfterReturns = NetGoodsTotal - ReturnedSubtotalAmount;
        var netCogsAfterReturns = TotalCostOfGoodsSold - ReturnedCostOfGoodsSold;
        NetHistoricalProfit = RoundMoney(netSalesAfterReturns - netCogsAfterReturns - TotalSellingExpenses);
    }

    private static decimal RoundMoney(decimal value) =>
        decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}

public class SalesInvoiceLine : BaseEntity
{
    public int SalesInvoiceId { get; set; }
    public SalesInvoice SalesInvoice { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int? ProductBatchId { get; set; }
    public ProductBatch? ProductBatch { get; set; }

    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;

    public decimal Quantity { get; set; }
    public decimal BaseQuantity { get; set; }
    public decimal ReturnedBaseQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public DiscountType DiscountType { get; set; } = DiscountType.FixedAmount;
    public decimal DiscountValue { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal LineNetAmount { get; set; }
    public decimal EffectiveNetAmount { get; set; }

    // Preserved historical sale cost (MWAC at approval)
    public decimal UnitCostAtSale { get; set; }
    public decimal TotalCostAtSale { get; set; }
    public decimal LineProfitAtSale { get; set; }
    public string? Notes { get; set; }

    public void RecordHistoricalCost(decimal unitBaseCostAtSale)
    {
        UnitCostAtSale = decimal.Round(unitBaseCostAtSale, 4, MidpointRounding.AwayFromZero);
        TotalCostAtSale = decimal.Round(BaseQuantity * UnitCostAtSale, 4, MidpointRounding.AwayFromZero);
        LineProfitAtSale = decimal.Round(EffectiveNetAmount - TotalCostAtSale, 4, MidpointRounding.AwayFromZero);
    }

    public decimal GetRemainingReturnableBaseQuantity() =>
        Math.Max(0m, decimal.Round(BaseQuantity - ReturnedBaseQuantity, 4, MidpointRounding.AwayFromZero));

    public void RecordReturnedBaseQuantity(decimal returnedBaseQty)
    {
        if (returnedBaseQty != decimal.Truncate(returnedBaseQty))
            throw new DomainException("Return quantity must be a whole number (integer).");

        var remaining = GetRemainingReturnableBaseQuantity();
        if (returnedBaseQty <= 0m || returnedBaseQty > remaining)
            throw new DomainException($"Return quantity {returnedBaseQty:N4} exceeds remaining returnable quantity {remaining:N4}.");

        ReturnedBaseQuantity = decimal.Truncate(ReturnedBaseQuantity + returnedBaseQty);
    }

    public void ReverseReturnedBaseQuantity(decimal returnedBaseQty)
    {
        if (returnedBaseQty != decimal.Truncate(returnedBaseQty))
            throw new DomainException("Return quantity must be a whole number (integer).");

        if (returnedBaseQty <= 0m || returnedBaseQty > ReturnedBaseQuantity)
            throw new DomainException("Cannot reverse more returned quantity than previously recorded.");

        ReturnedBaseQuantity = decimal.Truncate(ReturnedBaseQuantity - returnedBaseQty);
    }
}

public class SalesInvoiceExpense : BaseEntity
{
    public int SalesInvoiceId { get; set; }
    public SalesInvoice SalesInvoice { get; set; } = null!;

    public SalesExpenseType ExpenseType { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

public class SalesReturn : AuditableEntity
{
    public string ReturnNumber { get; set; } = string.Empty;
    public DateOnly ReturnDate { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;

    public int SalesInvoiceId { get; set; }
    public SalesInvoice SalesInvoice { get; set; } = null!;

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public decimal Subtotal { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalReturnAmount { get; set; }
    public decimal ReturnedCostOfGoodsSold { get; set; }
    public decimal ReceivableDeductionAmount { get; set; }
    public decimal RefundPayableAmount { get; set; }

    public string Reason { get; set; } = string.Empty;
    public string? Notes { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public ICollection<SalesReturnLine> Lines { get; set; } = new List<SalesReturnLine>();

    public void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Sales return '{ReturnNumber}' is {Status} and cannot be modified or deleted.");
    }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy, decimal receivableDeduction, decimal refundPayable)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only Draft sales returns can be approved. Current status is {Status}.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
        ReceivableDeductionAmount = receivableDeduction;
        RefundPayableAmount = refundPayable;
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only Approved sales returns can be cancelled via reversal. Current status is {Status}.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required to reverse an approved sales return.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
    }
}

public class SalesReturnLine : BaseEntity
{
    public int SalesReturnId { get; set; }
    public SalesReturn SalesReturn { get; set; } = null!;

    public int SalesInvoiceLineId { get; set; }
    public SalesInvoiceLine SalesInvoiceLine { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int? ProductBatchId { get; set; }
    public ProductBatch? ProductBatch { get; set; }

    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;

    public decimal Quantity { get; set; }
    public decimal BaseQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineSubtotal { get; set; }
    public decimal LineTotal { get; set; }
    public decimal UnitCostAtSale { get; set; }
    public decimal LineReturnedCost { get; set; }
    public StockStatus StockStatus { get; set; } = StockStatus.Available;
    public string? Reason { get; set; }
    public string? Notes { get; set; }
}

public class CustomerBalance : BaseEntity
{
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public decimal ReceivableBalance { get; set; }
    public decimal RefundPayableBalance { get; set; }
}

public class CustomerTransaction : BaseEntity
{
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public CustomerTransactionType TransactionType { get; set; }
    public decimal Amount { get; set; }
    public decimal ReceivableDelta { get; set; }
    public decimal ReceivableBalanceAfter { get; set; }
    public decimal RefundPayableDelta { get; set; }
    public decimal RefundPayableBalanceAfter { get; set; }

    public int ReferenceId { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public bool IsReversal { get; set; }

    public DateTimeOffset TransactionDateUtc { get; set; }
    public int? UserId { get; set; }
    public string? Username { get; set; }
    public string? Notes { get; set; }
}
