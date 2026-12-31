using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Domain.Entities.Inventory;

public class InventoryDocument : AuditableEntity
{
    public InventoryDocumentType DocumentType { get; set; }
    public string DocumentNumber { get; set; } = string.Empty;
    public DateOnly DocumentDate { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;

    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public int? DestinationWarehouseId { get; set; }
    public Warehouse? DestinationWarehouse { get; set; }

    public TransferDirection? TransferDirection { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public ICollection<InventoryDocumentLine> Lines { get; set; } = new List<InventoryDocumentLine>();

    public void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Document '{DocumentNumber}' is {Status} and cannot be modified or deleted.");
    }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only Draft documents can be approved. Current status is {Status}.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only Approved documents can be cancelled via reversal. Current status is {Status}.");

        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required to reverse an approved document.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
    }
}

public class InventoryDocumentLine : BaseEntity
{
    public int InventoryDocumentId { get; set; }
    public InventoryDocument InventoryDocument { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int? ProductBatchId { get; set; }
    public ProductBatch? ProductBatch { get; set; }

    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;

    public decimal Quantity { get; set; }
    public decimal BaseQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }

    public StockStatus StockStatus { get; set; } = StockStatus.Available;
    public StockStatus? TargetStockStatus { get; set; }

    public string? Reason { get; set; }
    public string? Notes { get; set; }
}

public class StockBalance : BaseEntity
{
    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int? ProductBatchId { get; set; }
    public ProductBatch? ProductBatch { get; set; }

    public StockStatus StockStatus { get; set; }
    public decimal QuantityOnHand { get; set; }

    public decimal DeductFractionalRemainder(decimal expectedOriginalQuantity)
    {
        if (expectedOriginalQuantity <= 0m)
            throw new DomainException("Expected original quantity must be greater than zero.");

        var expectedRemainder = expectedOriginalQuantity - decimal.Truncate(expectedOriginalQuantity);
        if (expectedRemainder <= 0m || expectedRemainder >= 1m)
            throw new DomainException("Expected original quantity must contain a fractional remainder strictly between 0 and 1.");

        if (QuantityOnHand != expectedOriginalQuantity)
            throw new DomainException($"Unexpected stock balance: expected {expectedOriginalQuantity:0.####}, found {QuantityOnHand:0.####}.");

        QuantityOnHand -= expectedRemainder;
        return expectedRemainder;
    }

    internal static decimal DeductValidatedFractionalRemainder(decimal currentTotalQuantity, decimal expectedRemainder)
    {
        if (expectedRemainder <= 0m || expectedRemainder >= 1m)
            throw new DomainException("Correction remainder must be strictly between 0 and 1.");

        if (currentTotalQuantity < expectedRemainder)
            throw new DomainException("Total quantity on hand is less than the fractional remainder to remove.");

        var actualRemainder = currentTotalQuantity - decimal.Truncate(currentTotalQuantity);
        if (actualRemainder != expectedRemainder)
            throw new DomainException($"Expected fractional remainder {expectedRemainder:0.####}, but found {actualRemainder:0.####}.");

        return currentTotalQuantity - expectedRemainder;
    }
}

/// <summary>
/// Maintains Moving Weighted Average Cost per Product company-wide cleanly and atomically.
/// Exactly ONE average cost exists per product across the entire company.
/// </summary>
public class ProductCost : BaseEntity
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public decimal TotalQuantityOnHand { get; set; }
    public decimal AverageCost { get; set; }

    public void ApplyInbound(decimal baseQuantity, decimal inboundUnitCost)
    {
        if (baseQuantity <= 0)
            throw new DomainException("Inbound base quantity must be greater than zero.");

        if (baseQuantity != decimal.Truncate(baseQuantity))
            throw new DomainException("Base quantity must be a whole number (integer).");

        if (inboundUnitCost < 0)
            throw new DomainException("Inbound unit cost cannot be negative.");

        var previousQty = TotalQuantityOnHand;
        if (previousQty <= 0m)
        {
            AverageCost = decimal.Round(inboundUnitCost, 4, MidpointRounding.AwayFromZero);
        }
        else
        {
            var previousValue = previousQty * AverageCost;
            var incomingValue = baseQuantity * inboundUnitCost;
            AverageCost = decimal.Round((previousValue + incomingValue) / (previousQty + baseQuantity), 4, MidpointRounding.AwayFromZero);
        }

        TotalQuantityOnHand = previousQty + baseQuantity;
    }

    public decimal ApplyOutbound(decimal baseQuantity)
    {
        if (baseQuantity <= 0)
            throw new DomainException("Outbound base quantity must be greater than zero.");

        if (baseQuantity != decimal.Truncate(baseQuantity))
            throw new DomainException("Base quantity must be a whole number (integer).");

        var snapshotCost = AverageCost;
        TotalQuantityOnHand -= baseQuantity;
        return snapshotCost;
    }

    public void ReverseInbound(decimal originalBaseQuantity, decimal originalUnitCost)
    {
        if (originalBaseQuantity <= 0)
            throw new DomainException("Reversed inbound quantity must be greater than zero.");

        if (originalBaseQuantity != decimal.Truncate(originalBaseQuantity))
            throw new DomainException("Base quantity must be a whole number (integer).");

        var remainingQty = TotalQuantityOnHand - originalBaseQuantity;
        if (remainingQty <= 0m)
        {
            AverageCost = 0m;
        }
        else
        {
            var remainingValue = (TotalQuantityOnHand * AverageCost) - (originalBaseQuantity * originalUnitCost);
            AverageCost = remainingValue <= 0m
                ? 0m
                : decimal.Round(remainingValue / remainingQty, 4, MidpointRounding.AwayFromZero);
        }

        TotalQuantityOnHand = remainingQty;
    }

    public void ReverseOutbound(decimal originalBaseQuantity, decimal historicalUnitCost) =>
        ApplyInbound(originalBaseQuantity, historicalUnitCost);

    public decimal DeductFractionalRemainder(decimal expectedRemainder)
    {
        TotalQuantityOnHand = StockBalance.DeductValidatedFractionalRemainder(TotalQuantityOnHand, expectedRemainder);
        return AverageCost;
    }
}

/// <summary>
/// Maintains Moving Weighted Average Cost per (Warehouse, Product) cleanly and atomically.
/// </summary>
public class WarehouseProductCost : BaseEntity
{
    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public decimal TotalQuantityOnHand { get; set; }
    public decimal AverageCost { get; set; }

    public void ApplyInbound(decimal baseQuantity, decimal inboundUnitCost)
    {
        if (baseQuantity <= 0)
            throw new DomainException("Inbound base quantity must be greater than zero.");

        if (baseQuantity != decimal.Truncate(baseQuantity))
            throw new DomainException("Base quantity must be a whole number (integer).");

        if (inboundUnitCost < 0)
            throw new DomainException("Inbound unit cost cannot be negative.");

        var previousQty = TotalQuantityOnHand;
        if (previousQty <= 0m)
        {
            AverageCost = decimal.Round(inboundUnitCost, 4, MidpointRounding.AwayFromZero);
        }
        else
        {
            var previousValue = previousQty * AverageCost;
            var incomingValue = baseQuantity * inboundUnitCost;
            AverageCost = decimal.Round((previousValue + incomingValue) / (previousQty + baseQuantity), 4, MidpointRounding.AwayFromZero);
        }

        TotalQuantityOnHand = previousQty + baseQuantity;
    }

    public decimal ApplyOutbound(decimal baseQuantity)
    {
        if (baseQuantity <= 0)
            throw new DomainException("Outbound base quantity must be greater than zero.");

        if (baseQuantity != decimal.Truncate(baseQuantity))
            throw new DomainException("Base quantity must be a whole number (integer).");

        var snapshotCost = AverageCost;
        TotalQuantityOnHand -= baseQuantity;
        return snapshotCost;
    }

    public void ReverseInbound(decimal originalBaseQuantity, decimal originalUnitCost)
    {
        if (originalBaseQuantity <= 0)
            throw new DomainException("Reversed inbound quantity must be greater than zero.");

        if (originalBaseQuantity != decimal.Truncate(originalBaseQuantity))
            throw new DomainException("Base quantity must be a whole number (integer).");

        var remainingQty = TotalQuantityOnHand - originalBaseQuantity;
        if (remainingQty <= 0m)
        {
            AverageCost = 0m;
        }
        else
        {
            var remainingValue = (TotalQuantityOnHand * AverageCost) - (originalBaseQuantity * originalUnitCost);
            AverageCost = remainingValue <= 0m
                ? 0m
                : decimal.Round(remainingValue / remainingQty, 4, MidpointRounding.AwayFromZero);
        }

        TotalQuantityOnHand = remainingQty;
    }

    public void ReverseOutbound(decimal originalBaseQuantity, decimal historicalUnitCost) =>
        ApplyInbound(originalBaseQuantity, historicalUnitCost);

    public decimal DeductFractionalRemainder(decimal expectedRemainder)
    {
        TotalQuantityOnHand = StockBalance.DeductValidatedFractionalRemainder(TotalQuantityOnHand, expectedRemainder);
        return AverageCost;
    }
}

public class StockTransaction : BaseEntity
{
    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int? ProductBatchId { get; set; }
    public ProductBatch? ProductBatch { get; set; }

    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;

    public decimal Quantity { get; set; }
    public decimal BaseQuantity { get; set; }
    public StockStatus StockStatus { get; set; }
    public StockMovementDirection Direction { get; set; }

    public decimal UnitCost { get; set; }
    public decimal TotalCost { get; set; }
    public decimal BalanceAfter { get; set; }

    public StockReferenceType ReferenceType { get; set; }
    public int ReferenceId { get; set; }
    public int ReferenceLineId { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public bool IsReversal { get; set; }

    public DateTimeOffset TransactionDateUtc { get; set; }
    public int? UserId { get; set; }
    public string? Username { get; set; }
    public string? Notes { get; set; }
}
