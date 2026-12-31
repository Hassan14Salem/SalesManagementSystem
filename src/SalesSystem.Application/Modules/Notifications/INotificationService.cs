using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Notifications;

namespace SalesSystem.Application.Modules.Notifications;

public interface INotificationService
{
    Task<Result<PagedResult<NotificationDto>>> GetNotificationsAsync(
        NotificationFilterRequest request,
        CancellationToken ct = default);

    Task<Result<NotificationSummaryDto>> GetSummaryAsync(
        CancellationToken ct = default);

    Task<Result> MarkAsReadAsync(
        int notificationId,
        CancellationToken ct = default);

    Task<Result> MarkAllAsReadAsync(
        NotificationCategory? category = null,
        CancellationToken ct = default);

    Task<Result<int>> GenerateNotificationsAsync(
        CancellationToken ct = default);

    Task<Result<NotificationSettingsDto>> GetSettingsAsync(
        CancellationToken ct = default);

    Task<Result<NotificationSettingsDto>> UpdateSettingsAsync(
        UpdateNotificationSettingsRequest request,
        CancellationToken ct = default);
}
