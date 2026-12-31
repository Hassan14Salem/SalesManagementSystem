using SalesSystem.Application.Modules.MasterData.Catalog;
using SalesSystem.Application.Modules.MasterData.Partners;
using SalesSystem.Application.Modules.MasterData.Warehouses;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class ValidatorTests
{
    [Fact]
    public void CreateWarehouseValidator_MainWarehouseWithSalesRep_Fails()
    {
        var validator = new CreateWarehouseValidator();
        var req = new CreateWarehouseRequest("WH-1", "الرئيسي", "Main", WarehouseType.Main, SalesRepresentativeId: 5);

        var result = validator.Validate(req);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateWarehouseRequest.SalesRepresentativeId));
    }

    [Fact]
    public void CreateProductValidator_DuplicateOrBaseUnitInAdditionalUnits_Fails()
    {
        var validator = new CreateProductValidator();

        var withBaseUnit = new CreateProductRequest(
            "P1", "صنف", "Item", null, 1, BaseUnitId: 1, 10m, true,
            [new SaveProductUnitRequest(1, 12m, true, true)]);
        Assert.False(validator.Validate(withBaseUnit).IsValid);

        var withDuplicateUnit = new CreateProductRequest(
            "P1", "صنف", "Item", null, 1, BaseUnitId: 1, 10m, true,
            [
                new SaveProductUnitRequest(2, 12m, true, true),
                new SaveProductUnitRequest(2, 24m, true, false)
            ]);
        Assert.False(validator.Validate(withDuplicateUnit).IsValid);

        var withZeroFactor = new CreateProductRequest(
            "P1", "صنف", "Item", null, 1, BaseUnitId: 1, 10m, true,
            [new SaveProductUnitRequest(2, 0m, true, true)]);
        Assert.False(validator.Validate(withZeroFactor).IsValid);
    }

    [Fact]
    public void CreateProductBatchValidator_ExpirationBeforeProduction_Fails()
    {
        var validator = new CreateProductBatchValidator();
        var req = new CreateProductBatchRequest(
            ProductId: 1,
            BatchNumber: "B-100",
            ProductionDate: new DateOnly(2026, 6, 1),
            ExpirationDate: new DateOnly(2026, 5, 1));

        var result = validator.Validate(req);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void CreateCustomerValidator_NegativeCreditLimitWhenNotUnlimited_Fails()
    {
        var validator = new CreateCustomerValidator();
        var req = new CreateCustomerRequest(
            "C-1", "عميل", "Customer", null, "bad-email", 1, null, -50m, HasUnlimitedCredit: false, SalesRepresentativeId: 1);

        var result = validator.Validate(req);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateCustomerRequest.CreditLimit));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateCustomerRequest.Email));
    }

    [Fact]
    public void CreateCustomerValidator_MissingSalesRepresentative_Fails()
    {
        var validator = new CreateCustomerValidator();
        var req = new CreateCustomerRequest(
            "C-1", "عميل", "Customer", null, null, 1, null, 0m, HasUnlimitedCredit: true, SalesRepresentativeId: 0);

        var result = validator.Validate(req);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateCustomerRequest.SalesRepresentativeId));
    }

    [Fact]
    public void CreateCustomerValidator_ValidSalesRepresentative_Succeeds()
    {
        var validator = new CreateCustomerValidator();
        var req = new CreateCustomerRequest(
            "C-1", "عميل", "Customer", null, null, 1, null, 0m, HasUnlimitedCredit: true, SalesRepresentativeId: 5);

        var result = validator.Validate(req);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void FilterValidator_PageSizeOver100_Fails()
    {
        var validator = new ProductFilterValidator();
        var req = new ProductFilterRequest { PageNumber = 1, PageSize = 101 };

        Assert.False(validator.Validate(req).IsValid);
    }
}
