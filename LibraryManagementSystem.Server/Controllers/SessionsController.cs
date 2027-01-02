using System.Security.Claims;
using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Audit.Interfaces;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Services.Shared;

namespace LibraryManagementSystem.Server.Controllers
{
    // Each user sees and ends only their own sign-ins. Ending a session stops its access token within one request.
    [ApiController]
    [Authorize]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/sessions")]
    public class SessionsController(ISessionService sessions, IAuditService audit) : ControllerBase
    {
        private const int HistoryLength = 200;

        private static readonly string[] HistoryActions =
        [
            AuditActions.Login, AuditActions.LoginFailed, AuditActions.Logout, AuditActions.Register,
            AuditActions.PasswordReset, AuditActions.TwoFactorEnabled, AuditActions.TwoFactorDisabled,
            AuditActions.RecoveryCodesReplaced, AuditActions.DeviceTrusted, AuditActions.DeviceRemoved,
            AuditActions.SessionRevoked, AuditActions.TokenRefreshReused
        ];

        // As the client words them (LoginHistoryPage).
        private static readonly Dictionary<string, string> ActionLabels = new()
        {
            [AuditActions.Login] = "Signed in",
            [AuditActions.LoginFailed] = "Sign-in refused",
            [AuditActions.Logout] = "Signed out",
            [AuditActions.Register] = "Account created",
            [AuditActions.PasswordReset] = "Password changed",
            [AuditActions.TwoFactorEnabled] = "Two-step sign-in turned on",
            [AuditActions.TwoFactorDisabled] = "Two-step sign-in turned off",
            [AuditActions.RecoveryCodesReplaced] = "New recovery codes",
            [AuditActions.DeviceTrusted] = "Device remembered",
            [AuditActions.DeviceRemoved] = "Device forgotten",
            [AuditActions.TokenRefreshReused] = "Sign-in ended for safety",
            [AuditActions.SessionRevoked] = "Device signed out"
        };

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<SessionDto>>> GetAll(CancellationToken cancellationToken) =>
            Ok(await sessions.GetActiveAsync(CurrentUserId(), CurrentSessionId(), cancellationToken));

        // The caller's own sign-ins and refused attempts, newest first, taken from the audit log.
        [HttpGet("history")]
        public async Task<ActionResult<IReadOnlyList<LoginHistoryDto>>> GetHistory(
            [FromServices] IUnitOfWork unitOfWork, CancellationToken cancellationToken)
        {
            var userId = CurrentUserId();
            var entries = await unitOfWork.Repository<AuditLog>().Query()
                .Where(l => l.UserId == userId && HistoryActions.Contains(l.Action))
                .OrderByDescending(l => l.TimestampUtc)
                .Take(HistoryLength)
                .Select(l => new LoginHistoryDto(l.Id, l.TimestampUtc, l.Action, l.Success, l.Details, l.IpAddress, l.UserAgent))
                .ToListAsync(cancellationToken);

            return Ok(entries);
        }

        // The same history for the table: one page of it, searched, filtered and sorted.
        [HttpGet("history/page")]
        public async Task<ActionResult<PagedResult<LoginHistoryDto>>> GetHistoryPage(
            [FromServices] IUnitOfWork unitOfWork, [FromQuery] LoginHistoryPageQuery query, CancellationToken cancellationToken)
        {
            var userId = CurrentUserId();
            var entries = unitOfWork.Repository<AuditLog>().Query()
                .Where(l => l.UserId == userId && HistoryActions.Contains(l.Action));

            if (!string.IsNullOrWhiteSpace(query.Action))
            {
                entries = entries.Where(l => l.Action == query.Action);
            }

            if (query.Success is { } success)
            {
                entries = entries.Where(l => l.Success == success);
            }

            if (query.Term is { } term)
            {
                // The words on screen for an action are the client's; a search for them finds the action too.
                var named = ActionLabels.Where(a => a.Value.Contains(term, StringComparison.OrdinalIgnoreCase)).Select(a => a.Key).ToList();

                entries = entries.Where(l =>
                    named.Contains(l.Action)
                    || (l.Details != null && l.Details.ToLower().Contains(term))
                    || (l.IpAddress != null && l.IpAddress.ToLower().Contains(term))
                    || (l.UserAgent != null && l.UserAgent.ToLower().Contains(term)));
            }

            var sorts = new ColumnSorts<AuditLog>(rows => rows.OrderByDescending(l => l.TimestampUtc))
                .Add("timestampUtc", l => l.TimestampUtc)
                .Add("action", l => l.Action)
                .Add("result", l => l.Success)
                .Add("device", l => l.UserAgent ?? "")
                .Add("address", l => l.IpAddress ?? "")
                .Add("details", l => l.Details ?? "");

            return Ok(await entries.ToPageAsync(
                query, sorts, l => l.Id,
                l => new LoginHistoryDto(l.Id, l.TimestampUtc, l.Action, l.Success, l.Details, l.IpAddress, l.UserAgent),
                cancellationToken));
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Revoke(Guid id, CancellationToken cancellationToken)
        {
            if (!await sessions.RevokeAsync(id, CurrentUserId(), "Ended by the user", cancellationToken))
            {
                return NotFound();
            }

            await audit.WriteAsync(AuditActions.SessionRevoked, target: id.ToString(), details: id == CurrentSessionId() ? "This device" : "Another device", cancellationToken: cancellationToken);

            return NoContent();
        }

        // "Sign out everywhere else": ends every live session but the one making the request.
        [HttpPost("revoke-others")]
        public async Task<ActionResult<int>> RevokeOthers(CancellationToken cancellationToken)
        {
            var current = CurrentSessionId();
            if (current is null)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: "This sign-in predates session tracking. Sign in again first.");
            }

            var ended = await sessions.RevokeOthersAsync(CurrentUserId(), current.Value, "Ended by the user", cancellationToken);
            if (ended > 0)
            {
                await audit.WriteAsync(AuditActions.SessionRevoked, details: $"{ended} other session(s)", cancellationToken: cancellationToken);
            }

            return Ok(ended);
        }

        private Guid? CurrentSessionId() =>
            Guid.TryParse(User.FindFirstValue(SessionClaim.Name), out var id) ? id : null;

        private string CurrentUserId() =>
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")
            ?? throw new InvalidOperationException("The token has no user id.");
    }
}
