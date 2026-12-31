using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Domain.Entities.Purchasing;

public class PurchaseInvoice : AuditableEntity
{
    public string InvoiceNumber { get; set; } = string.Empty;
    public DateOnly InvoiceDate { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;

    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;

    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public PurchasePaymentType PaymentType { get; set; }
    public decimal GoodsSubtotal { get; set; }
    public decimal HeaderDiscountAmount { get; set; }
    public decimal NetGoodsTotal { get; set; }
    public decimal TotalExpenses { get; set; }
    public decimal EligibleInventoryExpenses { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount { get; set; }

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

    public ICollection<PurchaseInvoiceLine> Lines { get; set; } = new List<PurchaseInvoiceLine>();
    public ICollection<PurchaseInvoiceExpense> Expenses { get; set; } = new List<PurchaseInvoiceExpense>();

    public void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Purchase invoice '{InvoiceNumber}' is {Status} and cannot be modified or deleted.");
    }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only Draft purchase invoices can be approved. Current status is {Status}.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only Approved purchase invoices can be cancelled via reversal. Current status is {Status}.");

        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required to cancel an approved purchase invoice.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
    }

    public void RecalculateTotals()
    {
        if (Lines.Count == 0)
            throw new DomainException("Purchase invoice must contain at least one line.");

        var orderedLines = Lines.ToList();
        decimal goodsSubtotal = 0m;

        foreach (var line in orderedLines)
        {
            if (line.Quantity <= 0m || line.BaseQuantity <= 0m)
                throw new DomainException("Purchase line quantity must be greater than zero.");
            if (line.UnitPrice < 0m || line.DiscountAmount < 0m)
                throw new DomainException("Purchase unit price and discount cannot be negative.");

            var gross = RoundMoney(line.Quantity * line.UnitPrice);
            if (line.DiscountAmount > gross)
                throw new DomainException("Line discount cannot exceed gross line total.");

            line.LineNetAmount = RoundMoney(gross - line.DiscountAmount);
            goodsSubtotal += line.LineNetAmount;
        }

        GoodsSubtotal = RoundMoney(goodsSubtotal);
        if (HeaderDiscountAmount < 0m || HeaderDiscountAmount > GoodsSubtotal)
            throw new DomainException("Header discount must be between 0 and goods subtotal.");

        NetGoodsTotal = RoundMoney(GoodsSubtotal - HeaderDiscountAmount);

        decimal totalExpenses = 0m;
        decimal eligibleExpenses = 0m;
        foreach (var expense in Expenses)
        {
            if (expense.Amount < 0m)
                throw new DomainException("Additional purchase expense amount cannot be negative.");
            expense.Amount = RoundMoney(expense.Amount);
            totalExpenses += expense.Amount;
            if (expense.IncludeInInventoryCost)
                eligibleExpenses += expense.Amount;
        }

        TotalExpenses = RoundMoney(totalExpenses);
        EligibleInventoryExpenses = RoundMoney(eligibleExpenses);

        // Allocate header discount proportionally by LineNetAmount so effective line net sums exactly to NetGoodsTotal.
        var effectiveNets = new decimal[orderedLines.Count];
        if (HeaderDiscountAmount == 0m)
        {
            for (var i = 0; i < orderedLines.Count; i++)
                effectiveNets[i] = orderedLines[i].LineNetAmount;
        }
        else if (GoodsSubtotal == 0m)
        {
            for (var i = 0; i < orderedLines.Count; i++)
                effectiveNets[i] = 0m;
        }
        else
        {
            decimal allocatedDiscount = 0m;
            for (var i = 0; i < orderedLines.Count; i++)
            {
                decimal lineHeaderDiscount;
                if (i == orderedLines.Count - 1)
                {
                    lineHeaderDiscount = RoundMoney(HeaderDiscountAmount - allocatedDiscount);
                }
                else
                {
                    lineHeaderDiscount = RoundMoney(HeaderDiscountAmount * (orderedLines[i].LineNetAmount / GoodsSubtotal));
                    allocatedDiscount += lineHeaderDiscount;
                }

                effectiveNets[i] = RoundMoney(orderedLines[i].LineNetAmount - lineHeaderDiscount);
            }
        }

        // Allocate eligible purchase expenses proportionally by effective line net value (chosen policy),
        // keeping penny rounding remainder on the final line so sum == EligibleInventoryExpenses.
        var allocationBasis = NetGoodsTotal > 0m ? effectiveNets : orderedLines.Select(l => l.BaseQuantity).ToArray();
        var basisSum = allocationBasis.Sum();
        decimal allocatedExpenseSum = 0m;

        for (var i = 0; i < orderedLines.Count; i++)
        {
            var line = orderedLines[i];
            decimal allocatedExpense;
            if (EligibleInventoryExpenses == 0m)
            {
                allocatedExpense = 0m;
            }
            else if (i == orderedLines.Count - 1)
            {
                allocatedExpense = RoundMoney(EligibleInventoryExpenses - allocatedExpenseSum);
            }
            else if (basisSum > 0m)
            {
                allocatedExpense = RoundMoney(EligibleInventoryExpenses * (allocationBasis[i] / basisSum));
                allocatedExpenseSum += allocatedExpense;
            }
            else
            {
                allocatedExpense = RoundMoney(EligibleInventoryExpenses / orderedLines.Count);
                allocatedExpenseSum += allocatedExpense;
            }

            line.AllocatedExpenseAmount = allocatedExpense;
            var totalLineLandedCost = effectiveNets[i] + allocatedExpense;
            line.LandedBaseUnitCost = RoundMoney(totalLineLandedCost / line.BaseQuantity);
        }

        if (TaxRate < 0m || TaxRate > 100m)
            throw new DomainException("Tax rate must be between 0 and 100.");

        TaxAmount = RoundMoney(NetGoodsTotal * (TaxRate / 100m));
        GrandTotal = RoundMoney(NetGoodsTotal + TaxAmount);

        switch (PaymentType)
        {
            case PurchasePaymentType.Cash:
                PaidAmount = GrandTotal;
                RemainingAmount = 0m;
                break;
            case PurchasePaymentType.Credit:
                PaidAmount = 0m;
                RemainingAmount = GrandTotal;
                break;
            case PurchasePaymentType.Partial:
                PaidAmount = RoundMoney(PaidAmount);
                if (PaidAmount <= 0m || PaidAmount >= GrandTotal)
                    throw new DomainException("Partial payment paid amount must be greater than zero and less than invoice grand total.");
                RemainingAmount = RoundMoney(GrandTotal - PaidAmount);
                break;
            default:
                throw new DomainException($"Unsupported payment type '{PaymentType}'.");
        }
    }

    public void ApplyPayment(decimal amount)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException("Payments can only be applied to approved purchase invoices.");
        if (amount <= 0m || amount > RemainingAmount)
            throw new DomainException($"Payment amount {amount:N4} exceeds remaining invoice balance {RemainingAmount:N4}.");

        PaidAmount = RoundMoney(PaidAmount + amount);
        RemainingAmount = RoundMoney(GrandTotal - PaidAmount);
    }

    public void ReversePayment(decimal amount)
    {
        if (amount <= 0m || amount > PaidAmount)
            throw new DomainException($"Cannot reverse payment of {amount:N4} when invoice paid amount is {PaidAmount:N4}.");

        PaidAmount = RoundMoney(PaidAmount - amount);
        RemainingAmount = RoundMoney(GrandTotal - PaidAmount);
    }

    public void ApplyReturnPayableDeduction(decimal amount)
    {
        if (amount < 0m || amount > RemainingAmount)
            throw new DomainException($"Return deduction {amount:N4} exceeds remaining unpaid balance {RemainingAmount:N4}.");

        RemainingAmount = RoundMoney(RemainingAmount - amount);
    }

    public void ReverseReturnPayableDeduction(decimal amount)
    {
        if (amount < 0m)
            throw new DomainException("Reversal deduction cannot be negative.");

        RemainingAmount = RoundMoney(RemainingAmount + amount);
    }

    private static decimal RoundMoney(decimal value) =>
        decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}

public class PurchaseInvoiceLine : BaseEntity
{
    public int PurchaseInvoiceId { get; set; }
    public PurchaseInvoice PurchaseInvoice { get; set; } = null!;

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
    public decimal DiscountAmount { get; set; }
    public decimal LineNetAmount { get; set; }
    public decimal AllocatedExpenseAmount { get; set; }
    public decimal LandedBaseUnitCost { get; set; }
    public string? Notes { get; set; }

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

public class PurchaseInvoiceExpense : BaseEntity
{
    public int PurchaseInvoiceId { get; set; }
    public PurchaseInvoice PurchaseInvoice { get; set; } = null!;

    public PurchaseExpenseType ExpenseType { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public bool IncludeInInventoryCost { get; set; } = true;
}

public class PurchaseReturn : AuditableEntity
{
    public string ReturnNumber { get; set; } = string.Empty;
    public DateOnly ReturnDate { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;

    public int PurchaseInvoiceId { get; set; }
    public PurchaseInvoice PurchaseInvoice { get; set; } = null!;

    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;

    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public decimal Subtotal { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalReturnAmount { get; set; }
    public decimal PayableDeductionAmount { get; set; }
    public decimal RefundReceivableAmount { get; set; }

    public string Reason { get; set; } = string.Empty;
    public string? Notes { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public ICollection<PurchaseReturnLine> Lines { get; set; } = new List<PurchaseReturnLine>();

    public void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Purchase return '{ReturnNumber}' is {Status} and cannot be modified or deleted.");
    }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy, decimal payableDeduction, decimal refundReceivable)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only Draft purchase returns can be approved. Current status is {Status}.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
        PayableDeductionAmount = payableDeduction;
        RefundReceivableAmount = refundReceivable;
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only Approved purchase returns can be cancelled via reversal. Current status is {Status}.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required to reverse an approved purchase return.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
    }
}

public class PurchaseReturnLine : BaseEntity
{
    public int PurchaseReturnId { get; set; }
    public PurchaseReturn PurchaseReturn { get; set; } = null!;

    public int PurchaseInvoiceLineId { get; set; }
    public PurchaseInvoiceLine PurchaseInvoiceLine { get; set; } = null!;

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
    public decimal LineTotal { get; set; }
    public StockStatus StockStatus { get; set; } = StockStatus.Available;
    public string? Reason { get; set; }
    public string? Notes { get; set; }
}

public class SupplierPayment : AuditableEntity
{
    public string PaymentNumber { get; set; } = string.Empty;
    public DateOnly PaymentDate { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;

    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;

    public int? PurchaseInvoiceId { get; set; }
    public PurchaseInvoice? PurchaseInvoice { get; set; }

    public decimal Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public PaymentAccountType AccountType { get; set; }
    public int? BankAccountId { get; set; }
    public string? BankAccountName { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? Notes { get; set; }
    public bool IsAutoGeneratedFromInvoice { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Supplier payment '{PaymentNumber}' is {Status} and cannot be modified or deleted.");
    }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only Draft supplier payments can be approved. Current status is {Status}.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only Approved supplier payments can be cancelled via reversal. Current status is {Status}.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required to reverse an approved supplier payment.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
    }
}

public class SupplierBalance : BaseEntity
{
    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;

    public decimal PayableBalance { get; set; }
    public decimal RefundReceivableBalance { get; set; }
}

public class SupplierTransaction : BaseEntity
{
    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;

    public SupplierTransactionType TransactionType { get; set; }
    public decimal Amount { get; set; }
    public decimal PayableDelta { get; set; }
    public decimal PayableBalanceAfter { get; set; }
    public decimal RefundReceivableDelta { get; set; }
    public decimal RefundReceivableBalanceAfter { get; set; }

    public int ReferenceId { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public bool IsReversal { get; set; }

    public DateTimeOffset TransactionDateUtc { get; set; }
    public int? UserId { get; set; }
    public string? Username { get; set; }
    public string? Notes { get; set; }
}
