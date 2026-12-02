using LibraryManagementSystem.Server.Data;

namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    public interface ITokenService
    {
        // sessionId ties the token to a UserSession so revoking the session also stops the token (see SessionClaim).
        AccessToken CreateAccessToken(ApplicationUser user, IEnumerable<string> roles, Guid sessionId);
    }
}
