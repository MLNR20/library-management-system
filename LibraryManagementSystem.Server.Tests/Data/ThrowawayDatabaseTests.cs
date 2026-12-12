using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // Gives each test its own PostgreSQL database and drops it afterwards. See PostgresFactAttribute for how to run these.
    public abstract class ThrowawayDatabaseTests : IAsyncLifetime
    {
        private readonly string databaseName = $"lms_test_{Guid.NewGuid():N}";
        private readonly string? server = Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable);

        // Retries on, as in Program.cs: a transaction the database refuses is run again.
        protected ApplicationDbContext NewContext(params IInterceptor[] interceptors) => new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                // Always the throwaway name, whatever the variable says: DisposeAsync drops this database.
                .UseNpgsql(
                    new NpgsqlConnectionStringBuilder(server) { Database = databaseName }.ConnectionString,
                    npgsql => npgsql.EnableRetryOnFailure())
                .AddInterceptors(interceptors)
                .Options);

        // The database, repositories and Identity wired up as in Program.cs, for code that asks the container for them.
        protected ServiceProvider NewServices(params IInterceptor[] interceptors)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddScoped(_ => NewContext(interceptors));
            services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddIdentityCore<ApplicationUser>()
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>();

            return services.BuildServiceProvider(validateScopes: true);
        }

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

    // Runs something else, once, just before the first save: after this side has read, and before it writes.
    public sealed class RunBeforeFirstSave(Func<Task> interruption) : SaveChangesInterceptor
    {
        private int saves;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref saves) == 1)
            {
                await interruption();
            }

            return result;
        }
    }

    // Holds the first two saves until both have arrived, so both sides have done their reading before either writes.
    // Later saves, such as a retry, pass straight through.
    public sealed class HoldUntilBothAreSaving : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int arrived;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref arrived) >= 2)
            {
                bothArrived.TrySetResult();
            }

            await bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            return result;
        }
    }
}
