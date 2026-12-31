using SalesSystem.Application.Modules.Inventory;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Inventory;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class InventoryDomainAndCostTests
{
    [Fact]
    public void MovingWeightedAverageCost_HandlesInboundOutboundAndReversalAccurately()
    {
        var cost = new WarehouseProductCost { WarehouseId = 1, ProductId = 1 };

        // Receipt 1: 10 units @ 100.00 -> Avg = 100.00
        cost.ApplyInbound(10m, 100.00m);
        Assert.Equal(10m, cost.TotalQuantityOnHand);
        Assert.Equal(100.00m, cost.AverageCost);

        // Receipt 2: 10 units @ 150.00 -> Avg = (1000 + 1500) / 20 = 125.00
        cost.ApplyInbound(10m, 150.00m);
        Assert.Equal(20m, cost.TotalQuantityOnHand);
        Assert.Equal(125.00m, cost.AverageCost);

        // Issue 5 units -> snapshots 125.00, Avg unchanged
        var issuedCost = cost.ApplyOutbound(5m);
        Assert.Equal(125.00m, issuedCost);
        Assert.Equal(15m, cost.TotalQuantityOnHand);
        Assert.Equal(125.00m, cost.AverageCost);

        // Reverse Issue 5 units @ 125.00 -> back to 20 @ 125.00
        cost.ReverseOutbound(5m, issuedCost);
        Assert.Equal(20m, cost.TotalQuantityOnHand);
        Assert.Equal(125.00m, cost.AverageCost);

        // Reverse Receipt 2 (10 @ 150.00) -> back to 10 @ 100.00
        cost.ReverseInbound(10m, 150.00m);
        Assert.Equal(10m, cost.TotalQuantityOnHand);
        Assert.Equal(100.00m, cost.AverageCost);
    }

    [Fact]
    public void MovingWeightedAverageCost_RecoveringFromNegativeBalance_UsesInboundCostCleanly()
    {
        var cost = new WarehouseProductCost
        {
            WarehouseId = 1,
            ProductId = 1,
            TotalQuantityOnHand = -2m,
            AverageCost = 50m
        };

        cost.ApplyInbound(5m, 80.00m);
        Assert.Equal(3m, cost.TotalQuantityOnHand);
        Assert.Equal(80.00m, cost.AverageCost);
    }

    [Fact]
    public void InventoryDocument_Lifecycle_EnforcesDraftAndApprovedTransitions()
    {
        var doc = new InventoryDocument { DocumentNumber = "GRN-2026-000001" };

        doc.EnsureDraft();
        Assert.Throws<DomainException>(() => doc.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Cannot cancel draft"));

        doc.MarkApproved(DateTimeOffset.UtcNow, "admin");
        Assert.Equal(DocumentStatus.Approved, doc.Status);

        Assert.Throws<DomainException>(() => doc.EnsureDraft());
        Assert.Throws<DomainException>(() => doc.MarkApproved(DateTimeOffset.UtcNow, "admin"));
        Assert.Throws<DomainException>(() => doc.MarkCancelled(DateTimeOffset.UtcNow, "admin", " "));

        doc.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Entered wrong cost");
        Assert.Equal(DocumentStatus.Cancelled, doc.Status);
    }

    [Fact]
    public void CreateDocumentValidator_RejectsInvalidTransferAndStatusAdjustment()
    {
        var validator = new CreateInventoryDocumentValidator();

        var sameWhTransfer = new CreateInventoryDocumentRequest(
            InventoryDocumentType.WarehouseTransfer,
            null,
            new DateOnly(2026, 6, 1),
            1,
            1,
            "Return",
            null,
            [new InventoryDocumentLineRequest(1, null, 1, 5m, 0m, StockStatus.Available, null, null, null)]);

        var transferRes = validator.Validate(sameWhTransfer);
        Assert.False(transferRes.IsValid);
        Assert.Contains(transferRes.Errors, e => e.PropertyName == nameof(CreateInventoryDocumentRequest.DestinationWarehouseId));

        var sameStatusAdj = new CreateInventoryDocumentRequest(
            InventoryDocumentType.StockStatusAdjustment,
            null,
            new DateOnly(2026, 6, 1),
            1,
            null,
            "Status adj",
            null,
            [new InventoryDocumentLineRequest(1, null, 1, 2m, 0m, StockStatus.Available, StockStatus.Available, null, null)]);

        var adjRes = validator.Validate(sameStatusAdj);
        Assert.False(adjRes.IsValid);
    }
}
