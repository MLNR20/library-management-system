using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LibraryManagementSystem.Server.Health
{
    // Two probes for a host and an uptime monitor:
    //   /health/live  - the process is up and answering. No database, so a database outage never restarts the API.
    //   /health/ready - the API can also reach its database. 200 when it can, 503 when it cannot.
    // Both are open to anyone and exempt from rate limiting, and neither says more than a status and a check name.
    public static class HealthEndpoints
    {
        public const string LivePath = "/health/live";
        public const string ReadyPath = "/health/ready";
        public const string ReadyTag = "ready";

        public static IServiceCollection AddApiHealthChecks(this IServiceCollection services)
        {
            services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("database", failureStatus: HealthStatus.Unhealthy, tags: [ReadyTag]);

            return services;
        }

        public static IEndpointRouteBuilder MapApiHealthChecks(this IEndpointRouteBuilder endpoints)
        {
            endpoints.MapHealthChecks(LivePath, new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteAsync })
                .DisableRateLimiting();
            endpoints.MapHealthChecks(ReadyPath, new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadyTag), ResponseWriter = WriteAsync })
                .DisableRateLimiting();

            return endpoints;
        }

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
