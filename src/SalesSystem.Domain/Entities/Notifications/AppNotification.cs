using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;
using SalesSystem.Domain.Entities.Security;

namespace SalesSystem.Domain.Entities.Notifications;

public class AppNotification : AuditableEntity
{
    public NotificationCategory Category { get; set; }
    public NotificationType Type { get; set; }
    public NotificationSeverity Severity { get; set; }

    public string TitleAr { get; set; } = string.Empty;
    public string TitleEn { get; set; } = string.Empty;
    public string DescriptionAr { get; set; } = string.Empty;
    public string DescriptionEn { get; set; } = string.Empty;

    public DateTimeOffset TimestampUtc { get; set; }

    // Warehouse isolation: If set, only users authorized for this warehouse may view this notification
    public int? WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    // Permission isolation: If set, only users holding this permission may view this notification
    public string? RequiredPermission { get; set; }

    // Direct recipient (if targeted specifically to one user, or null if broadcast to permitted users)
    public int? TargetUserId { get; set; }
    public AppUser? TargetUser { get; set; }

    // Associated entity reference
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? ReferenceNumber { get; set; }

    // De-duplication key to prevent repeating identical notifications
    public string DeduplicationKey { get; set; } = string.Empty;

    // Status flags
    public bool IsDismissed { get; set; }
    public DateTimeOffset? DismissedAtUtc { get; set; }

    public ICollection<NotificationUserRead> ReadStates { get; set; } = new List<NotificationUserRead>();
}
