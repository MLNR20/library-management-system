using System.Text.Json;
using LibraryManagementSystem.Server.Controllers;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // How a sign-in reaches the browser, against a real PostgreSQL. See PostgresFactAttribute.
    public sealed class SessionCookieDatabaseTests : ThrowawayDatabaseTests
    {
        private const string Password = "Correct-horse-9";

        private static readonly IOptions<JwtSettings> Jwt = Options.Create(new JwtSettings
        {
            Issuer = "test", Audience = "test", SigningKey = new string('k', 48), RefreshTokenDays = 7
        });

        // One request to the sign-in endpoints; returns the answer and the cookies it set.
        private async Task<(IActionResult Result, IList<SetCookieHeaderValue> Cookies)> RequestAsync(
            Func<AuthController, Task<IActionResult>> call, string? cookie = null)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var provider = scope.ServiceProvider;

            var http = new DefaultHttpContext();
            if (cookie is not null)
            {
                http.Request.Headers.Cookie = cookie;
            }

            var controller = new AuthController(
                provider.GetRequiredService<UserManager<ApplicationUser>>(),
                new TokenService(Jwt),
                ActivatorUtilities.CreateInstance<SessionService>(provider, Jwt),
                new RecordingAudit(),
                new FirebaseTokenValidator(""),
                ActivatorUtilities.CreateInstance<ExternalSignInService>(provider),
                new RecordingDeactivation(),
                ActivatorUtilities.CreateInstance<TwoFactorService>(provider),
                NullLogger<AuthController>.Instance)
            {
                ControllerContext = new ControllerContext { HttpContext = http }
            };

            var result = await call(controller);
            var header = http.Response.Headers.SetCookie;

            return (result, header.Count == 0 ? [] : SetCookieHeaderValue.ParseList(header.ToArray()!));
        }

        private async Task CreateUserAsync()
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            Assert.True((await users.CreateAsync(new ApplicationUser { UserName = "grace", Email = "grace@example.test" }, Password)).Succeeded);
        }

        private static SetCookieHeaderValue Named(IList<SetCookieHeaderValue> cookies, string name) =>
            Assert.Single(cookies, c => c.Name == name);

        private static string Header(SetCookieHeaderValue cookie) => $"{cookie.Name}={cookie.Value}";

        private static int? StatusOf(IActionResult result) => Assert.IsAssignableFrom<ObjectResult>(result).StatusCode;

        [PostgresFact]
        public async Task Signing_in_sets_both_tokens_as_cookies_no_script_can_read()
        {
            await CreateUserAsync();

            var (_, cookies) = await RequestAsync(c => c.Login(new LoginRequest("grace", Password)));

            foreach (var (name, path) in new[] { (SessionCookies.Access, "/api"), (SessionCookies.Refresh, "/api/v1/auth") })
            {
                var cookie = Named(cookies, name);
                Assert.True(cookie.HttpOnly);
                Assert.True(cookie.Secure);
                Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
                Assert.Equal(path, cookie.Path.Value);
                Assert.True(cookie.Expires > DateTimeOffset.UtcNow);
            }
        }

        [PostgresFact]
        public async Task The_tokens_are_left_out_of_the_response_body()
        {
            await CreateUserAsync();

            var (result, cookies) = await RequestAsync(c => c.Login(new LoginRequest("grace", Password)));

            var body = JsonSerializer.Serialize(((ObjectResult)result).Value, JsonSerializerOptions.Web);
            Assert.DoesNotContain("Token", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Named(cookies, SessionCookies.Access).Value.Value!, body);
        }

        [PostgresFact]
        public async Task Refresh_works_from_the_cookie_and_logout_ends_the_session_and_clears_both()
        {
            await CreateUserAsync();
            var (_, signedIn) = await RequestAsync(c => c.Login(new LoginRequest("grace", Password)));

            var (refreshed, renewed) = await RequestAsync(c => c.Refresh(), Header(Named(signedIn, SessionCookies.Refresh)));
            Assert.Equal(StatusCodes.Status200OK, StatusOf(refreshed));
            var current = Header(Named(renewed, SessionCookies.Refresh));
            Assert.NotEqual(Header(Named(signedIn, SessionCookies.Refresh)), current);

            var (_, cleared) = await RequestAsync(c => c.Logout(), current);
            Assert.All(
                new[] { SessionCookies.Access, SessionCookies.Refresh },
                name => Assert.True(Named(cleared, name).Expires < DateTimeOffset.UtcNow));

            var (after, _) = await RequestAsync(c => c.Refresh(), current);
            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(after));
        }

        [PostgresFact]
        public async Task A_refused_refresh_leaves_the_cookies_alone()
        {
            var (result, cookies) = await RequestAsync(c => c.Refresh());

            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(result));
            Assert.Empty(cookies);
        }
    }
}
