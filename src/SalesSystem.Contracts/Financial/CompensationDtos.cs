namespace SalesSystem.Contracts.Financial;

public sealed record SalesRepresentativeSalaryDto(
    int Id,
    int SalesRepresentativeId,
    string SalesRepresentativeCode,
    string SalesRepresentativeNameAr,
    string SalesRepresentativeNameEn,
    decimal MonthlyBaseSalary,
    DateOnly EffectiveFromDate,
    DateOnly? EffectiveToDate,
    bool IsCurrent,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? VoucherNumber = null);

public sealed record EmployeeSalaryDto(
    int Id,
    int EmployeeId,
    string EmployeeCode,
    string EmployeeNameAr,
    string EmployeeNameEn,
    string? Department,
    string JobTitle,
    decimal MonthlyBaseSalary,
    DateOnly EffectiveFromDate,
    DateOnly? EffectiveToDate,
    bool IsCurrent,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? VoucherNumber = null);

public sealed record SalesRepresentativeIncentiveDto(
    int Id,
    int SalesRepresentativeId,
    string SalesRepresentativeCode,
    string SalesRepresentativeNameAr,
    string SalesRepresentativeNameEn,
    int Year,
    int Month,
    DateOnly TransactionDate,
    decimal Amount,
    string Description,
    string Status,
    DateTimeOffset CreatedAtUtc,
    string? VoucherNumber = null);

public sealed record EmployeeIncentiveDto(
    int Id,
    int EmployeeId,
    string EmployeeCode,
    string EmployeeNameAr,
    string EmployeeNameEn,
    string? Department,
    string JobTitle,
    int Year,
    int Month,
    DateOnly TransactionDate,
    decimal Amount,
    string Description,
    string Status,
    DateTimeOffset CreatedAtUtc,
    string? VoucherNumber = null);

public sealed record RepresentativeCompensationFilterRequest
{
    public int? RepresentativeId { get; init; }
    public int? Year { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record EmployeeCompensationFilterRequest
{
    public int? EmployeeId { get; init; }
    public int? Year { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}
