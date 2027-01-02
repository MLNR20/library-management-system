using Asp.Versioning;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Audit.Interfaces;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LibraryManagementSystem.Server.Controllers
{
    // Each user turns two-step sign-in on or off for their own account only. Anything that takes a password or a code is
    // limited like signing in, and wrong ones lock the account as they do there, so neither can be guessed.
    [ApiController]
    [Authorize]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/two-factor")]
    public class TwoFactorController(
        UserManager<ApplicationUser> users, ITwoFactorService twoFactor, IAuditService audit) : ControllerBase
    {
        private const string Issuer = "Alexandria Library";

        private const int RecoveryCodeCount = 10;

        [HttpGet]
        public async Task<ActionResult<TwoFactorStatusDto>> Get(CancellationToken cancellationToken)
        {
            var user = await CurrentUserAsync();
            if (user is null)
            {
                return Unauthorized();
            }

            var enabled = user.TwoFactorEnabled;

            return Ok(new TwoFactorStatusDto(
                enabled,
                await users.HasPasswordAsync(user),
                enabled ? await users.CountRecoveryCodesAsync(user) : 0,
                enabled ? await twoFactor.GetDevicesAsync(user, DeviceToken(user), cancellationToken) : []));
        }

        // A new authenticator key. The password is asked again so that a borrowed, signed-in browser cannot lock the owner
        // out by adding its own authenticator.
        [HttpPost("setup")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        public async Task<ActionResult<TwoFactorSetupDto>> Setup(TwoFactorSetupRequest request)
        {
            var user = await CurrentUserAsync();
            if (user is null)
            {
                return Unauthorized();
            }

            if (user.TwoFactorEnabled)
            {
                return AlreadyOn();
            }

            if (await users.HasPasswordAsync(user)
                && await CountedAsync(
                    user, () => users.CheckPasswordAsync(user, request.Password ?? string.Empty), Refused("That password is not right.")) is { } refused)
            {
                return refused;
            }

            IdentityException.ThrowIfFailed(await users.ResetAuthenticatorKeyAsync(user));
            var key = (await users.GetAuthenticatorKeyAsync(user))!;
            var account = Uri.EscapeDataString(user.Email ?? user.UserName!);
            var issuer = Uri.EscapeDataString(Issuer);

            return Ok(new TwoFactorSetupDto(key, $"otpauth://totp/{issuer}:{account}?secret={key}&issuer={issuer}&digits=6"));
        }

        // Turns it on once the app has shown it can produce a code. This browser is trusted straight away.
        [HttpPost("enable")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        public async Task<ActionResult<RecoveryCodesDto>> Enable(TwoFactorCodeRequest request)
        {
            var user = await CurrentUserAsync();
            if (user is null)
            {
                return Unauthorized();
            }

            if (user.TwoFactorEnabled)
            {
                return AlreadyOn();
            }

            // Without a key there is nothing to check the code against.
            if (await users.GetAuthenticatorKeyAsync(user) is null || !await twoFactor.VerifyCodeAsync(user, request.Code))
            {
                return WrongCode();
            }

            IdentityException.ThrowIfFailed(await users.SetTwoFactorEnabledAsync(user, true));
            var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
            // After the two changes above, which replace the security stamp the device is tied to.
            var token = await twoFactor.TrustDeviceAsync(
                user, HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
            DeviceCookie.Append(Response, user.Id, token);
            await audit.WriteAsync(AuditActions.TwoFactorEnabled, target: user.UserName);

            return Ok(new RecoveryCodesDto([.. codes!]));
        }

        [HttpPost("disable")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        public async Task<IActionResult> Disable(TwoFactorCodeRequest request, CancellationToken cancellationToken)
        {
            var user = await CurrentUserAsync();
            if (user is null)
            {
                return Unauthorized();
            }

            if (!user.TwoFactorEnabled)
            {
                return WrongCode();
            }

            if (await CountedAsync(user, () => twoFactor.VerifyCodeAsync(user, request.Code), WrongCode()) is { } refused)
            {
                return refused;
            }

            IdentityException.ThrowIfFailed(await users.SetTwoFactorEnabledAsync(user, false));
            IdentityException.ThrowIfFailed(await users.ResetAuthenticatorKeyAsync(user));
            await twoFactor.RemoveAllDevicesAsync(user, cancellationToken);
            await audit.WriteAsync(AuditActions.TwoFactorDisabled, target: user.UserName, cancellationToken: cancellationToken);

            return NoContent();
        }

        // Replaces the recovery codes; the old ones stop working.
        [HttpPost("recovery-codes")]
        [EnableRateLimiting(RateLimitPolicies.Auth)]
        public async Task<ActionResult<RecoveryCodesDto>> NewRecoveryCodes(TwoFactorCodeRequest request)
        {
            var user = await CurrentUserAsync();
            if (user is null)
            {
                return Unauthorized();
            }

            if (!user.TwoFactorEnabled)
            {
                return WrongCode();
            }

            if (await CountedAsync(user, () => twoFactor.VerifyCodeAsync(user, request.Code), WrongCode()) is { } refused)
            {
                return refused;
            }

            var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
            await audit.WriteAsync(AuditActions.RecoveryCodesReplaced, target: user.UserName);

            return Ok(new RecoveryCodesDto([.. codes!]));
        }

        // Forgetting a device only means it is asked for a code next time; a sign-in it already has stays until it is
        // ended under "sessions".
        [HttpDelete("devices/{id:guid}")]
        public async Task<IActionResult> RemoveDevice(Guid id)
        {
            var user = await CurrentUserAsync();
            if (user is null)
            {
                return Unauthorized();
            }

            if (!await twoFactor.RemoveDeviceAsync(user, id))
            {
                return NotFound();
            }

            await audit.WriteAsync(AuditActions.DeviceRemoved, target: user.UserName);

            return NoContent();
        }

        // Checks a password or code, counting a wrong one towards the sign-in lockout, so that a signed-in browser in the wrong
        // hands cannot keep guessing. Null when it is right. A locked account is refused before anything is checked, and its
        // sessions end at their next refresh (see AccountStatus).
        private async Task<ObjectResult?> CountedAsync(ApplicationUser user, Func<Task<bool>> isRight, ObjectResult wrong)
        {
            if (await users.IsLockedOutAsync(user))
            {
                return LockedOut();
            }

            if (await isRight())
            {
                IdentityException.ThrowIfFailed(await users.ResetAccessFailedCountAsync(user));

                return null;
            }

            await users.AccessFailedAsync(user);

            return await users.IsLockedOutAsync(user) ? LockedOut() : wrong;
        }

        private ObjectResult LockedOut() => Refused("Too many wrong tries. This account is locked for a while; try again later.");

        private Task<ApplicationUser?> CurrentUserAsync() => users.GetUserAsync(User);

        private string? DeviceToken(ApplicationUser user) => Request.Cookies[DeviceCookie.Name(user.Id)];

        // 400 rather than 401: a 401 would tell the client that its sign-in has ended.
        private ObjectResult Refused(string detail) => Problem(statusCode: StatusCodes.Status400BadRequest, detail: detail);

        private ObjectResult WrongCode() => Refused("That code did not work. Check the newest code in your authenticator app.");

        private ObjectResult AlreadyOn() =>
            Problem(statusCode: StatusCodes.Status409Conflict, detail: "Two-step sign-in is already on.");
    }
}
