using LibraryManagementSystem.Server.Controllers;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Hubs;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using LibraryManagementSystem.Server.Services.Roles;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // A deactivated account on every way in, and what happens to the sessions it already has, against a real PostgreSQL.
    public sealed class DeactivatedAccountDatabaseTests : ThrowawayDatabaseTests
    {
        private const string Password = "Correct-horse-9";

        private readonly RecordingAudit audit = new();

        private static readonly IOptions<JwtSettings> Jwt = Options.Create(new JwtSettings
        {
            Issuer = "test", Audience = "test", SigningKey = new string('k', 48), RefreshTokenDays = 7
        });

        private static readonly ExternalIdentity Google =
            new("google", "key-1", "grace@example.test", EmailVerified: true, Name: "Grace Hopper");

        private sealed class KnownIdentity : IFirebaseTokenValidator
        {
            public bool IsConfigured => true;

            public Task<ExternalIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken = default) =>
                Task.FromResult<ExternalIdentity?>(Google);
        }

        private sealed class NoFirebase : IFirebaseUsers
        {
            public bool IsConfigured => false;

            public Task<bool> IsActiveAsync(string email, CancellationToken cancellationToken = default) => Task.FromResult(false);

            public Task<int> DeleteAsync(string? email, IReadOnlyCollection<UserLoginInfo> logins, CancellationToken cancellationToken = default) =>
                Task.FromResult(0);
        }

        private async Task<T> UsingAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();

            return await action(scope.ServiceProvider);
        }

        private static SessionService Sessions(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<SessionService>(services, Jwt);

        private Task<IActionResult> AuthAsync(Func<AuthController, Task<IActionResult>> call, string? refreshToken = null) => UsingAsync(async services =>
        {
            var http = new DefaultHttpContext();
            if (refreshToken is not null)
            {
                http.Request.Headers.Cookie = $"{SessionCookies.Refresh}={refreshToken}";
            }

            var controller = new AuthController(
                services.GetRequiredService<UserManager<ApplicationUser>>(),
                new TokenService(Jwt),
                Sessions(services),
                audit,
                new KnownIdentity(),
                ActivatorUtilities.CreateInstance<ExternalSignInService>(services),
                new RecordingDeactivation(),
                ActivatorUtilities.CreateInstance<TwoFactorService>(services),
                NullLogger<AuthController>.Instance)
            {
                ControllerContext = new ControllerContext { HttpContext = http }
            };

            return await call(controller);
        });

        private static int? StatusOf(IActionResult result) => Assert.IsAssignableFrom<ObjectResult>(result).StatusCode;

        private Task<string> UserAsync(string name, string? role = null) => UsingAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test", IsActive = true };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);

            if (role is not null)
            {
                var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
                if (!await roles.RoleExistsAsync(role))
                {
                    Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
                }

                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
            }

            return user.Id;
        });

        private Task<bool> SetActiveAsync(string userId, bool active, IHubConnections? connections = null) => UsingAsync(services =>
            new AccountDeactivationService(
                new NoFirebase(),
                services.GetRequiredService<UserManager<ApplicationUser>>(),
                audit,
                Sessions(services),
                connections ?? new HubConnections(),
                NullLogger<AccountDeactivationService>.Instance).SetActiveAsync(userId, active));

        [PostgresFact]
        public async Task A_deactivated_account_cannot_sign_in_and_is_answered_like_a_wrong_password()
        {
            var id = await UserAsync("grace");
            await SetActiveAsync(id, false);

            var right = await AuthAsync(c => c.Login(new LoginRequest("grace", Password)));
            var wrong = await AuthAsync(c => c.Login(new LoginRequest("grace", "not-the-password")));

            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(right));
            var rightProblem = Assert.IsType<ProblemDetails>(((ObjectResult)right).Value);
            var wrongProblem = Assert.IsType<ProblemDetails>(((ObjectResult)wrong).Value);
            Assert.Equal(wrongProblem.Title, rightProblem.Title);
            Assert.Contains(audit.Entries, entry => entry.Details == "Account is deactivated");
        }

        [PostgresFact]
        public async Task A_deactivated_account_cannot_sign_in_with_Google()
        {
            var first = await AuthAsync(c => c.External(new ExternalSignInRequest("token"), default));
            Assert.Equal(StatusCodes.Status201Created, StatusOf(first));
            var id = Assert.IsType<AuthResponse>(((ObjectResult)first).Value).User.Id;
            await SetActiveAsync(id, false);

            var again = await AuthAsync(c => c.External(new ExternalSignInRequest("token"), default));

            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(again));
        }

        [PostgresFact]
        public async Task A_deactivated_account_cannot_refresh_even_a_session_that_was_not_revoked()
        {
            var id = await UserAsync("grace");
            var issued = await UsingAsync(s => Sessions(s).StartAsync(id, null, null));
            // Deactivated without going through the service, so only the refresh check stands in the way.
            await UsingAsync(async services =>
            {
                var users = services.GetRequiredService<UserManager<ApplicationUser>>();
                var user = (await users.FindByIdAsync(id))!;
                user.IsActive = false;

                return await users.UpdateAsync(user);
            });

            Assert.Null(await UsingAsync(s => Sessions(s).GetLiveRolesAsync(issued.Session.Id)));
            var refreshed = await AuthAsync(c => c.Refresh(), issued.RefreshToken);

            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(refreshed));
        }

        [PostgresFact]
        public async Task Deactivating_revokes_every_session_for_good_and_drops_live_connections()
        {
            var id = await UserAsync("grace", AppRoles.Librarian);
            var laptop = await UsingAsync(s => Sessions(s).StartAsync(id, null, null));
            var phone = await UsingAsync(s => Sessions(s).StartAsync(id, null, null));
            var connections = new RecordingConnections();

            await SetActiveAsync(id, false, connections);
            // Turning the account back on must not bring the old sessions back.
            await SetActiveAsync(id, true);

            foreach (var session in new[] { laptop, phone })
            {
                Assert.Null(await UsingAsync(s => Sessions(s).GetLiveRolesAsync(session.Session.Id)));
                var refreshed = await AuthAsync(c => c.Refresh(), session.RefreshToken);
                Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(refreshed));
            }

            Assert.Equal([id], connections.Disconnected);
        }

        [PostgresFact]
        public async Task The_last_active_administrator_cannot_be_deactivated_or_lose_the_role()
        {
            var active = await UserAsync("ada", AppRoles.Administrator);
            var inactive = await UserAsync("alan", AppRoles.Administrator);
            await SetActiveAsync(inactive, false);

            await Assert.ThrowsAsync<InvalidOperationException>(() => UsingAsync(async s =>
            {
                await ActivatorUtilities.CreateInstance<UserRoleService>(s).EnsureCanDeactivateAsync(active);

                return true;
            }));
            await Assert.ThrowsAsync<InvalidOperationException>(() => UsingAsync(
                s => ActivatorUtilities.CreateInstance<UserRoleService>(s).RemoveAsync(active, AppRoles.Administrator)));
        }

        private sealed class RecordingConnections : IHubConnections
        {
            public List<string> Disconnected { get; } = [];

            public void Add(string userId, Microsoft.AspNetCore.SignalR.HubCallerContext connection) { }

            public void Remove(string userId, string connectionId) { }

            public void Disconnect(string userId) => Disconnected.Add(userId);
        }
    }
}
