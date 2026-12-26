using LibraryManagementSystem.Server.Data;
using Microsoft.AspNetCore.Identity;

namespace LibraryManagementSystem.Server.Services.Auth
{
    // The one answer to "may this account hold a session?". Password sign-in, Google sign-in and token refresh all ask it.
    public static class AccountStatus
    {
        // Why the account may not sign in, for the audit log, or null when it may.
        public static async Task<string?> ProblemAsync(UserManager<ApplicationUser> users, ApplicationUser user) =>
            !user.IsActive ? "Account is deactivated"
            : await users.IsLockedOutAsync(user) ? "Account is locked out"
            : null;
    }
}
