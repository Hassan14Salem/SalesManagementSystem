using SalesSystem.Application.Modules.OpeningBalances;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Import;
using Xunit;

namespace SalesSystem.UnitTests.OpeningBalances;

public sealed class OpeningBalanceValidationTests
{
    private readonly CreateInventoryOpeningBalanceValidator _inventoryValidator = new();
    private readonly CreateFinancialOpeningBalanceValidator _financialValidator = new();

    [Fact]
    public void Validate_InventoryOpening_RequiresPositiveQuantity_AndNonNegativeCost()
    {
        var invalidReq = new CreateInventoryOpeningBalanceRequest(
            1,
            DateOnly.FromDateTime(DateTime.UtcNow),
            "IOB-001",
            null,
            [
                new CreateInventoryOpeningBalanceLineRequest(
                    1,
                    null,
                    null,
                    null,
                    1,
                    0m, // Invalid: Quantity must be > 0
                    -5m, // Invalid: Cost must be >= 0
                    StockStatus.Available,
                    null)
            ]);

        var result = _inventoryValidator.Validate(invalidReq);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName.Contains("Quantity"));
        Assert.Contains(result.Errors, e => e.PropertyName.Contains("UnitCost"));
    }

    [Fact]
    public void Validate_FinancialOpening_RequiresCustomer_WhenCustomerReceivable()
    {
        var invalidReq = new CreateFinancialOpeningBalanceRequest(
            FinancialOpeningType.CustomerReceivable,
            null, // Invalid: CustomerId required
            null,
            null,
            DateOnly.FromDateTime(DateTime.UtcNow),
            1000m,
            null);

        var result = _financialValidator.Validate(invalidReq);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateFinancialOpeningBalanceRequest.CustomerId));
    }

    [Fact]
    public void Validate_FinancialOpening_RequiresPositiveAmount()
    {
        var invalidReq = new CreateFinancialOpeningBalanceRequest(
            FinancialOpeningType.CashTreasury,
            null,
            null,
            null,
            DateOnly.FromDateTime(DateTime.UtcNow),
            0m, // Invalid: Amount must be > 0
            null);

        var result = _financialValidator.Validate(invalidReq);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateFinancialOpeningBalanceRequest.Amount));
    }
}
