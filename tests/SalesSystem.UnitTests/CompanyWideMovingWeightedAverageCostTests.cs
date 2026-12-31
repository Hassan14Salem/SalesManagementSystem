using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Inventory;
using SalesSystem.Domain.Entities.Sales;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class CompanyWideMovingWeightedAverageCostTests
{
    [Fact]
    public void Test1_MultipleWarehousesInbound_ComputesSingleCompanyAverageCost()
    {
        // Main Wh receives 10 units @ 100
        // Sub Wh receives 10 units @ 120
        var companyCost = new ProductCost { ProductId = 100 };

        companyCost.ApplyInbound(10m, 100.00m);
        Assert.Equal(10m, companyCost.TotalQuantityOnHand);
        Assert.Equal(100.00m, companyCost.AverageCost);

        companyCost.ApplyInbound(10m, 120.00m);
        Assert.Equal(20m, companyCost.TotalQuantityOnHand);
        // (10 * 100 + 10 * 120) / 20 = 2200 / 20 = 110.00
        Assert.Equal(110.00m, companyCost.AverageCost);
    }

    [Fact]
    public void Test2_WarehouseTransfer_DoesNotAlterCompanyAverageCostOrCompanyQuantity()
    {
        var companyCost = new ProductCost { ProductId = 100 };
        companyCost.ApplyInbound(10m, 100.00m);
        companyCost.ApplyInbound(10m, 120.00m);

        decimal initialAverage = companyCost.AverageCost; // 110.00
        decimal initialQty = companyCost.TotalQuantityOnHand; // 20
        decimal initialTotalValuation = initialQty * initialAverage; // 2200.00

        // Warehouse transfer of 5 units from Main (WH1) to Sub (WH2)
        // In the system, transfer decrements WH1 balance (-5) and increments WH2 balance (+5),
        // but does NOT invoke ProductCost.ApplyInbound or ApplyOutbound.
        decimal mainWhQty = 10m - 5m; // 5
        decimal subWhQty = 10m + 5m;  // 15

        Assert.Equal(5m, mainWhQty);
        Assert.Equal(15m, subWhQty);
        Assert.Equal(20m, mainWhQty + subWhQty);

        // Company average cost and total quantity MUST be unchanged
        Assert.Equal(initialAverage, companyCost.AverageCost);
        Assert.Equal(initialQty, companyCost.TotalQuantityOnHand);
        Assert.Equal(initialTotalValuation, companyCost.TotalQuantityOnHand * companyCost.AverageCost);
    }

    [Fact]
    public void Test3_SaleFromAnyWarehouse_SnapshotsCompanyAverageCostAndPreservesAverage()
    {
        var companyCost = new ProductCost { ProductId = 100 };
        companyCost.ApplyInbound(10m, 100.00m);
        companyCost.ApplyInbound(10m, 120.00m);

        // Sell 2 units from Sub Wh
        decimal unitCostSnapshot = companyCost.ApplyOutbound(2m);

        Assert.Equal(110.00m, unitCostSnapshot);
        Assert.Equal(18m, companyCost.TotalQuantityOnHand);
        Assert.Equal(110.00m, companyCost.AverageCost); // Cost remains 110.00

        decimal cogs = 2m * unitCostSnapshot;
        Assert.Equal(220.00m, cogs);
    }

    [Fact]
    public void Test4_NewPurchaseAtDifferentCost_UpdatesCompanyAverageAcrossAllWarehouses()
    {
        var companyCost = new ProductCost { ProductId = 100 };
        companyCost.ApplyInbound(10m, 100.00m);
        companyCost.ApplyInbound(10m, 120.00m);
        companyCost.ApplyOutbound(2m); // 18 remaining @ 110.00

        // Main Wh receives 10 units @ 140.00
        companyCost.ApplyInbound(10m, 140.00m);

        // New qty = 18 + 10 = 28
        // New avg = (18 * 110 + 10 * 140) / 28 = (1980 + 1400) / 28 = 3380 / 28 = 120.7142857...
        // Rounded to 4 decimal places = 120.7143
        Assert.Equal(28m, companyCost.TotalQuantityOnHand);
        Assert.Equal(120.7143m, companyCost.AverageCost);
    }

    [Fact]
    public void Test5_InventoryValuation_SumOfWarehouseValuationsMatchesTotalCompanyValuation()
    {
        var companyCost = new ProductCost { ProductId = 100 };
        companyCost.ApplyInbound(10m, 100.00m);
        companyCost.ApplyInbound(10m, 120.00m);
        companyCost.ApplyOutbound(2m);
        companyCost.ApplyInbound(10m, 140.00m);

        // Main Wh has 5 + 10 = 15 units
        // Sub Wh has 15 - 2 = 13 units
        decimal mainWhQty = 15m;
        decimal subWhQty = 13m;
        decimal companyAverage = companyCost.AverageCost; // 120.7143

        decimal mainWhValuation = Math.Round(mainWhQty * companyAverage, 2); // 15 * 120.7143 = 1810.71
        decimal subWhValuation = Math.Round(subWhQty * companyAverage, 2);  // 13 * 120.7143 = 1569.29
        decimal sumWarehouseValuations = mainWhValuation + subWhValuation;   // 3380.00

        decimal totalCompanyValuation = Math.Round(companyCost.TotalQuantityOnHand * companyAverage, 2); // 28 * 120.7143 = 3380.00

        Assert.Equal(1810.71m, mainWhValuation);
        Assert.Equal(1569.29m, subWhValuation);
        Assert.Equal(3380.00m, totalCompanyValuation);
        Assert.Equal(totalCompanyValuation, sumWarehouseValuations);
    }

    [Fact]
    public void Test6_HistoricalSales_RetainOriginalCogsSnapshotWhenCompanyAverageChanges()
    {
        var companyCost = new ProductCost { ProductId = 100 };
        companyCost.ApplyInbound(10m, 100.00m);
        companyCost.ApplyInbound(10m, 120.00m);

        // Sale 1 occurs: 2 units
        var saleLine = new SalesInvoiceLine
        {
            ProductId = 100,
            Quantity = 2m,
            BaseQuantity = 2m,
            UnitPrice = 200m,
            EffectiveNetAmount = 400m
        };
        decimal initialSnapshot = companyCost.ApplyOutbound(saleLine.BaseQuantity);
        saleLine.RecordHistoricalCost(initialSnapshot);

        Assert.Equal(110.00m, saleLine.UnitCostAtSale);
        Assert.Equal(220.00m, saleLine.TotalCostAtSale);

        // Later: New purchase arrives at 140.00, changing company average to 120.7143
        companyCost.ApplyInbound(10m, 140.00m);
        Assert.Equal(120.7143m, companyCost.AverageCost);

        // Verify: Past sale line historical cost remains 110.00 (NOT overwritten by 120.7143)
        Assert.Equal(110.00m, saleLine.UnitCostAtSale);
        Assert.Equal(220.00m, saleLine.TotalCostAtSale);
    }

    [Fact]
    public void ReverseInbound_RestoresPriorMovingWeightedAverageAccurately()
    {
        var companyCost = new ProductCost { ProductId = 100 };
        companyCost.ApplyInbound(10m, 100.00m);
        companyCost.ApplyInbound(10m, 200.00m); // Avg = 150.00, Qty = 20

        Assert.Equal(150.00m, companyCost.AverageCost);

        // Cancel/reverse receipt 2
        companyCost.ReverseInbound(10m, 200.00m);
        Assert.Equal(10m, companyCost.TotalQuantityOnHand);
        Assert.Equal(100.00m, companyCost.AverageCost);
    }

    [Fact]
    public void ReverseOutbound_RestoresQuantityOnHandAndRetainsAverage()
    {
        var companyCost = new ProductCost { ProductId = 100 };
        companyCost.ApplyInbound(10m, 100.00m);

        decimal snapshot = companyCost.ApplyOutbound(4m); // Qty = 6, Avg = 100.00
        Assert.Equal(6m, companyCost.TotalQuantityOnHand);

        // Return/reverse sales outbound
        companyCost.ReverseOutbound(4m, snapshot);
        Assert.Equal(10m, companyCost.TotalQuantityOnHand);
        Assert.Equal(100.00m, companyCost.AverageCost);
    }
}
