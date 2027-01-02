using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace LibraryManagementSystem.Server.Tests.Fakes
{
    // Firebase's user list as the registration check sees it: the emails it holds as enabled, or an outage.
    public sealed class StubFirebaseUsers(bool fails = false, params string[] active) : IFirebaseUsers
    {
        public bool IsConfigured => true;

        public Task<bool> IsActiveAsync(string email, CancellationToken cancellationToken = default) => fails
            ? throw new InvalidOperationException("Firebase is unreachable.")
            : Task.FromResult(active.Contains(email, StringComparer.OrdinalIgnoreCase));

        public Task<int> DeleteAsync(string? email, IReadOnlyCollection<UserLoginInfo> logins, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);
    }
}
