using SalesSystem.Domain.Common;

namespace SalesSystem.Domain.Entities.MasterData;

public class Customer : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public int AreaId { get; set; }
    public Area Area { get; set; } = null!;
    public string? DetailedAddress { get; set; }
    public decimal CreditLimit { get; set; }
    public bool HasUnlimitedCredit { get; set; }
    public int? SalesRepresentativeId { get; set; }
    public SalesRepresentative? SalesRepresentative { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<CustomerSalesRepresentativeAssignment> SalesRepresentativeAssignments { get; set; } = new List<CustomerSalesRepresentativeAssignment>();
}

public class CustomerSalesRepresentativeAssignment : BaseEntity
{
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public int SalesRepresentativeId { get; set; }
    public SalesRepresentative SalesRepresentative { get; set; } = null!;

    public DateTimeOffset AssignedAtUtc { get; set; }
    public string AssignedBy { get; set; } = string.Empty;
    public DateTimeOffset? EndedAtUtc { get; set; }
    public string? EndedBy { get; set; }
    public bool IsCurrent { get; set; } = true;
    public string? Notes { get; set; }
}

public class Supplier : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public int AreaId { get; set; }
    public Area Area { get; set; } = null!;
    public string? DetailedAddress { get; set; }
    public bool IsActive { get; set; } = true;
}
