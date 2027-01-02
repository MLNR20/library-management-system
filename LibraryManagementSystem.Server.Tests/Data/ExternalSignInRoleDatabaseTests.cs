using LibraryManagementSystem.Server.Controllers;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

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

        private sealed class KnownIdentity(ExternalIdentity identity) : IFirebaseTokenValidator
        {
            public bool IsConfigured => true;

            public Task<ExternalIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken = default) =>
                Task.FromResult<ExternalIdentity?>(identity);
        }

        // The sign-in endpoint itself, with Firebase replaced by one that vouches for the given identity.
        private async Task<int?> ExternalSignInAsync(ExternalIdentity identity, RecordingAudit audit)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var jwt = Options.Create(new JwtSettings
            {
                Issuer = "test", Audience = "test", SigningKey = new string('k', 48), RefreshTokenDays = 7
            });
            var controller = new AuthController(
                scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                new TokenService(jwt),
                ActivatorUtilities.CreateInstance<SessionService>(scope.ServiceProvider, jwt),
                audit,
                new KnownIdentity(identity),
                ActivatorUtilities.CreateInstance<ExternalSignInService>(scope.ServiceProvider),
                new RecordingDeactivation(),
                ActivatorUtilities.CreateInstance<TwoFactorService>(scope.ServiceProvider),
                scope.ServiceProvider.GetRequiredService<ILogger<AuthController>>())
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };

            return Assert.IsAssignableFrom<ObjectResult>(await controller.External(new ExternalSignInRequest("token"), default)).StatusCode;
        }

        [PostgresFact]
        public async Task A_new_google_user_is_a_student_and_the_audit_log_says_why()
        {
            await CreateRoleAsync(AppRoles.Student);
            var audit = new RecordingAudit();

            var status = await ExternalSignInAsync(Identity(), audit);

            Assert.Equal(StatusCodes.Status201Created, status);
            Assert.Equal([AuditActions.Register, AuditActions.RoleAssigned], audit.Actions);
            var assigned = audit.Entries.Single(entry => entry.Action == AuditActions.RoleAssigned);
            Assert.Equal($"grace: {AppRoles.Student}", assigned.Target);
            Assert.Equal("Default role for a new google account", assigned.Details);
            Assert.Equal("system", assigned.UserName);
            Assert.False(string.IsNullOrEmpty(assigned.UserId));
        }

        [PostgresFact]
        public async Task Signing_in_again_audits_a_login_and_no_role()
        {
            await CreateRoleAsync(AppRoles.Student);
            await ExternalSignInAsync(Identity(), new RecordingAudit());
            var audit = new RecordingAudit();

            var status = await ExternalSignInAsync(Identity(), audit);

            Assert.Equal(StatusCodes.Status200OK, status);
            Assert.Equal([AuditActions.Login], audit.Actions);
        }

        [PostgresFact]
        public async Task Without_a_student_role_nothing_is_audited_as_assigned()
        {
            var audit = new RecordingAudit();

            await ExternalSignInAsync(Identity(), audit);

            Assert.Equal([AuditActions.Register], audit.Actions);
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
