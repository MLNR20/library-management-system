using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // Who a social sign-up becomes, against a real PostgreSQL. See PostgresFactAttribute.
    public sealed class ExternalSignInRoleDatabaseTests : ThrowawayDatabaseTests
    {
        private static ExternalIdentity Identity(string key = "key-1", string email = "grace@example.test") =>
            new("google", key, email, EmailVerified: true, Name: "Grace Hopper");

        private async Task<ExternalSignInResult> SignInAsync(ExternalIdentity identity)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();

            return await ActivatorUtilities.CreateInstance<ExternalSignInService>(scope.ServiceProvider).FindOrCreateAsync(identity);
        }

        private async Task<IList<string>> RolesOfAsync(string userId)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            return await users.GetRolesAsync((await users.FindByIdAsync(userId))!);
        }

        private async Task CreateRoleAsync(string name)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            Assert.True((await roles.CreateAsync(new IdentityRole(name))).Succeeded);
        }

        [PostgresFact]
        public async Task A_new_google_user_is_a_student()
        {
            await CreateRoleAsync(AppRoles.Student);

            var result = await SignInAsync(Identity());

            Assert.True(result.Created);
            Assert.Equal([AppRoles.Student], await RolesOfAsync(result.User!.Id));
        }

        [PostgresFact]
        public async Task Signing_in_again_does_not_give_back_a_role_that_was_taken_away()
        {
            await CreateRoleAsync(AppRoles.Student);
            var first = await SignInAsync(Identity());
            await using (var services = NewServices())
            await using (var scope = services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                Assert.True((await users.RemoveFromRoleAsync((await users.FindByIdAsync(first.User!.Id))!, AppRoles.Student)).Succeeded);
            }

            var again = await SignInAsync(Identity());

            Assert.False(again.Created);
            Assert.Empty(await RolesOfAsync(again.User!.Id));
        }

        [PostgresFact]
        public async Task Linking_another_provider_to_an_account_does_not_change_its_roles()
        {
            await CreateRoleAsync(AppRoles.Student);
            await CreateRoleAsync(AppRoles.Librarian);
            var first = await SignInAsync(Identity());
            await using (var services = NewServices())
            await using (var scope = services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                Assert.True((await users.AddToRoleAsync((await users.FindByIdAsync(first.User!.Id))!, AppRoles.Librarian)).Succeeded);
            }

            var linked = await SignInAsync(Identity(key: "key-2"));

            Assert.False(linked.Created);
            Assert.Equal(first.User!.Id, linked.User!.Id);
            Assert.Equal([AppRoles.Librarian, AppRoles.Student], (await RolesOfAsync(linked.User.Id)).Order());
        }

        [PostgresFact]
        public async Task A_missing_student_role_does_not_stop_anyone_signing_up()
        {
            var result = await SignInAsync(Identity());

            Assert.True(result.Created);
            Assert.Empty(await RolesOfAsync(result.User!.Id));
        }
    }
}
