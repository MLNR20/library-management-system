using LibraryManagementSystem.Server.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LibraryManagementSystem.Server.Tests.Data
{
    public sealed class DataProtectionKeysDatabaseTests : ThrowawayDatabaseTests
    {
        // As a restarted container would: nothing carries over but the database.
        private ServiceProvider NewProcess()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddScoped(_ => NewContext());
            services.AddDataProtection()
                .SetApplicationName("LibraryManagementSystem")
                .PersistKeysToDbContext<ApplicationDbContext>();

            return services.BuildServiceProvider(validateScopes: true);
        }

        [PostgresFact]
        public async Task What_one_process_signs_the_next_one_can_read()
        {
            string signed;
            await using (var first = NewProcess())
            {
                signed = first.GetRequiredService<IDataProtectionProvider>().CreateProtector("reset").Protect("reader");
            }

            await using var second = NewProcess();
            var read = second.GetRequiredService<IDataProtectionProvider>().CreateProtector("reset").Unprotect(signed);

            Assert.Equal("reader", read);
            await using var db = NewContext();
            Assert.NotEmpty(await db.DataProtectionKeys.ToListAsync());
        }
    }
}
