using SalesSystem.Contracts.Common;

namespace SalesSystem.Contracts.MasterData;

// Customers
public sealed record CustomerDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    string? Email,
    int AreaId,
    string AreaNameAr,
    string AreaNameEn,
    int CityId,
    string CityNameAr,
    string CityNameEn,
    int CountryId,
    string CountryNameAr,
    string CountryNameEn,
    string? DetailedAddress,
    decimal CreditLimit,
    bool HasUnlimitedCredit,
    int? SalesRepresentativeId,
    string? SalesRepresentativeCode,
    string? SalesRepresentativeNameAr,
    string? SalesRepresentativeNameEn,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class CustomerFilterRequest : PagedRequest
{
    public int? CountryId { get; init; }
    public int? CityId { get; init; }
    public int? AreaId { get; init; }
    public int? SalesRepresentativeId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record CreateCustomerRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    string? Email,
    int AreaId,
    string? DetailedAddress,
    decimal CreditLimit,
    bool HasUnlimitedCredit,
    int SalesRepresentativeId,
    bool IsActive = true);

public sealed record UpdateCustomerRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    string? Email,
    int AreaId,
    string? DetailedAddress,
    decimal CreditLimit,
    bool HasUnlimitedCredit,
    int SalesRepresentativeId,
    bool IsActive,
    byte[] RowVersion);

public sealed record CustomerSalesRepresentativeAssignmentDto(
    int Id,
    int CustomerId,
    int SalesRepresentativeId,
    string SalesRepresentativeCode,
    string SalesRepresentativeNameAr,
    string SalesRepresentativeNameEn,
    DateTimeOffset AssignedAtUtc,
    string AssignedBy,
    DateTimeOffset? EndedAtUtc,
    string? EndedBy,
    bool IsCurrent,
    string? Notes);

// Suppliers
public sealed record SupplierDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    string? Email,
    int AreaId,
    string AreaNameAr,
    string AreaNameEn,
    int CityId,
    string CityNameAr,
    string CityNameEn,
    int CountryId,
    string CountryNameAr,
    string CountryNameEn,
    string? DetailedAddress,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class SupplierFilterRequest : PagedRequest
{
    public int? CountryId { get; init; }
    public int? CityId { get; init; }
    public int? AreaId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record CreateSupplierRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    string? Email,
    int AreaId,
    string? DetailedAddress,
    bool IsActive = true);

public sealed record UpdateSupplierRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    string? Email,
    int AreaId,
    string? DetailedAddress,
    bool IsActive,
    byte[] RowVersion);
