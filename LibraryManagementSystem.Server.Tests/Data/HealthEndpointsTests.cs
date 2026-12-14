using System.Text.Json;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Health;
using LibraryManagementSystem.Server.Logging;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // The probes over real HTTP: a Kestrel host with the same health registration and request-id middleware as the API.
    public sealed class HealthEndpointsTests : ThrowawayDatabaseTests
    {
        // A server nothing listens on: refuses at once, so the check fails fast.
        private static ApplicationDbContext UnreachableContext() => new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql("Host=127.0.0.1;Port=1;Database=none;Username=nobody;Password=secret-password;Timeout=2;Command Timeout=2")
                .Options);

        private async Task<(WebApplication App, HttpClient Client)> StartAsync(bool databaseUp)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddScoped(_ => databaseUp ? NewContext() : UnreachableContext());
            builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
            builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
            builder.Services.AddOptions<BorrowingSettings>();
            builder.Services.AddApiHealthChecks();

            var app = builder.Build();
            app.UseMiddleware<RequestIdMiddleware>();
            app.MapApiHealthChecks();
            await app.StartAsync();

            return (app, new HttpClient { BaseAddress = new Uri(app.Urls.First()) });
        }

        private static async Task<(int Status, JsonElement Body, HttpResponseMessage Response)> GetAsync(HttpClient client, string path)
        {
            var response = await client.GetAsync(path);
            var text = await response.Content.ReadAsStringAsync();

            return ((int)response.StatusCode, JsonDocument.Parse(text).RootElement.Clone(), response);
        }

        [PostgresFact]
        public async Task Ready_and_live_answer_200_when_the_database_is_up()
        {
            var (app, client) = await StartAsync(databaseUp: true);
            await using var _ = app;

            var ready = await GetAsync(client, HealthEndpoints.ReadyPath);
            var live = await GetAsync(client, HealthEndpoints.LivePath);

            Assert.Equal(200, ready.Status);
            Assert.Equal("Healthy", ready.Body.GetProperty("status").GetString());
            var check = Assert.Single(ready.Body.GetProperty("checks").EnumerateArray());
            Assert.Equal("database", check.GetProperty("name").GetString());
            Assert.Equal("Healthy", check.GetProperty("status").GetString());
            Assert.Equal(200, live.Status);
            Assert.Empty(live.Body.GetProperty("checks").EnumerateArray());
        }

        [Fact]
        public async Task Ready_answers_503_when_the_database_cannot_be_reached_and_live_still_answers_200()
        {
            var (app, client) = await StartAsync(databaseUp: false);
            await using var _ = app;

            var ready = await GetAsync(client, HealthEndpoints.ReadyPath);
            var live = await GetAsync(client, HealthEndpoints.LivePath);

            Assert.Equal(503, ready.Status);
            Assert.Equal("Unhealthy", ready.Body.GetProperty("status").GetString());
            Assert.Equal(200, live.Status);
        }

        [Fact]
        public async Task A_failed_job_turns_the_jobs_probe_red_and_leaves_ready_and_live_alone()
        {
            var (app, client) = await StartAsync(databaseUp: false);
            await using var _ = app;
            var heartbeats = app.Services.GetRequiredService<JobHeartbeats>();

            var before = await GetAsync(client, HealthEndpoints.JobsPath);
            heartbeats.Failed(JobNames.DueReminders);
            var after = await GetAsync(client, HealthEndpoints.JobsPath);
            var ready = await GetAsync(client, HealthEndpoints.ReadyPath);

            Assert.Equal(200, before.Status);
            Assert.Equal(3, before.Body.GetProperty("checks").GetArrayLength());
            Assert.Equal(503, after.Status);
            var failed = Assert.Single(after.Body.GetProperty("checks").EnumerateArray(),
                check => check.GetProperty("status").GetString() == "Unhealthy");
            Assert.Equal(JobNames.DueReminders, failed.GetProperty("name").GetString());
            Assert.Equal("database", Assert.Single(ready.Body.GetProperty("checks").EnumerateArray()).GetProperty("name").GetString());
        }

        [Fact]
        public async Task The_answer_never_says_why_and_is_not_cached_and_carries_a_request_id()
        {
            var (app, client) = await StartAsync(databaseUp: false);
            await using var _ = app;

            var response = await client.GetAsync(HealthEndpoints.ReadyPath);
            var text = await response.Content.ReadAsStringAsync();

            Assert.DoesNotContain("secret-password", text);
            Assert.DoesNotContain("127.0.0.1", text);
            Assert.DoesNotContain("nobody", text);
            Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
            Assert.True(response.Headers.TryGetValues(RequestIdMiddleware.HeaderName, out var ids));
            Assert.False(string.IsNullOrWhiteSpace(ids!.Single()));
        }
    }
}
