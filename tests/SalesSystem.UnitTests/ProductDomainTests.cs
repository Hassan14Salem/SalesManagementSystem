using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class ProductDomainTests
{
    private static Product CreateSampleProduct() => new()
    {
        Code = "PRD-001",
        NameAr = "منتج تجريبي",
        NameEn = "Sample Product",
        BaseUnitId = 1,
        ProductUnits =
        [
            new ProductUnit { UnitId = 2, ConversionFactor = 12m, IsPurchaseUnit = true, IsSalesUnit = true },
            new ProductUnit { UnitId = 3, ConversionFactor = 144m, IsPurchaseUnit = true, IsSalesUnit = false }
        ]
    };

    [Fact]
    public void NormalizeToBaseUnit_WhenBaseUnit_ReturnsSameQuantity()
    {
        var product = CreateSampleProduct();
        Assert.Equal(5m, product.NormalizeToBaseUnit(5m, 1));
    }

    [Fact]
    public void NormalizeToBaseUnit_WhenBoxOrPallet_MultipliesByConversionFactor()
    {
        var product = CreateSampleProduct();
        Assert.Equal(24m, product.NormalizeToBaseUnit(2m, 2));
        Assert.Equal(288m, product.NormalizeToBaseUnit(2m, 3));
    }

    [Fact]
    public void NormalizeToBaseUnit_WhenFractionalQuantity_ThrowsDomainException()
    {
        var product = CreateSampleProduct();
        Assert.Throws<DomainException>(() => product.NormalizeToBaseUnit(1.5m, 3));
    }

    [Fact]
    public void NormalizeToBaseUnit_WhenNegativeQuantity_ThrowsDomainException()
    {
        var product = CreateSampleProduct();
        Assert.Throws<DomainException>(() => product.NormalizeToBaseUnit(-1m, 1));
    }

    [Fact]
    public void NormalizeToBaseUnit_WhenUnitNotConfigured_ThrowsDomainException()
    {
        var product = CreateSampleProduct();
        Assert.Throws<DomainException>(() => product.NormalizeToBaseUnit(1m, 999));
    }
}
