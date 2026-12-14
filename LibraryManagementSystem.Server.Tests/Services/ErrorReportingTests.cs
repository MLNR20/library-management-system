using LibraryManagementSystem.Server.Health;
using LibraryManagementSystem.Server.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Sentry;
using Sentry.AspNetCore;
using Serilog;

namespace LibraryManagementSystem.Server.Tests.Services
{
    // The API's own logging and Sentry wiring, end to end. Every event is caught just before it would be sent and thrown
    // away, and the address points at a closed port, so nothing leaves the machine.
    public class ErrorReportingTests
    {
        private readonly List<SentryEvent> sent = [];

        private WebApplication Build()
        {
            var builder = WebApplication.CreateBuilder();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sentry:Dsn"] = "http://key@127.0.0.1:1/1",
                ["Sentry:AutoSessionTracking"] = "false"
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.AddApiLogging();
            builder.Services.Configure<SentryAspNetCoreOptions>(options => options.SetBeforeSend((sentryEvent, hint) =>
            {
                if (SentryFilter.BeforeSend(sentryEvent, hint) is { } kept)
                {
                    sent.Add(kept);
                }

                return null;
            }));

            return builder.Build();
        }

        private static Microsoft.Extensions.Logging.ILogger LoggerFor(WebApplication app, string category) =>
            app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(category);

        [Fact]
        public async Task An_error_that_is_only_logged_reaches_sentry()
        {
            await using var app = Build();

            LoggerFor(app, "LibraryManagementSystem.Server.Services.Email.EmailQueue")
                .LogError(new InvalidOperationException("the mail server said no"), "Could not send");

            var sentryEvent = Assert.Single(sent);
            Assert.Equal("the mail server said no", sentryEvent.Exception?.Message);
        }

        [Fact]
        public async Task Serilog_is_the_only_thing_that_prints_so_no_line_appears_twice()
        {
            await using var app = Build();

            var others = app.Services.GetServices<ILoggerProvider>()
                .Where(provider => !provider.GetType().Namespace!.StartsWith("Sentry", StringComparison.Ordinal));

            Assert.Empty(others);
        }

        [Fact]
        public async Task The_frameworks_echo_is_dropped_and_the_real_report_of_the_same_exception_still_goes()
        {
            await using var app = Build();
            var failure = new InvalidOperationException("the database is gone");

            LoggerFor(app, "Microsoft.EntityFrameworkCore.Query").LogError(failure, "An exception occurred while iterating");
            Assert.Empty(sent);
            LoggerFor(app, "LibraryManagementSystem.Server.Services.Notifications.DueRemindersJob").LogError(failure, "Writing failed");

            Assert.Single(sent);
        }

        [Fact]
        public async Task A_failing_health_probe_sends_nothing()
        {
            var app = Build();
            await using var _ = app;
            app.UseSerilogRequestLogging(options => options.GetLevel = ConsoleLogging.RequestLevel);
            app.MapGet("/health/ready", async (ILoggerFactory loggers) =>
            {
                // What the health check service logs for an unhealthy check.
                loggers.CreateLogger("Microsoft.Extensions.Diagnostics.HealthChecks.DefaultHealthCheckService")
                    .LogError("Health check database with status Unhealthy completed");
                await Task.CompletedTask;

                return Microsoft.AspNetCore.Http.Results.StatusCode(503);
            });
            await app.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

            var response = await client.GetAsync("/health/ready");
            await app.StopAsync();

            Assert.Equal(503, (int)response.StatusCode);
            Assert.Empty(sent);
        }

        [Fact]
        public async Task Email_addresses_are_blanked_out_of_what_is_sent()
        {
            await using var app = Build();

            LoggerFor(app, "LibraryManagementSystem.Server.Services.Email.EmailQueue").LogError(
                new InvalidOperationException("Mailbox unavailable <reader.name+books@mail.example.test>"), "Could not send");

            var value = Assert.Single(Assert.Single(sent).SentryExceptions!).Value;
            Assert.Equal("Mailbox unavailable <[email]>", value);
        }
    }
}
