using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Security;

namespace SalesSystem.Domain.Entities.MasterData;

public class SalesRepresentative : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    public bool IsActive { get; set; } = true;

    public Warehouse? DedicatedWarehouse { get; set; }
}

public class Warehouse : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public WarehouseType Type { get; set; }
    public int? SalesRepresentativeId { get; set; }
    public SalesRepresentative? SalesRepresentative { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<UserWarehouseAccess> UserAccesses { get; set; } = new List<UserWarehouseAccess>();
}
