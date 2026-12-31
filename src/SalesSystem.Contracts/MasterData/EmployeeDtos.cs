namespace SalesSystem.Contracts.MasterData;

public sealed record EmployeeDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    string JobTitle,
    string? Department,
    string? Phone,
    string? Email,
    string? NationalId,
    int? UserId,
    string? Username,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed record EmployeeFilterRequest
{
    public string? Search { get; init; }
    public bool? IsActive { get; init; }
    public string? Department { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? SortBy { get; init; }
    public bool SortDescending { get; init; }
}

public sealed record CreateEmployeeRequest(
    string Code,
    string NameAr,
    string NameEn,
    string JobTitle,
    string? Department,
    string? Phone,
    string? Email,
    string? NationalId,
    int? UserId,
    bool IsActive = true);

public sealed record UpdateEmployeeRequest(
    string NameAr,
    string NameEn,
    string JobTitle,
    string? Department,
    string? Phone,
    string? Email,
    string? NationalId,
    int? UserId,
    bool IsActive,
    byte[] RowVersion);
