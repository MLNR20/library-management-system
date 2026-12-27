using Microsoft.AspNetCore.Identity;

namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    // The user list Firebase Authentication keeps. Changing it takes a service account, unlike verifying a sign-in.
    public interface IFirebaseUsers
    {
        bool IsConfigured { get; }

        // Whether Firebase has an enabled user with this email address. False when no service account is configured.
        Task<bool> IsActiveAsync(string email, CancellationToken cancellationToken = default);

        // Deletes every Firebase user with this email address or one of these provider logins; returns how many.
        Task<int> DeleteAsync(string? email, IReadOnlyCollection<UserLoginInfo> logins, CancellationToken cancellationToken = default);
    }
}
