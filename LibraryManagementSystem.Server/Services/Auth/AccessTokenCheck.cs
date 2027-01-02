using System.Security.Claims;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;

namespace LibraryManagementSystem.Server.Services.Auth
{
    // A signed token is not enough: its session must still be live and its account active, and what the account may do is
    // what it may do now, not what it could when the token was made.
    public static class AccessTokenCheck
    {
        // Why the token is refused, or null when it is good. The token's roles are replaced with the account's current ones,
        // so a role taken away (or given) counts from the next request.
        public static async Task<string?> ApplyAsync(
            ClaimsPrincipal principal, ISessionService sessions, CancellationToken cancellationToken = default)
        {
            if (principal.Identity is not ClaimsIdentity identity
                || !Guid.TryParse(identity.FindFirst(SessionClaim.Name)?.Value, out var sessionId)
                || await sessions.GetLiveRolesAsync(sessionId, cancellationToken) is not { } roles)
            {
                return "The session has ended.";
            }

            foreach (var claim in identity.FindAll(identity.RoleClaimType).ToList())
            {
                identity.RemoveClaim(claim);
            }

            identity.AddClaims(roles.Select(role => new Claim(identity.RoleClaimType, role)));

            return null;
        }
    }
}
