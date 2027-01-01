using Asp.Versioning;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Models;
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
    // Request bodies are validated by ValidationFilter before these actions run.
    [ApiController]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/auth")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public class AuthController(
        UserManager<ApplicationUser> userManager,
        ITokenService tokenService,
        ISessionService sessions,
        IAuditService audit,
        IFirebaseTokenValidator firebase,
        IExternalSignInService externalSignIn,
        IAccountDeactivationService deactivation,
        ITwoFactorService twoFactor,
        ILogger<AuthController> logger) : ControllerBase
    {
        [AllowAnonymous]
        [HttpPost("register")]
        [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> Register(RegisterRequest request, [FromServices] IRegistrationEmailCheck emails)
        {
            if (await emails.ProblemAsync(request.Email) is { } taken)
            {
                ModelState.AddModelError("DuplicateEmail", taken);

                return ValidationProblem(ModelState);
            }

            var user = AuthMapper.ToUser(request);
            // Every new account starts with a one-month subscription, saved in the same step as the account.
            user.StartSubscription(DateTime.UtcNow);
            var result = await userManager.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(error.Code, error.Description);
                }

                return ValidationProblem(ModelState);
            }

            logger.LogInformation("Registered user {UserId}", user.Id);
            await audit.WriteAsync(AuditActions.Register, target: user.UserName, userId: user.Id, userName: user.UserName);

            return StatusCode(StatusCodes.Status201Created, await BuildResponseAsync(user));
        }

        [AllowAnonymous]
        [HttpPost("login")]
        [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
        [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Login(LoginRequest request)
        {
            var user = await userManager.FindByNameAsync(request.UserName);
            if (user is null)
            {
                await audit.WriteAsync(AuditActions.LoginFailed, success: false, target: request.UserName, details: "Unknown user", userName: request.UserName);
                return InvalidCredentials();
            }

            // Locked-out and wrong-password responses are identical so callers cannot probe for accounts;
            // the audit log is admin-only, so it can say which one it was.
            // A deactivated account is answered the same way, and before the password is looked at.
            if (await AccountStatus.ProblemAsync(userManager, user) is { } unavailable)
            {
                logger.LogWarning("Login rejected for user {UserId}: {Reason}", user.Id, unavailable);
                await audit.WriteAsync(AuditActions.LoginFailed, success: false, target: user.UserName, details: unavailable, userId: user.Id, userName: user.UserName);
                return InvalidCredentials();
            }

            if (!await userManager.CheckPasswordAsync(user, request.Password))
            {
                await userManager.AccessFailedAsync(user);
                await audit.WriteAsync(AuditActions.LoginFailed, success: false, target: user.UserName, details: "Wrong password", userId: user.Id, userName: user.UserName);
                return InvalidCredentials();
            }

            if (await SecondStepAsync(user, request.Code, request.RememberDevice) is { } secondStep)
            {
                return secondStep;
            }

            // Only now: a right password alone must not clear the count of wrong codes.
            await userManager.ResetAccessFailedCountAsync(user);
            await audit.WriteAsync(AuditActions.Login, target: user.UserName, userId: user.Id, userName: user.UserName);

            return Ok(await BuildResponseAsync(user));
        }

        // Sign in or sign up with Google. The browser does the provider popup through Firebase and sends
        // the Firebase ID token here; the response is the same session a password sign-in gets.
        [AllowAnonymous]
        [HttpPost("external")]
        [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
        [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> External(ExternalSignInRequest request, CancellationToken cancellationToken)
        {
            if (!firebase.IsConfigured)
            {
                return Problem(statusCode: StatusCodes.Status404NotFound, title: "Social sign-in is not set up.");
            }

            var identity = await firebase.ValidateAsync(request.IdToken, cancellationToken);
            if (identity is null)
            {
                await audit.WriteAsync(AuditActions.LoginFailed, success: false, details: "Invalid social sign-in token");
                return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The sign-in could not be verified. Try again.");
            }

            var result = await externalSignIn.FindOrCreateAsync(identity, cancellationToken);
            switch (result.Failure)
            {
                case ExternalSignInFailure.NoEmail:
                    await audit.WriteAsync(AuditActions.LoginFailed, success: false, details: $"{identity.Provider} shared no email address");
                    return Problem(statusCode: StatusCodes.Status400BadRequest, title: "That account did not share an email address, so it cannot be used here.");

                case ExternalSignInFailure.EmailInUse:
                    // The popup has just made a Firebase user, which a deactivated account must not be left with.
                    if (await userManager.FindByEmailAsync(identity.Email!) is { IsActive: false } deactivated)
                    {
                        await deactivation.RemoveFromFirebaseAsync(deactivated.Id, "system");
                    }

                    await audit.WriteAsync(AuditActions.LoginFailed, success: false, target: identity.Email, details: $"{identity.Provider}: email already has a password account");
                    return Problem(statusCode: StatusCodes.Status409Conflict, title: "An account with this email already exists. Sign in with your user name and password instead.");
            }

            var user = result.User!;
            // The popup has just made them a new Firebase user; take it away again.
            if (!user.IsActive)
            {
                await deactivation.RemoveFromFirebaseAsync(user.Id, "system");
            }

            if (await AccountStatus.ProblemAsync(userManager, user) is not null)
            {
                await audit.WriteAsync(AuditActions.LoginFailed, success: false, target: user.UserName, details: $"{identity.Provider}: account unavailable", userId: user.Id, userName: user.UserName);
                return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "This account is not available.");
            }

            // Google proves who they are; an account that asks for a code still asks for it.
            if (await SecondStepAsync(user, request.Code, request.RememberDevice) is { } secondStep)
            {
                return secondStep;
            }

            await audit.WriteAsync(
                result.Created ? AuditActions.Register : AuditActions.Login,
                target: user.UserName,
                details: $"Signed in with {identity.Provider}",
                userId: user.Id,
                userName: user.UserName);

            // The role a new account starts with is recorded like one a librarian hands out, so the audit log says why.
            if (result.RoleAssigned is { } role)
            {
                await audit.WriteAsync(
                    AuditActions.RoleAssigned,
                    target: $"{user.UserName}: {role}",
                    details: $"Default role for a new {identity.Provider} account",
                    userId: user.Id,
                    userName: "system");
            }

            var response = await BuildResponseAsync(user);

            return result.Created ? StatusCode(StatusCodes.Status201Created, response) : Ok(response);
        }

        // Not subject to the strict "auth" policy (that is for credential guessing); the global limit still applies.
        [Authorize]
        [DisableRateLimiting]
        [HttpGet("me")]
        [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Me()
        {
            var user = await userManager.GetUserAsync(User);
            if (user is null)
            {
                return Unauthorized();
            }

            var roles = await userManager.GetRolesAsync(user);

            return Ok(new CurrentUserResponse(AuthMapper.ToDto(user), roles));
        }

        // Ends the session the refresh token belongs to, so neither it nor that session's access token works again, and
        // removes both cookies. Open to callers whose access token has already expired: the refresh cookie is the proof.
        // Always 204, so the response says nothing about whether the token was real.
        [AllowAnonymous]
        [DisableRateLimiting]
        [HttpPost("logout")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> Logout()
        {
            var ended = await sessions.RevokeByRefreshTokenAsync(RefreshCookie(), "Signed out");
            if (ended is not null)
            {
                var user = await userManager.FindByIdAsync(ended.UserId);
                await audit.WriteAsync(AuditActions.Logout, target: user?.UserName, userId: ended.UserId, userName: user?.UserName);
            }

            SessionCookies.Clear(Response);

            return NoContent();
        }

        // Trades the refresh cookie for a new access token and a new refresh token (the old one stops working). Showing an
        // old, replaced token again revokes the whole session. A refusal leaves the cookies alone: when two tabs refresh at
        // once, the one refused must not remove what the other has just been given.
        [AllowAnonymous]
        [HttpPost("refresh")]
        [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Refresh()
        {
            var result = await sessions.RefreshAsync(RefreshCookie());

            if (result.Outcome == RefreshOutcome.Reused && result.Session is { } reused)
            {
                logger.LogWarning("Refresh token reuse on session {SessionId}; the session was revoked", reused.Id);
                await audit.WriteAsync(AuditActions.TokenRefreshReused, success: false, target: reused.UserId, details: $"Session {reused.Id} revoked", userId: reused.UserId);
            }

            if (result is not { Outcome: RefreshOutcome.Rotated, Session: { } session, RefreshToken: { } refreshToken })
            {
                return SessionEnded();
            }

            var user = await userManager.FindByIdAsync(session.UserId);
            if (user is null || await AccountStatus.ProblemAsync(userManager, user) is not null)
            {
                await sessions.RevokeAsync(session.Id, session.UserId, "Account unavailable");

                return SessionEnded();
            }

            return Ok(await ToResponseAsync(user, session, refreshToken));
        }

        // Two-step sign-in. Null when the sign-in may go ahead: the account does not ask for a code, this device is
        // trusted, or the code was right. Otherwise the answer to send, which tells the client to ask for one.
        private async Task<IActionResult?> SecondStepAsync(ApplicationUser user, string? code, bool rememberDevice)
        {
            if (!user.TwoFactorEnabled)
            {
                return null;
            }

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            if (await twoFactor.IsTrustedAsync(user, Request.Cookies[DeviceCookie.Name(user.Id)], ipAddress))
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                return CodeRequired("Enter the code from your authenticator app.");
            }

            // A wrong code counts towards the lockout, like a wrong password.
            if (!await twoFactor.VerifyCodeAsync(user, code))
            {
                await userManager.AccessFailedAsync(user);
                await audit.WriteAsync(AuditActions.LoginFailed, success: false, target: user.UserName, details: "Wrong verification code", userId: user.Id, userName: user.UserName);

                return CodeRequired("That code did not work.");
            }

            if (rememberDevice)
            {
                var token = await twoFactor.TrustDeviceAsync(user, ipAddress, Request.Headers.UserAgent.ToString());
                DeviceCookie.Append(Response, user.Id, token);
                await audit.WriteAsync(AuditActions.DeviceTrusted, target: user.UserName, userId: user.Id, userName: user.UserName);
            }

            return null;
        }

        private ObjectResult CodeRequired(string title)
        {
            var result = Problem(statusCode: StatusCodes.Status401Unauthorized, title: title);
            if (result.Value is ProblemDetails problem)
            {
                problem.Extensions["twoFactorRequired"] = true;
            }

            return result;
        }

        // A new sign-in: opens a session for this device and returns its first tokens.
        private async Task<AuthResponse> BuildResponseAsync(ApplicationUser user)
        {
            var issued = await sessions.StartAsync(
                user.Id, HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());

            return await ToResponseAsync(user, issued.Session, issued.RefreshToken);
        }

        // The tokens go out as cookies; the body says who signed in and when to refresh.
        private async Task<AuthResponse> ToResponseAsync(ApplicationUser user, UserSession session, string refreshToken)
        {
            var roles = await userManager.GetRolesAsync(user);
            var token = tokenService.CreateAccessToken(user, roles, session.Id);
            SessionCookies.Append(Response, token.Token, token.ExpiresAtUtc, refreshToken, session.ExpiresAtUtc);

            return new AuthResponse(token.Token, token.ExpiresAtUtc, refreshToken, AuthMapper.ToDto(user), roles);
        }

        // Empty when there is none, which the session service refuses like any other bad token.
        private string RefreshCookie() => Request.Cookies[SessionCookies.Refresh] ?? string.Empty;

        private ObjectResult SessionEnded() =>
            Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The session has ended. Sign in again.");

        private ObjectResult InvalidCredentials() =>
            Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid user name or password.");
    }
}
