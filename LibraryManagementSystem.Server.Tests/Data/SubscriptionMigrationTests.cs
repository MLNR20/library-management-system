using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // The AddSubscriptions migration runs on a database that already has users, as the live one does. It builds the
    // database from the migrations (the other database tests build it from the model), so it has a database of its own.
    public sealed class SubscriptionMigrationTests : IAsyncLifetime
    {
        private const string BeforeSubscriptions = "20261129214826_AddReservationRowVersion";

        private readonly string databaseName = $"lms_migration_{Guid.NewGuid():N}";
        private readonly string? server = Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable);

        private ApplicationDbContext NewContext() => new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(new NpgsqlConnectionStringBuilder(server) { Database = databaseName }.ConnectionString)
                .Options);

        public Task InitializeAsync() => Task.CompletedTask;

        public async Task DisposeAsync()
        {
            if (!string.IsNullOrWhiteSpace(server))
            {
                await using var db = NewContext();
                await db.Database.EnsureDeletedAsync();
            }
        }

        [PostgresFact]
        public async Task Existing_accounts_get_an_active_one_month_subscription_and_no_account_gets_two()
        {
            await using var db = NewContext();
            await db.GetService<IMigrator>().MigrateAsync(BeforeSubscriptions);
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO "AspNetUsers" ("Id", "UserName", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled",
                    "LockoutEnabled", "AccessFailedCount", "IsActive", "FirstName", "LastName")
                VALUES ('old-1', 'old.one', false, false, false, false, 0, true, '', ''),
                       ('old-2', 'old.two', false, false, false, false, 0, false, '', '');
                """);

            await db.Database.MigrateAsync();

            var subscriptions = await db.Subscriptions.OrderBy(s => s.UserId).ToListAsync();
            Assert.Equal(["old-1", "old-2"], subscriptions.Select(s => s.UserId));
            Assert.All(subscriptions, s =>
            {
                Assert.Equal(SubscriptionStatus.Active, s.Status);
                Assert.InRange(s.ExpiresAtUtc, DateTime.UtcNow.AddDays(27), DateTime.UtcNow.AddDays(32));
                Assert.NotEqual(Guid.Empty, s.Id);
            });
        }

        [PostgresFact]
        public async Task An_empty_database_migrates_to_the_current_model()
        {
            await using var db = NewContext();

            await db.Database.MigrateAsync();

            Assert.Empty(await db.Subscriptions.ToListAsync());
            Assert.False(await db.Database.GetPendingMigrationsAsync() is { } pending && pending.Any());
        }
    }
}
