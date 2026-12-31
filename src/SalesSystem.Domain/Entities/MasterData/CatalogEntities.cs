using SalesSystem.Domain.Common;

namespace SalesSystem.Domain.Entities.MasterData;

public class ProductCategory : AuditableEntity
{
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class Unit : AuditableEntity
{
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<Product> BaseUnitProducts { get; set; } = new List<Product>();
    public ICollection<ProductUnit> ProductUnits { get; set; } = new List<ProductUnit>();
}

public class Product : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int CategoryId { get; set; }
    public ProductCategory Category { get; set; } = null!;
    public int BaseUnitId { get; set; }
    public Unit BaseUnit { get; set; } = null!;
    public decimal DefaultSellingPrice { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<ProductUnit> ProductUnits { get; set; } = new List<ProductUnit>();
    public ICollection<ProductBatch> Batches { get; set; } = new List<ProductBatch>();

    /// <summary>
    /// Normalizes a quantity expressed in a product unit to the product's base unit.
    /// </summary>
    public decimal NormalizeToBaseUnit(decimal quantity, int unitId)
    {
        if (quantity < 0)
        {
            throw new DomainException("Quantity cannot be negative.");
        }

        if (quantity != decimal.Truncate(quantity))
        {
            throw new DomainException($"Quantity {quantity} must be a whole number (integer). Fractional quantities are not permitted.");
        }

        if (unitId == BaseUnitId)
        {
            return quantity;
        }

        var productUnit = ProductUnits.FirstOrDefault(u => u.UnitId == unitId)
            ?? throw new DomainException($"Unit {unitId} is not configured for product {Code}.");

        var baseQuantity = quantity * productUnit.ConversionFactor;
        if (baseQuantity != decimal.Truncate(baseQuantity))
        {
            throw new DomainException($"Converted base quantity {baseQuantity} must be a whole number (integer). Check unit conversion factor.");
        }

        return baseQuantity;
    }
}

public class ProductUnit : BaseEntity
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;
    public decimal ConversionFactor { get; set; }
    public bool IsPurchaseUnit { get; set; }
    public bool IsSalesUnit { get; set; }
}

public class ProductBatch : AuditableEntity
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string BatchNumber { get; set; } = string.Empty;
    public DateOnly? ProductionDate { get; set; }
    public DateOnly? ExpirationDate { get; set; }
    public bool IsActive { get; set; } = true;
}
