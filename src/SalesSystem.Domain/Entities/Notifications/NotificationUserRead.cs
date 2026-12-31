using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Security;

namespace SalesSystem.Domain.Entities.Notifications;

public class NotificationUserRead : BaseEntity
{
    public int NotificationId { get; set; }
    public AppNotification Notification { get; set; } = null!;

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public bool IsRead { get; set; } = true;
    public DateTimeOffset ReadAtUtc { get; set; }
}
