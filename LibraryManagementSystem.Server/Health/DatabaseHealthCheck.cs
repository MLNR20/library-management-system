using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LibraryManagementSystem.Server.Health
{
    // Ready means the API can reach its database and the tables are there. It asks the cheapest question that needs both:
    // is there any genre row? A hosted database that was paused wakes on the first connection, so it gets a few seconds
    // before the check gives up.
    public class DatabaseHealthCheck(IUnitOfWork unitOfWork, ILogger<DatabaseHealthCheck> logger) : IHealthCheck
    {
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext healthContext, CancellationToken cancellationToken = default)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(Timeout);

            try
            {
                await unitOfWork.Repository<Genre>().AnyAsync(_ => true, limit.Token);

                return HealthCheckResult.Healthy("The database answered.");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("The database did not answer within {Seconds} seconds", Timeout.TotalSeconds);

                return HealthCheckResult.Unhealthy($"The database did not answer within {Timeout.TotalSeconds:0} seconds.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The answer goes to anyone who asks, so it says only that the check failed; the reason goes to the log.
                logger.LogWarning(ex, "The database health check failed");

                return HealthCheckResult.Unhealthy("The database check failed.");
            }
        }
    }
}
