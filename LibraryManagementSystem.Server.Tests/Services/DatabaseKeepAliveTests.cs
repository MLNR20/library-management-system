using LibraryManagementSystem.Server.Health;
using LibraryManagementSystem.Server.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Services
{
    public class DatabaseKeepAliveTests
    {
        private readonly JobHeartbeats heartbeats = new(TimeProvider.System);

        // The service with a stand-in for the database check, which answers as told.
        private DatabaseKeepAliveService Service(Func<HealthCheckResult> database, int seconds = 240)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHealthChecks().AddCheck("database", database, tags: [HealthEndpoints.ReadyTag]);

            return new DatabaseKeepAliveService(
                services.BuildServiceProvider().GetRequiredService<HealthCheckService>(),
                Options.Create(new DatabaseKeepAliveSettings { Seconds = seconds }),
                heartbeats,
                NullLogger<DatabaseKeepAliveService>.Instance);
        }

        [Fact]
        public async Task A_database_that_answers_is_recorded_as_a_good_run()
        {
            await Service(() => HealthCheckResult.Healthy()).PingAsync();

            Assert.True(heartbeats.LastRun(JobNames.DatabaseKeepAlive)!.Value.Succeeded);
        }

        [Fact]
        public async Task A_database_that_does_not_answer_is_recorded_as_a_failed_run()
        {
            await Service(() => HealthCheckResult.Unhealthy()).PingAsync();

            Assert.False(heartbeats.LastRun(JobNames.DatabaseKeepAlive)!.Value.Succeeded);
        }

        [Fact]
        public async Task Switched_off_it_never_asks_the_database()
        {
            var asked = false;
            var service = Service(() => { asked = true; return HealthCheckResult.Healthy(); }, seconds: 0);

            await service.StartAsync(default);
            await service.ExecuteTask!;

            Assert.False(asked);
        }
    }
}
