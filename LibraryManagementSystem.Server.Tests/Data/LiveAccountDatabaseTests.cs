using System.Security.Claims;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // What an access token is worth on each request: nothing once the account is not active, and only the roles the
    // account holds at that moment.
    public sealed class LiveAccountDatabaseTests : ThrowawayDatabaseTests
    {
        private static readonly IOptions<JwtSettings> Jwt = Options.Create(new JwtSettings
        {
            Issuer = "test", Audience = "test", SigningKey = new string('k', 48), RefreshTokenDays = 7
        });

        private async Task<T> UsingAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();

            return await action(scope.ServiceProvider);
        }

        private static SessionService Sessions(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<SessionService>(services, Jwt);

        private Task<(string UserId, Guid SessionId)> SignedInAsync(params string[] held) => UsingAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
            var user = new ApplicationUser { UserName = "grace", Email = "grace@example.test", IsActive = true };
            Assert.True((await users.CreateAsync(user)).Succeeded);

            foreach (var role in held)
            {
                Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
            }

            var session = await Sessions(services).StartAsync(user.Id, null, null);

            return (user.Id, session.Session.Id);
        });

        private Task ChangeAsync(string userId, Func<UserManager<ApplicationUser>, ApplicationUser, Task<IdentityResult>> change) =>
            UsingAsync(async services =>
            {
                var users = services.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await users.FindByIdAsync(userId);
                Assert.True((await change(users, user!)).Succeeded);

                return true;
            });

        // A token as JwtBearer hands it over: the session it belongs to, and the roles it was signed with.
        private static ClaimsPrincipal Token(Guid? sessionId, params string[] roles)
        {
            var claims = roles.Select(role => new Claim(ClaimTypes.Role, role)).ToList();
            if (sessionId is not null)
            {
                claims.Add(new Claim(SessionClaim.Name, sessionId.Value.ToString()));
            }

            return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        }

        private Task<string?> CheckAsync(ClaimsPrincipal token) =>
            UsingAsync(services => AccessTokenCheck.ApplyAsync(token, Sessions(services)));

        [PostgresFact]
        public async Task A_role_taken_away_stops_counting_on_the_next_request()
        {
            var (userId, sessionId) = await SignedInAsync(AppRoles.Librarian);
            var before = Token(sessionId, AppRoles.Librarian);
            Assert.Null(await CheckAsync(before));
            Assert.True(before.IsInRole(AppRoles.Librarian));

            await ChangeAsync(userId, (users, user) => users.RemoveFromRoleAsync(user, AppRoles.Librarian));
            var after = Token(sessionId, AppRoles.Librarian);

            Assert.Null(await CheckAsync(after));
            Assert.False(after.IsInRole(AppRoles.Librarian));
        }

        [PostgresFact]
        public async Task A_role_the_account_does_not_hold_is_dropped_from_the_token()
        {
            var (_, sessionId) = await SignedInAsync(AppRoles.Student);
            var token = Token(sessionId, AppRoles.Administrator);

            Assert.Null(await CheckAsync(token));
            Assert.False(token.IsInRole(AppRoles.Administrator));
            Assert.True(token.IsInRole(AppRoles.Student));
        }

        [PostgresFact]
        public async Task An_inactive_account_or_a_token_without_a_session_is_refused()
        {
            var (userId, sessionId) = await SignedInAsync(AppRoles.Librarian);
            Assert.NotNull(await CheckAsync(Token(null, AppRoles.Librarian)));
            Assert.NotNull(await CheckAsync(Token(Guid.NewGuid(), AppRoles.Librarian)));

            await ChangeAsync(userId, (users, user) =>
            {
                user.IsActive = false;

                return users.UpdateAsync(user);
            });

            Assert.NotNull(await CheckAsync(Token(sessionId, AppRoles.Librarian)));
        }
    }
}
