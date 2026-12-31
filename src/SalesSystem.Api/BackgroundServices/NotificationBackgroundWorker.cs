using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Modules.Notifications;

namespace SalesSystem.Api.BackgroundServices;

public sealed class NotificationBackgroundWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<NotificationBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("NotificationBackgroundWorker started.");

        // Grace period on startup to allow database initialization and seeding to settle
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            int refreshMinutes = 15;
            try
            {
                using var scope = scopeFactory.CreateScope();
                var settingsAccessor = scope.ServiceProvider.GetRequiredService<ISystemSettingsAccessor>();
                var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();

                var runtime = await settingsAccessor.GetRuntimeSettingsAsync(stoppingToken);
                refreshMinutes = Math.Clamp(runtime.NotificationRefreshMinutes, 1, 1440);

                var result = await notificationService.GenerateNotificationsAsync(stoppingToken);
                if (result.IsSuccess && result.Value > 0)
                {
                    logger.LogInformation("Background scan generated {Count} notifications.", result.Value);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error occurred during background notification generation scan.");
                refreshMinutes = 1; // Retry in 1 minute on failure
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(refreshMinutes), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        logger.LogInformation("NotificationBackgroundWorker stopping.");
    }
}
