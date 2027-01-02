using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    public interface ISessionService
    {
        // A new sign-in: records the device and returns the refresh token to hand to the client.
        Task<IssuedSession> StartAsync(string userId, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default);

        // Swaps a refresh token for a new one. Only Rotated carries a new RefreshToken.
        Task<RefreshResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

        // Ends the session the refresh token belongs to; null when the token is not a live one.
        Task<UserSession?> RevokeByRefreshTokenAsync(string refreshToken, string reason, CancellationToken cancellationToken = default);

        // Ends one of the user's own sessions; false when it is not theirs, does not exist or is already over.
        Task<bool> RevokeAsync(Guid sessionId, string userId, string reason, CancellationToken cancellationToken = default);

        // Ends every other live session of the user and returns how many.
        Task<int> RevokeOthersAsync(string userId, Guid keepSessionId, string reason, CancellationToken cancellationToken = default);

        // Ends every live session of the user and returns how many.
        Task<int> RevokeAllAsync(string userId, string reason, CancellationToken cancellationToken = default);

        // The user's live sessions, most recently used first.
        Task<IReadOnlyList<SessionDto>> GetActiveAsync(string userId, Guid? currentSessionId, CancellationToken cancellationToken = default);

        // The roles the account holds now, or null when the session is over or the account is not active. Used on every
        // request, so it must stay a single cheap query.
        Task<IReadOnlyList<string>?> GetLiveRolesAsync(Guid sessionId, CancellationToken cancellationToken = default);
    }
}
