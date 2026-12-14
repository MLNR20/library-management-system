using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LibraryManagementSystem.Server.Health
{
    // Unhealthy when a job's last run failed, or when it has not finished a run for longer than it ever should: a job that
    // is stuck or has stopped logs nothing, so only the silence gives it away.
    public class JobHealthCheck(JobHeartbeats heartbeats, string job, TimeSpan allowedSilence) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            var last = heartbeats.LastRun(job);

            var result =
                last is { Succeeded: false } ? HealthCheckResult.Unhealthy("The last run failed.")
                : heartbeats.Now - (last?.At ?? heartbeats.StartedAt) > allowedSilence ? HealthCheckResult.Unhealthy("The job is overdue.")
                : HealthCheckResult.Healthy();

            return Task.FromResult(result);
        }
    }
}
