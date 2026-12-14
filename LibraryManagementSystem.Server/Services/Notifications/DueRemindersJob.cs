using LibraryManagementSystem.Server.Health;
using LibraryManagementSystem.Server.Services.Notifications.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Services.Notifications
{
    // Scheduled job: once at startup and then every day at Reminders:RunAt it writes in-app reminders for students whose
    // books are due soon or overdue, and a warning for users whose subscription is about to run out. Running twice in a
    // day is harmless: the service writes one reminder per loan per day and one warning per subscription and expiry date.
    public class DueRemindersJob(
        IServiceScopeFactory scopeFactory,
        IOptions<ReminderSettings> options,
        JobHeartbeats heartbeats,
        ILogger<DueRemindersJob> logger) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var settings = options.Value;
            var zone = settings.ResolveTimeZone();

            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);

                var delay = ReminderSchedule.NextRunUtc(DateTime.UtcNow, settings.RunAt, zone) - DateTime.UtcNow;
                logger.LogInformation("Next reminder run in {Delay:hh\\:mm\\:ss}", delay);

                try
                {
                    await Task.Delay(delay, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private async Task RunOnceAsync(CancellationToken cancellationToken)
        {
            // Each kind runs on its own, so a failure in one never keeps the other from running.
            await RunAsync(JobNames.DueReminders, "Due-books reminders",
                (notifications, now, token) => notifications.CreateDueRemindersAsync(now, token), cancellationToken);
            await RunAsync(JobNames.SubscriptionWarnings, "Subscription warnings",
                (notifications, now, token) => notifications.CreateSubscriptionWarningsAsync(now, token), cancellationToken);
        }

        private async Task RunAsync(
            string job, string what, Func<INotificationService, DateTime, CancellationToken, Task<int>> write, CancellationToken cancellationToken)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();

                var created = await write(notifications, DateTime.UtcNow, cancellationToken);
                logger.LogInformation("{What} written: {Count}", what, created);
                heartbeats.Succeeded(job);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A failed run (database down, ...) must not stop the schedule; the next day tries again.
                heartbeats.Failed(job);
                logger.LogError(ex, "Writing {What} failed", what);
            }
        }
    }
}
