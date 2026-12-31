using SalesSystem.Contracts.Common;

namespace SalesSystem.Contracts.MasterData;

// Countries
public sealed record CountryDto(
    int Id,
    string NameAr,
    string NameEn,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class CountryFilterRequest : PagedRequest
{
    public bool? IsActive { get; init; }
}

public sealed record CreateCountryRequest(string NameAr, string NameEn, bool IsActive = true);

public sealed record UpdateCountryRequest(string NameAr, string NameEn, bool IsActive, byte[] RowVersion);

// Cities
public sealed record CityDto(
    int Id,
    int CountryId,
    string CountryNameAr,
    string CountryNameEn,
    string NameAr,
    string NameEn,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class CityFilterRequest : PagedRequest
{
    public int? CountryId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record CreateCityRequest(int CountryId, string NameAr, string NameEn, bool IsActive = true);

public sealed record UpdateCityRequest(int CountryId, string NameAr, string NameEn, bool IsActive, byte[] RowVersion);

// Areas
public sealed record AreaDto(
    int Id,
    int CityId,
    string CityNameAr,
    string CityNameEn,
    int CountryId,
    string CountryNameAr,
    string CountryNameEn,
    string NameAr,
    string NameEn,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class AreaFilterRequest : PagedRequest
{
    public int? CountryId { get; init; }
    public int? CityId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record CreateAreaRequest(int CityId, string NameAr, string NameEn, bool IsActive = true);

public sealed record UpdateAreaRequest(int CityId, string NameAr, string NameEn, bool IsActive, byte[] RowVersion);
