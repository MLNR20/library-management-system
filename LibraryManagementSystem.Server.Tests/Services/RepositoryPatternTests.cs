using LibraryManagementSystem.Server.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Tests.Services
{
    public class RepositoryPatternTests
    {
        // Data access belongs behind IRepository<T> and IUnitOfWork. The classes in Data (the context, its audit
        // interceptor) and in Repositories are the only ones that work with Entity Framework's context itself.
        [Fact]
        public void Only_the_data_layer_asks_for_the_database_context()
        {
            var offenders = typeof(IUnitOfWork).Assembly.GetTypes()
                .Where(type => type.Namespace is { } name
                    && !name.EndsWith(".Data") && !name.EndsWith(".Repositories") && !name.EndsWith(".Migrations"))
                .Where(type => type.GetConstructors()
                    .SelectMany(constructor => constructor.GetParameters())
                    .Any(parameter => typeof(DbContext).IsAssignableFrom(parameter.ParameterType)))
                .Select(type => type.FullName);

            Assert.Empty(offenders);
        }
    }
}
