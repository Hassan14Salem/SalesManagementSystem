using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Security;

namespace SalesSystem.Domain.Entities.MasterData;

public class Employee : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public string? Department { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? NationalId { get; set; }
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    public bool IsActive { get; set; } = true;
}
