using LibraryManagementSystem.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // A database of its own for each test, dropped afterwards. Skips without LMS_TEST_SQLSERVER (see BookConcurrencyTests).
    public abstract class ThrowawayDatabaseTests : IAsyncLifetime
    {
        private readonly string databaseName = $"LmsTest_{Guid.NewGuid():N}";
        private readonly string? server = Environment.GetEnvironmentVariable(SqlServerFactAttribute.Variable);

        protected ApplicationDbContext NewContext() => new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer($"{server};Database={databaseName}")
                .Options);

        public async Task InitializeAsync()
        {
            if (string.IsNullOrWhiteSpace(server))
            {
                return;
            }

            await using var db = NewContext();
            await db.Database.EnsureCreatedAsync();
        }

        public async Task DisposeAsync()
        {
            if (string.IsNullOrWhiteSpace(server))
            {
                return;
            }

            await using var db = NewContext();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
