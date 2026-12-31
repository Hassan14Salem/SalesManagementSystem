namespace SalesSystem.Contracts.Sales;

public sealed record SalesRepresentativeTargetDto(
    int Id,
    int SalesRepresentativeId,
    string SalesRepresentativeCode,
    string SalesRepresentativeNameAr,
    string SalesRepresentativeNameEn,
    int FinancialYear,
    int Version,
    bool IsCurrent,
    decimal Month1Amount,
    decimal Month2Amount,
    decimal Month3Amount,
    decimal Month4Amount,
    decimal Month5Amount,
    decimal Month6Amount,
    decimal Month7Amount,
    decimal Month8Amount,
    decimal Month9Amount,
    decimal Month10Amount,
    decimal Month11Amount,
    decimal Month12Amount,
    decimal AnnualTargetAmount,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string CreatedBy,
    DateTimeOffset? SupersededAtUtc,
    string? SupersededBy);

public sealed record SetSalesRepresentativeTargetRequest(
    int SalesRepresentativeId,
    int FinancialYear,
    decimal Month1Amount,
    decimal Month2Amount,
    decimal Month3Amount,
    decimal Month4Amount,
    decimal Month5Amount,
    decimal Month6Amount,
    decimal Month7Amount,
    decimal Month8Amount,
    decimal Month9Amount,
    decimal Month10Amount,
    decimal Month11Amount,
    decimal Month12Amount,
    string? Notes = null);

public sealed record SalesTargetFilterRequest
{
    public int? SalesRepresentativeId { get; init; }
    public int? FinancialYear { get; init; }
    public bool IncludeHistory { get; init; }
}
