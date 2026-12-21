using System.Text.Json;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Health
{
    // Three probes for a host and an uptime monitor:
    //   /health/live  - the process is up and answering. No database, so a database outage never restarts the API.
    //   /health/ready - the API can also reach its database. 200 when it can, 503 when it cannot.
    //   /health/jobs  - the background jobs are running. Kept apart from ready, which the host watches: a failed
    //                   reminder run must not block a deploy or restart the API.
    // All are open to anyone and exempt from rate limiting, and neither says more than a status and a check name.
    public static class HealthEndpoints
    {
        public const string LivePath = "/health/live";
        public const string ReadyPath = "/health/ready";
        public const string ReadyTag = "ready";
        public const string JobsPath = "/health/jobs";
        public const string JobsTag = "jobs";

        // Reminders run daily; the two hours spare cover a clock change and a slow run.
        private static readonly TimeSpan RemindersSilence = TimeSpan.FromHours(26);

        public static IServiceCollection AddApiHealthChecks(this IServiceCollection services)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<JobHeartbeats>();

            services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("database", failureStatus: HealthStatus.Unhealthy, tags: [ReadyTag])
                // Two missed checks and five minutes to run.
                .AddJobCheck(JobNames.OverduePenalties, provider => TimeSpan.FromMinutes(5)
                    + 2 * TimeSpan.FromSeconds(provider.GetRequiredService<IOptions<BorrowingSettings>>().Value.PenaltyCheckSeconds))
                .AddJobCheck(JobNames.DueReminders, _ => RemindersSilence)
                .AddJobCheck(JobNames.SubscriptionWarnings, _ => RemindersSilence)
                // Two missed pings and a minute to run. Switched off, it is never overdue.
                .AddJobCheck(JobNames.DatabaseKeepAlive, provider =>
                    provider.GetRequiredService<IOptions<DatabaseKeepAliveSettings>>().Value.Seconds is > 0 and var seconds
                        ? TimeSpan.FromMinutes(1) + 2 * TimeSpan.FromSeconds(seconds)
                        : TimeSpan.MaxValue);

            return services;
        }

        public static IEndpointRouteBuilder MapApiHealthChecks(this IEndpointRouteBuilder endpoints)
        {
            endpoints.MapHealthChecks(LivePath, new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteAsync })
                .DisableRateLimiting();
            endpoints.MapHealthChecks(ReadyPath, new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadyTag), ResponseWriter = WriteAsync })
                .DisableRateLimiting();
            endpoints.MapHealthChecks(JobsPath, new HealthCheckOptions { Predicate = check => check.Tags.Contains(JobsTag), ResponseWriter = WriteAsync })
                .DisableRateLimiting();

            return endpoints;
        }

        private static IHealthChecksBuilder AddJobCheck(
            this IHealthChecksBuilder checks, string job, Func<IServiceProvider, TimeSpan> allowedSilence) =>
            checks.Add(new HealthCheckRegistration(
                job,
                provider => new JobHealthCheck(provider.GetRequiredService<JobHeartbeats>(), job, allowedSilence(provider)),
                HealthStatus.Unhealthy,
                [JobsTag]));

        public static Task WriteAsync(HttpContext context, HealthReport report)
        {
            context.Response.ContentType = "application/json";
            context.Response.Headers.CacheControl = "no-store";

            var body = new
            {
                status = report.Status.ToString(),
                checks = report.Entries.Select(entry => new
                {
                    name = entry.Key,
                    status = entry.Value.Status.ToString(),
                    durationMs = (int)entry.Value.Duration.TotalMilliseconds
                })
            };

            return context.Response.WriteAsync(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        }
    }
}
