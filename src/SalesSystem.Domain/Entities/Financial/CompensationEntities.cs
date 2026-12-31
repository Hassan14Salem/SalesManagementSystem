using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Domain.Entities.Financial;

public class SalesRepresentativeSalary : AuditableEntity
{
    public int SalesRepresentativeId { get; set; }
    public SalesRepresentative SalesRepresentative { get; set; } = null!;

    public decimal MonthlyBaseSalary { get; set; }
    public DateOnly EffectiveFromDate { get; set; }
    public DateOnly? EffectiveToDate { get; set; }
    public bool IsCurrent { get; set; } = true;
    public string? Notes { get; set; }
}

public class EmployeeSalary : AuditableEntity
{
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public decimal MonthlyBaseSalary { get; set; }
    public DateOnly EffectiveFromDate { get; set; }
    public DateOnly? EffectiveToDate { get; set; }
    public bool IsCurrent { get; set; } = true;
    public string? Notes { get; set; }
}

public class SalesRepresentativeIncentive : AuditableEntity
{
    public int SalesRepresentativeId { get; set; }
    public SalesRepresentative SalesRepresentative { get; set; } = null!;

    public int Year { get; set; }
    public int Month { get; set; }
    public DateOnly TransactionDate { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "Approved";
}

public class EmployeeIncentive : AuditableEntity
{
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public int Year { get; set; }
    public int Month { get; set; }
    public DateOnly TransactionDate { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "Approved";
}
