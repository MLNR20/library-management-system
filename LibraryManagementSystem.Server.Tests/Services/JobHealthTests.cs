using LibraryManagementSystem.Server.Health;
using LibraryManagementSystem.Server.Services.Borrowings;
using LibraryManagementSystem.Server.Services.Notifications;
using LibraryManagementSystem.Server.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Services
{
    // What /health/jobs says about a background job, and that the jobs report to it.
    public class JobHealthTests
    {
        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

            public override DateTimeOffset GetUtcNow() => Now;
        }

        private readonly Clock clock = new();
        private readonly JobHeartbeats heartbeats;

        public JobHealthTests() => heartbeats = new JobHeartbeats(clock);

        private async Task<HealthStatus> StatusAsync() =>
            (await new JobHealthCheck(heartbeats, "job", TimeSpan.FromHours(1)).CheckHealthAsync(new HealthCheckContext())).Status;

        [Fact]
        public async Task A_job_that_has_not_finished_yet_is_healthy_until_it_is_overdue()
        {
            Assert.Equal(HealthStatus.Healthy, await StatusAsync());

            clock.Now += TimeSpan.FromHours(2);

            Assert.Equal(HealthStatus.Unhealthy, await StatusAsync());
        }

        [Fact]
        public async Task A_failed_run_is_unhealthy_until_the_job_succeeds_again()
        {
            heartbeats.Failed("job");
            Assert.Equal(HealthStatus.Unhealthy, await StatusAsync());

            heartbeats.Succeeded("job");
            Assert.Equal(HealthStatus.Healthy, await StatusAsync());
        }

        [Fact]
        public async Task A_job_that_stops_running_becomes_unhealthy()
        {
            heartbeats.Succeeded("job");
            clock.Now += TimeSpan.FromMinutes(59);
            Assert.Equal(HealthStatus.Healthy, await StatusAsync());

            clock.Now += TimeSpan.FromMinutes(2);

            Assert.Equal(HealthStatus.Unhealthy, await StatusAsync());
        }

        // With no services registered each job's run throws, which is the failure path.
        private async Task RunUntilReportedAsync(BackgroundService service, params string[] jobs)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await service.StartAsync(limit.Token);
            while (jobs.Any(job => heartbeats.LastRun(job) is null))
            {
                await Task.Delay(20, limit.Token);
            }

            await service.StopAsync(limit.Token);
        }

        [Fact]
        public async Task The_overdue_monitor_reports_a_failed_run()
        {
            using var services = new ServiceCollection().BuildServiceProvider();
            using var monitor = new OverdueBorrowingMonitor(
                services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new BorrowingSettings()),
                heartbeats, NullLogger<OverdueBorrowingMonitor>.Instance);

            await RunUntilReportedAsync(monitor, JobNames.OverduePenalties);

            Assert.False(heartbeats.LastRun(JobNames.OverduePenalties)!.Value.Succeeded);
        }

        [Fact]
        public async Task The_reminders_job_reports_each_kind_of_run()
        {
            using var services = new ServiceCollection().BuildServiceProvider();
            using var job = new DueRemindersJob(
                services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new ReminderSettings()),
                heartbeats, NullLogger<DueRemindersJob>.Instance);

            await RunUntilReportedAsync(job, JobNames.DueReminders, JobNames.SubscriptionWarnings);

            Assert.False(heartbeats.LastRun(JobNames.DueReminders)!.Value.Succeeded);
            Assert.False(heartbeats.LastRun(JobNames.SubscriptionWarnings)!.Value.Succeeded);
        }
    }
}
