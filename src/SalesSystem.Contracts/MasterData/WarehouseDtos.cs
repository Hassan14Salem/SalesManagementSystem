using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.MasterData;

public sealed record SalesRepresentativeDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    int? UserId,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class SalesRepresentativeFilterRequest : PagedRequest
{
    public bool? IsActive { get; init; }
}

public sealed record CreateSalesRepresentativeRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    int? UserId,
    bool IsActive = true);

public sealed record UpdateSalesRepresentativeRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    int? UserId,
    bool IsActive,
    byte[] RowVersion);

public sealed record WarehouseDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    WarehouseType Type,
    int? SalesRepresentativeId,
    string? SalesRepresentativeNameAr,
    string? SalesRepresentativeNameEn,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class WarehouseFilterRequest : PagedRequest
{
    public WarehouseType? Type { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record CreateWarehouseRequest(
    string Code,
    string NameAr,
    string NameEn,
    WarehouseType Type,
    int? SalesRepresentativeId,
    bool IsActive = true);

public sealed record UpdateWarehouseRequest(
    string Code,
    string NameAr,
    string NameEn,
    WarehouseType Type,
    int? SalesRepresentativeId,
    bool IsActive,
    byte[] RowVersion);
