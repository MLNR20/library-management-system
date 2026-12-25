using Microsoft.AspNetCore.Identity;

namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    // The user list Firebase Authentication keeps. Changing it takes a service account, unlike verifying a sign-in.
    public interface IFirebaseUsers
    {
        bool IsConfigured { get; }

        // Deletes every Firebase user with this email address or one of these provider logins; returns how many.
        Task<int> DeleteAsync(string? email, IReadOnlyCollection<UserLoginInfo> logins, CancellationToken cancellationToken = default);
    }
}
