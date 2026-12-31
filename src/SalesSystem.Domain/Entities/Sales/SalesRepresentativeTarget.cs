using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Domain.Entities.Sales;

public class SalesRepresentativeTarget : AuditableEntity
{
    public int SalesRepresentativeId { get; set; }
    public SalesRepresentative SalesRepresentative { get; set; } = null!;

    public int FinancialYear { get; set; }
    public int Version { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;

    public DateTimeOffset? SupersededAtUtc { get; set; }
    public string? SupersededBy { get; set; }

    public decimal Month1Amount { get; set; }
    public decimal Month2Amount { get; set; }
    public decimal Month3Amount { get; set; }
    public decimal Month4Amount { get; set; }
    public decimal Month5Amount { get; set; }
    public decimal Month6Amount { get; set; }
    public decimal Month7Amount { get; set; }
    public decimal Month8Amount { get; set; }
    public decimal Month9Amount { get; set; }
    public decimal Month10Amount { get; set; }
    public decimal Month11Amount { get; set; }
    public decimal Month12Amount { get; set; }

    public decimal AnnualTargetAmount { get; set; }
    public string? Notes { get; set; }

    public decimal GetMonthAmount(int month) => month switch
    {
        1 => Month1Amount,
        2 => Month2Amount,
        3 => Month3Amount,
        4 => Month4Amount,
        5 => Month5Amount,
        6 => Month6Amount,
        7 => Month7Amount,
        8 => Month8Amount,
        9 => Month9Amount,
        10 => Month10Amount,
        11 => Month11Amount,
        12 => Month12Amount,
        _ => 0m
    };
}
