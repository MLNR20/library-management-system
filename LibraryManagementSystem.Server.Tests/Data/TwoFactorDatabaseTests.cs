using System.Security.Claims;
using System.Security.Cryptography;
using LibraryManagementSystem.Server.Controllers;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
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
    // Two-step sign-in and the login history, against a real PostgreSQL. See PostgresFactAttribute.
    public sealed class TwoFactorDatabaseTests : ThrowawayDatabaseTests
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

        // The usual test services, plus the provider that checks authenticator codes.
        private async Task<T> UsingAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddScoped(_ => NewContext());
            services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddIdentityCore<ApplicationUser>(options => options.Lockout.MaxFailedAccessAttempts = 3)
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddTokenProvider<AuthenticatorTokenProvider<ApplicationUser>>(TokenOptions.DefaultAuthenticatorProvider);

            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();

            return await action(scope.ServiceProvider);
        }

        // One sign-in request. cookie is what the browser holds; the second value is the cookie the answer set, if any.
        private Task<(IActionResult Result, string? Cookie)> SignInAsync(
            Func<AuthController, Task<IActionResult>> call, string? cookie = null) => UsingAsync(async services =>
        {
            var http = new DefaultHttpContext();
            if (cookie is not null)
            {
                http.Request.Headers.Cookie = cookie;
            }

            var controller = new AuthController(
                services.GetRequiredService<UserManager<ApplicationUser>>(),
                new TokenService(Jwt),
                ActivatorUtilities.CreateInstance<SessionService>(services, Jwt),
                audit,
                new KnownIdentity(),
                ActivatorUtilities.CreateInstance<ExternalSignInService>(services),
                new RecordingDeactivation(),
                ActivatorUtilities.CreateInstance<TwoFactorService>(services),
                NullLogger<AuthController>.Instance)
            {
                ControllerContext = new ControllerContext { HttpContext = http }
            };

            var result = await call(controller);

            return (result, CookieFrom(http));
        });

        private Task<(IActionResult Result, string? Cookie)> PasswordAsync(
            string? code = null, bool remember = false, string? cookie = null) =>
            SignInAsync(c => c.Login(new LoginRequest("grace", Password, code, remember)), cookie);

        // A request to the two-factor endpoints as the signed-in user.
        private Task<T> AsUserAsync<T>(string userId, Func<TwoFactorController, Task<T>> call, string? cookie = null) =>
            UsingAsync(async services =>
            {
                var http = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test"))
                };
                if (cookie is not null)
                {
                    http.Request.Headers.Cookie = cookie;
                }

                var controller = new TwoFactorController(
                    services.GetRequiredService<UserManager<ApplicationUser>>(),
                    ActivatorUtilities.CreateInstance<TwoFactorService>(services),
                    audit)
                {
                    ControllerContext = new ControllerContext { HttpContext = http }
                };

                return await call(controller);
            });

        // The trusted device's cookie, which is not one of the two that carry the sign-in.
        private static string? CookieFrom(HttpContext http) =>
            http.Response.Headers.SetCookie.FirstOrDefault(c => c!.StartsWith("lms_device_", StringComparison.Ordinal))?.Split(';')[0];

        private static int? StatusOf(IActionResult result) => Assert.IsAssignableFrom<ObjectResult>(result).StatusCode;

        private static bool AsksForCode(IActionResult result) =>
            result is ObjectResult { Value: ProblemDetails problem } && problem.Extensions.ContainsKey("twoFactorRequired");

        private Task<string> UserAsync() => UsingAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "grace", Email = "grace@example.test" };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);

            return user.Id;
        });

        // Turns two-step sign-in on through the endpoints, as the profile page does.
        private async Task<(string Key, IReadOnlyList<string> RecoveryCodes)> EnableAsync(string userId)
        {
            var setup = await AsUserAsync(userId, c => c.Setup(new TwoFactorSetupRequest(Password)));
            var key = Assert.IsType<TwoFactorSetupDto>(Assert.IsType<OkObjectResult>(setup.Result).Value).SharedKey;

            var enabled = await AsUserAsync(userId, c => c.Enable(new TwoFactorCodeRequest(CodeFor(key))));
            var codes = Assert.IsType<RecoveryCodesDto>(Assert.IsType<OkObjectResult>(enabled.Result).Value).RecoveryCodes;

            return (key, codes);
        }

        // What an authenticator app shows for this key right now (RFC 6238: HMAC-SHA1, 30 seconds, 6 digits).
        private static string CodeFor(string key)
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            var bytes = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (var c in key)
            {
                buffer = ((buffer << 5) | alphabet.IndexOf(c)) & 0xFFFF;
                bits += 5;
                if (bits >= 8)
                {
                    bits -= 8;
                    bytes.Add((byte)(buffer >> bits));
                }
            }

            var step = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30));
            var hash = HMACSHA1.HashData(bytes.ToArray(), step);
            var offset = hash[^1] & 0x0F;
            var number = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];

            return (number % 1_000_000).ToString("D6");
        }

        [PostgresFact]
        public async Task Setting_it_up_needs_the_password()
        {
            var id = await UserAsync();

            var setup = await AsUserAsync(id, c => c.Setup(new TwoFactorSetupRequest("not-the-password")));

            Assert.Equal(StatusCodes.Status400BadRequest, StatusOf(setup.Result!));
        }

        [PostgresFact]
        public async Task A_new_device_needs_a_code_and_a_remembered_one_does_not()
        {
            var id = await UserAsync();
            var (key, _) = await EnableAsync(id);

            var passwordOnly = await PasswordAsync();
            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(passwordOnly.Result));
            Assert.True(AsksForCode(passwordOnly.Result));

            var laptop = await PasswordAsync(CodeFor(key), remember: true);
            Assert.Equal(StatusCodes.Status200OK, StatusOf(laptop.Result));
            Assert.NotNull(laptop.Cookie);

            var again = await PasswordAsync(cookie: laptop.Cookie);
            Assert.Equal(StatusCodes.Status200OK, StatusOf(again.Result));
        }

        [PostgresFact]
        public async Task Several_devices_are_trusted_and_signed_in_at_the_same_time()
        {
            var id = await UserAsync();
            var (key, _) = await EnableAsync(id);

            var laptop = await PasswordAsync(CodeFor(key), remember: true);
            var phone = await PasswordAsync(CodeFor(key), remember: true);
            Assert.NotEqual(laptop.Cookie, phone.Cookie);

            foreach (var device in new[] { laptop, phone })
            {
                var session = Assert.IsType<AuthResponse>(((ObjectResult)device.Result).Value);
                var refreshed = await SignInAsync(c => c.Refresh(), $"{SessionCookies.Refresh}={session.RefreshToken}");
                Assert.Equal(StatusCodes.Status200OK, StatusOf(refreshed.Result));
                Assert.Equal(StatusCodes.Status200OK, StatusOf((await PasswordAsync(cookie: device.Cookie)).Result));
            }

            var status = await AsUserAsync(id, c => c.Get(default), laptop.Cookie);
            var devices = Assert.IsType<TwoFactorStatusDto>(Assert.IsType<OkObjectResult>(status.Result).Value).Devices;
            // The one that turned it on, the laptop and the phone.
            Assert.Equal(3, devices.Count);
            Assert.Single(devices, d => d.IsCurrent);
        }

        [PostgresFact]
        public async Task A_device_that_is_not_remembered_is_asked_again()
        {
            var id = await UserAsync();
            var (key, _) = await EnableAsync(id);

            var once = await PasswordAsync(CodeFor(key));

            Assert.Equal(StatusCodes.Status200OK, StatusOf(once.Result));
            Assert.Null(once.Cookie);
        }

        [PostgresFact]
        public async Task Wrong_codes_lock_the_account_like_wrong_passwords()
        {
            var id = await UserAsync();
            var (key, _) = await EnableAsync(id);

            for (var attempt = 0; attempt < 3; attempt++)
            {
                var wrong = await PasswordAsync("not-a-code");
                Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(wrong.Result));
            }

            var right = await PasswordAsync(CodeFor(key));

            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(right.Result));
            Assert.False(AsksForCode(right.Result));
        }

        [PostgresFact]
        public async Task A_recovery_code_works_once()
        {
            var id = await UserAsync();
            var (_, codes) = await EnableAsync(id);
            // Typed the way people type them: lower case, without the dash.
            var typed = codes[0].Replace("-", string.Empty).ToLowerInvariant();

            Assert.Equal(StatusCodes.Status200OK, StatusOf((await PasswordAsync(typed)).Result));
            Assert.True(AsksForCode((await PasswordAsync(typed)).Result));
        }

        [PostgresFact]
        public async Task A_password_change_or_removing_the_device_brings_the_code_back()
        {
            var id = await UserAsync();
            var (key, _) = await EnableAsync(id);
            var laptop = await PasswordAsync(CodeFor(key), remember: true);
            var phone = await PasswordAsync(CodeFor(key), remember: true);

            var status = await AsUserAsync(id, c => c.Get(default), phone.Cookie);
            var current = Assert.IsType<TwoFactorStatusDto>(Assert.IsType<OkObjectResult>(status.Result).Value)
                .Devices.Single(d => d.IsCurrent);
            Assert.IsType<NoContentResult>(await AsUserAsync(id, c => c.RemoveDevice(current.Id)));

            Assert.True(AsksForCode((await PasswordAsync(cookie: phone.Cookie)).Result));
            Assert.Equal(StatusCodes.Status200OK, StatusOf((await PasswordAsync(cookie: laptop.Cookie)).Result));

            await UsingAsync(async services =>
            {
                var users = services.GetRequiredService<UserManager<ApplicationUser>>();

                return await users.UpdateSecurityStampAsync((await users.FindByIdAsync(id))!);
            });

            Assert.True(AsksForCode((await PasswordAsync(cookie: laptop.Cookie)).Result));
        }

        [PostgresFact]
        public async Task Turning_it_off_needs_a_code_and_then_the_password_is_enough()
        {
            var id = await UserAsync();
            var (key, _) = await EnableAsync(id);

            var refused = await AsUserAsync(id, c => c.Disable(new TwoFactorCodeRequest("not-a-code"), default));
            Assert.Equal(StatusCodes.Status400BadRequest, StatusOf(refused));

            Assert.IsType<NoContentResult>(await AsUserAsync(id, c => c.Disable(new TwoFactorCodeRequest(CodeFor(key)), default)));
            Assert.Equal(StatusCodes.Status200OK, StatusOf((await PasswordAsync()).Result));
        }

        [PostgresFact]
        public async Task Wrong_codes_on_the_profile_page_lock_the_account_too()
        {
            var id = await UserAsync();
            var (key, _) = await EnableAsync(id);
            var wrong = new TwoFactorCodeRequest("not-a-code");

            await AsUserAsync(id, c => c.Disable(wrong, default));
            await AsUserAsync(id, c => c.NewRecoveryCodes(wrong));
            await AsUserAsync(id, c => c.Disable(wrong, default));

            // Now even the right code is refused, here and at sign-in.
            var right = new TwoFactorCodeRequest(CodeFor(key));
            Assert.Equal(StatusCodes.Status400BadRequest, StatusOf(await AsUserAsync(id, c => c.Disable(right, default))));
            Assert.Equal(StatusCodes.Status400BadRequest, StatusOf((await AsUserAsync(id, c => c.NewRecoveryCodes(right))).Result!));
            var signIn = await PasswordAsync(CodeFor(key));
            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf(signIn.Result));
            Assert.False(AsksForCode(signIn.Result));
        }

        [PostgresFact]
        public async Task Wrong_passwords_during_setup_lock_the_account_too()
        {
            var id = await UserAsync();

            for (var attempt = 0; attempt < 3; attempt++)
            {
                await AsUserAsync(id, c => c.Setup(new TwoFactorSetupRequest("not-the-password")));
            }

            var right = await AsUserAsync(id, c => c.Setup(new TwoFactorSetupRequest(Password)));
            Assert.Equal(StatusCodes.Status400BadRequest, StatusOf(right.Result!));
            Assert.Equal(StatusCodes.Status401Unauthorized, StatusOf((await PasswordAsync()).Result));
        }

        [PostgresFact]
        public async Task A_right_code_on_the_profile_page_clears_the_count()
        {
            var id = await UserAsync();
            var (key, _) = await EnableAsync(id);
            var wrong = new TwoFactorCodeRequest("not-a-code");

            for (var round = 0; round < 2; round++)
            {
                await AsUserAsync(id, c => c.NewRecoveryCodes(wrong));
                await AsUserAsync(id, c => c.NewRecoveryCodes(wrong));
                var codes = await AsUserAsync(id, c => c.NewRecoveryCodes(new TwoFactorCodeRequest(CodeFor(key))));
                Assert.IsType<OkObjectResult>(codes.Result);
            }
        }

        [PostgresFact]
        public async Task Google_sign_in_asks_for_the_code_too()
        {
            var first = await SignInAsync(c => c.External(new ExternalSignInRequest("token"), default));
            var id = Assert.IsType<AuthResponse>(((ObjectResult)first.Result).Value).User.Id;

            // An account made by Google has no password to confirm.
            var setup = await AsUserAsync(id, c => c.Setup(new TwoFactorSetupRequest(null)));
            var key = Assert.IsType<TwoFactorSetupDto>(Assert.IsType<OkObjectResult>(setup.Result).Value).SharedKey;
            await AsUserAsync(id, c => c.Enable(new TwoFactorCodeRequest(CodeFor(key))));

            var without = await SignInAsync(c => c.External(new ExternalSignInRequest("token"), default));
            Assert.True(AsksForCode(without.Result));

            var with = await SignInAsync(c => c.External(new ExternalSignInRequest("token", CodeFor(key)), default));
            Assert.Equal(StatusCodes.Status200OK, StatusOf(with.Result));
        }

        [PostgresFact]
        public async Task The_login_history_holds_only_the_callers_own_sign_ins_newest_first()
        {
            var id = await UserAsync();
            await UsingAsync(async services =>
            {
                var work = services.GetRequiredService<IUnitOfWork>();
                var at = DateTime.UtcNow;
                var logs = work.Repository<LibraryManagementSystem.Server.Models.AuditLog>();
                await logs.AddAsync(new() { TimestampUtc = at.AddMinutes(-2), Action = AuditActions.Login, UserId = id });
                await logs.AddAsync(new() { TimestampUtc = at.AddMinutes(-1), Action = AuditActions.LoginFailed, UserId = id, Success = false });
                await logs.AddAsync(new() { TimestampUtc = at, Action = AuditActions.BookBorrowed, UserId = id });
                await logs.AddAsync(new() { TimestampUtc = at, Action = AuditActions.Login, UserId = "someone-else" });

                return await work.SaveChangesAsync();
            });

            var history = await UsingAsync(async services =>
            {
                var controller = new SessionsController(ActivatorUtilities.CreateInstance<SessionService>(services, Jwt), audit)
                {
                    ControllerContext = new ControllerContext
                    {
                        HttpContext = new DefaultHttpContext
                        {
                            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "test"))
                        }
                    }
                };

                return await controller.GetHistory(services.GetRequiredService<IUnitOfWork>(), default);
            });

            var entries = Assert.IsAssignableFrom<IReadOnlyList<LoginHistoryDto>>(Assert.IsType<OkObjectResult>(history.Result).Value);
            Assert.Equal([AuditActions.LoginFailed, AuditActions.Login], entries.Select(e => e.Action));
        }
    }
}
