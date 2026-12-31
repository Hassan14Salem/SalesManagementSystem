using SalesSystem.Contracts.Common;

namespace SalesSystem.Contracts.MasterData;

// Product Categories
public sealed record ProductCategoryDto(
    int Id,
    string NameAr,
    string NameEn,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class ProductCategoryFilterRequest : PagedRequest
{
    public bool? IsActive { get; init; }
}

public sealed record CreateProductCategoryRequest(string NameAr, string NameEn, bool IsActive = true);

public sealed record UpdateProductCategoryRequest(string NameAr, string NameEn, bool IsActive, byte[] RowVersion);

// Units
public sealed record UnitDto(
    int Id,
    string NameAr,
    string NameEn,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class UnitFilterRequest : PagedRequest
{
    public bool? IsActive { get; init; }
}

public sealed record CreateUnitRequest(string NameAr, string NameEn, bool IsActive = true);

public sealed record UpdateUnitRequest(string NameAr, string NameEn, bool IsActive, byte[] RowVersion);

// Products & Product Units
public sealed record ProductUnitDto(
    int Id,
    int UnitId,
    string UnitNameAr,
    string UnitNameEn,
    decimal ConversionFactor,
    bool IsPurchaseUnit,
    bool IsSalesUnit);

public sealed record SaveProductUnitRequest(
    int UnitId,
    decimal ConversionFactor,
    bool IsPurchaseUnit,
    bool IsSalesUnit);

public sealed record ProductDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    string? Description,
    int CategoryId,
    string CategoryNameAr,
    string CategoryNameEn,
    int BaseUnitId,
    string BaseUnitNameAr,
    string BaseUnitNameEn,
    decimal DefaultSellingPrice,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed record ProductDetailDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    string? Description,
    int CategoryId,
    string CategoryNameAr,
    string CategoryNameEn,
    int BaseUnitId,
    string BaseUnitNameAr,
    string BaseUnitNameEn,
    decimal DefaultSellingPrice,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion,
    IReadOnlyList<ProductUnitDto> AdditionalUnits);

public sealed class ProductFilterRequest : PagedRequest
{
    public int? CategoryId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record CreateProductRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Description,
    int CategoryId,
    int BaseUnitId,
    decimal DefaultSellingPrice,
    bool IsActive,
    IReadOnlyList<SaveProductUnitRequest> AdditionalUnits);

public sealed record UpdateProductRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Description,
    int CategoryId,
    int BaseUnitId,
    decimal DefaultSellingPrice,
    bool IsActive,
    byte[] RowVersion,
    IReadOnlyList<SaveProductUnitRequest> AdditionalUnits);

// Product Batches
public sealed record ProductBatchDto(
    int Id,
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string BatchNumber,
    DateOnly? ProductionDate,
    DateOnly? ExpirationDate,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class ProductBatchFilterRequest : PagedRequest
{
    public int? ProductId { get; init; }
    public bool? IsActive { get; init; }
    public DateOnly? ExpiringBefore { get; init; }
}

public sealed record CreateProductBatchRequest(
    int ProductId,
    string BatchNumber,
    DateOnly? ProductionDate,
    DateOnly? ExpirationDate,
    bool IsActive = true);

public sealed record UpdateProductBatchRequest(
    int ProductId,
    string BatchNumber,
    DateOnly? ProductionDate,
    DateOnly? ExpirationDate,
    bool IsActive,
    byte[] RowVersion);
