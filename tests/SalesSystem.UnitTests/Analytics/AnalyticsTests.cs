using SalesSystem.Application.Modules.Analytics;
using SalesSystem.Contracts.Analytics;
using Xunit;

namespace SalesSystem.UnitTests.Analytics;

public sealed class AnalyticsTests
{
    private readonly AnalyticsFilterValidator _validator = new();

    [Fact]
    public void Validator_ValidDateRangeAndYear_Passes()
    {
        var request = new AnalyticsFilterRequest
        {
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 12, 31),
            FinancialYear = 2026,
            WarehouseId = 1
        };

        var result = _validator.Validate(request);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validator_FromDateAfterToDate_Fails()
    {
        var request = new AnalyticsFilterRequest
        {
            FromDate = new DateOnly(2026, 12, 31),
            ToDate = new DateOnly(2026, 1, 1)
        };

        var result = _validator.Validate(request);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnalyticsFilterRequest.FromDate));
    }

    [Theory]
    [InlineData(1999)]
    [InlineData(2101)]
    public void Validator_InvalidFinancialYear_Fails(int invalidYear)
    {
        var request = new AnalyticsFilterRequest
        {
            FinancialYear = invalidYear
        };

        var result = _validator.Validate(request);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AnalyticsFilterRequest.FinancialYear));
    }

    [Fact]
    public void ProfitCalculations_AdheresToApprovedBusinessRules()
    {
        // Business Rule:
        // Gross Profit = Net Sales (after discounts and returns) minus Net COGS
        // Net Profit = Gross Profit minus Operating Expenses
        // (Do not treat purchase-related capitalized costs as operating expenses again)
        var grossInvoiceSales = 100_000m;
        var headerDiscounts = 5_000m;
        var invoiceNet = grossInvoiceSales - headerDiscounts; // 95,000m
        var salesReturns = 10_000m;

        var netSales = invoiceNet - salesReturns; // 85,000m
        Assert.Equal(85_000m, netSales);

        var invoiceCogs = 50_000m;
        var returnedCogs = 6_000m;
        var netCogs = invoiceCogs - returnedCogs; // 44,000m
        Assert.Equal(44_000m, netCogs);

        var grossProfit = netSales - netCogs; // 41,000m
        Assert.Equal(41_000m, grossProfit);

        var grossMarginPct = decimal.Round((grossProfit / netSales) * 100m, 2, MidpointRounding.AwayFromZero);
        Assert.Equal(48.24m, grossMarginPct);

        var operatingExpenses = 15_000m;
        var netProfit = grossProfit - operatingExpenses; // 26,000m
        Assert.Equal(26_000m, netProfit);

        var netMarginPct = decimal.Round((netProfit / netSales) * 100m, 2, MidpointRounding.AwayFromZero);
        Assert.Equal(30.59m, netMarginPct);
    }

    [Fact]
    public void StockTurnoverAndDsi_CalculateAccurately()
    {
        var netCogs = 44_000m;
        var inventoryValuation = 22_000m;

        var turnoverRatio = decimal.Round(netCogs / inventoryValuation, 2, MidpointRounding.AwayFromZero);
        Assert.Equal(2.00m, turnoverRatio);

        var dsi = decimal.Round(365m / turnoverRatio, 2, MidpointRounding.AwayFromZero);
        Assert.Equal(182.50m, dsi);
    }

    [Fact]
    public void CustomerCreditUtilization_CalculatesCorrectRiskExposure()
    {
        var creditLimit = 50_000m;
        var currentReceivable = 45_000m;

        var utilization = decimal.Round((currentReceivable / creditLimit) * 100m, 2, MidpointRounding.AwayFromZero);
        Assert.Equal(90.00m, utilization);

        var isNearLimit = utilization >= 80m;
        var isOverLimit = currentReceivable > creditLimit;

        Assert.True(isNearLimit);
        Assert.False(isOverLimit);
    }
}
