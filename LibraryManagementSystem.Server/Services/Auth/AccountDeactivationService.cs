using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Hubs;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Audit.Interfaces;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace LibraryManagementSystem.Server.Services.Auth
{
    // Deactivating an account, and keeping it out of Firebase. A Google sign-in makes a new Firebase user each time, so
    // that sign-in removes it again. Anything that deletes accounts must call RemoveFromFirebaseAsync first, while the
    // logins still exist. Reactivating needs nothing: the next Google sign-in matches the same account.
    public class AccountDeactivationService(
        IFirebaseUsers firebase,
        UserManager<ApplicationUser> users,
        IAuditService audit,
        ISessionService sessions,
        IHubConnections connections,
        ILogger<AccountDeactivationService> logger) : IAccountDeactivationService
    {
        private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

        // No cancellation token from the request: once the account is deactivated, a closed browser must not stop the rest.
        public async Task<bool> SetActiveAsync(string userId, bool isActive)
        {
            var user = await users.FindByIdAsync(userId);
            if (user is null)
            {
                return false;
            }

            if (user.IsActive != isActive)
            {
                user.IsActive = isActive;
                IdentityException.ThrowIfFailed(await users.UpdateAsync(user));
            }

            await audit.WriteAsync(isActive ? AuditActions.UserActivated : AuditActions.UserDeactivated, target: user.UserName);

            // Also when it was already deactivated, so that a removal that failed can be tried again.
            if (!isActive)
            {
                // Every device is signed out at once, and open real-time connections are dropped.
                await sessions.RevokeAllAsync(userId, "Account deactivated");
                connections.Disconnect(userId);
                await RemoveFromFirebaseAsync(userId);
            }

            return true;
        }

        public async Task RemoveFromFirebaseAsync(string userId, string? actorName = null)
        {
            var user = await users.FindByIdAsync(userId);
            if (user is null)
            {
                return;
            }

            var logins = (await users.GetLoginsAsync(user)).ToList();

            if (!firebase.IsConfigured)
            {
                // Only an account that signed in through Firebase certainly has a user there.
                if (logins.Count > 0)
                {
                    logger.LogWarning("No Firebase service account is set, so user {UserId} is still in Firebase", user.Id);
                    await AuditAsync(user, actorName, success: false, "No Firebase service account is set");
                }

                return;
            }

            int removed;
            try
            {
                using var timeout = new CancellationTokenSource(TimeLimit);
                removed = await firebase.DeleteAsync(user.Email, logins, timeout.Token);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not remove user {UserId} from Firebase", user.Id);
                await AuditAsync(user, actorName, success: false, "Firebase did not accept the removal; deactivate again to retry");

                return;
            }

            if (removed > 0)
            {
                await AuditAsync(user, actorName, success: true, details: null);
            }
        }

        private Task AuditAsync(ApplicationUser user, string? actorName, bool success, string? details) =>
            audit.WriteAsync(
                AuditActions.UserRemovedFromFirebase,
                success,
                target: user.UserName,
                details: details,
                userId: actorName is null ? null : user.Id,
                userName: actorName);
    }
}
