using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Notifications;
using SalesSystem.Contracts.Notifications;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/notifications")]
public sealed class NotificationsController(INotificationService notificationService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] NotificationFilterRequest request,
        CancellationToken ct) =>
        (await notificationService.GetNotificationsAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct) =>
        (await notificationService.GetSummaryAsync(ct)).ToActionResult(HttpContext);

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkAsRead(int id, CancellationToken ct) =>
        (await notificationService.MarkAsReadAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllAsRead(
        [FromQuery] NotificationCategory? category,
        CancellationToken ct) =>
        (await notificationService.MarkAllAsReadAsync(category, ct)).ToActionResult(HttpContext);

    [HttpPost("generate")]
    public async Task<IActionResult> GenerateNotifications(CancellationToken ct) =>
        (await notificationService.GenerateNotificationsAsync(ct)).ToActionResult(HttpContext);

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings(CancellationToken ct) =>
        (await notificationService.GetSettingsAsync(ct)).ToActionResult(HttpContext);

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings(
        [FromBody] UpdateNotificationSettingsRequest request,
        CancellationToken ct) =>
        (await notificationService.UpdateSettingsAsync(request, ct)).ToActionResult(HttpContext);
}
