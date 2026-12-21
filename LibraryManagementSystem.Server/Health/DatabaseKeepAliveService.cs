using LibraryManagementSystem.Server.Settings;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Health
{
    // Background worker: every DatabaseKeepAlive:Seconds it runs the database health check, which keeps a hosted database
    // from pausing and records for /health/jobs whether it answered. It only runs while the API does: a host that puts the
    // API to sleep also needs something outside to keep calling it.
    public class DatabaseKeepAliveService(
        HealthCheckService healthChecks,
        IOptions<DatabaseKeepAliveSettings> options,
        JobHeartbeats heartbeats,
        ILogger<DatabaseKeepAliveService> logger) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (options.Value.Seconds <= 0)
            {
                return;
            }

            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.Seconds));
            try
            {
                do
                {
                    await PingAsync(stoppingToken);
                }
                while (await timer.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // The API is shutting down.
            }
        }

        public async Task PingAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var report = await healthChecks.CheckHealthAsync(
                    check => check.Tags.Contains(HealthEndpoints.ReadyTag), cancellationToken);

                if (report.Status == HealthStatus.Healthy)
                {
                    heartbeats.Succeeded(JobNames.DatabaseKeepAlive);
                }
                else
                {
                    // The check has already logged why.
                    heartbeats.Failed(JobNames.DatabaseKeepAlive);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad tick must not stop the service.
                heartbeats.Failed(JobNames.DatabaseKeepAlive);
                logger.LogError(ex, "Keeping the database awake failed");
            }
        }
    }
}
