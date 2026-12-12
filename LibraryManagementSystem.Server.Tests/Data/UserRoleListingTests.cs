using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Services.Roles;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // The user list joins Identity's two role tables through their repositories, which only the database can run.
    public sealed class UserRoleListingTests : ThrowawayDatabaseTests
    {
        [PostgresFact]
        public async Task Every_user_is_listed_with_their_roles_in_name_order()
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            foreach (var role in new[] { "Student", "Librarian" })
            {
                Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
            }

            var zoe = new ApplicationUser { UserName = "zoe", Email = "zoe@example.test" };
            var adam = new ApplicationUser { UserName = "adam", Email = "adam@example.test" };
            Assert.True((await users.CreateAsync(zoe)).Succeeded);
            Assert.True((await users.CreateAsync(adam)).Succeeded);
            Assert.True((await users.AddToRolesAsync(zoe, ["Student", "Librarian"])).Succeeded);

            var listed = await ActivatorUtilities.CreateInstance<UserRoleService>(scope.ServiceProvider).GetUsersAsync();

            Assert.Equal([adam.Id, zoe.Id], listed.Select(entry => entry.User.Id));
            Assert.Empty(listed[0].Roles);
            Assert.Equal(["Librarian", "Student"], listed[1].Roles);
        }
    }
}
