using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace LibraryManagementSystem.Server.Services.Auth
{
    // Refuses a registration for an email that is already in use by an account that is active in both places accounts
    // live: here and in Firebase Authentication.
    //
    // The other combinations are deliberately left to Identity's unique-email rule, which refuses every email this database
    // already has:
    //   here but not in Firebase (a password account), or disabled there: refused by Identity
    //   here but deactivated: refused by Identity, so registering cannot bring the account back
    //   in Firebase only: no account here, so registration is allowed
    public class RegistrationEmailCheck(
        UserManager<ApplicationUser> users, IFirebaseUsers firebase, ILogger<RegistrationEmailCheck> logger)
        : IRegistrationEmailCheck
    {
        public const string Message = "An active account with this email already exists. Sign in instead.";

        public async Task<string?> ProblemAsync(string email, CancellationToken cancellationToken = default)
        {
            var existing = await users.FindByEmailAsync(email.Trim());
            if (existing is not { IsActive: true })
            {
                return null;
            }

            try
            {
                return await firebase.IsActiveAsync(email.Trim(), cancellationToken) ? Message : null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Not a way round the rule: the email is in this database, so Identity still refuses it.
                logger.LogWarning(ex, "Could not ask Firebase about a registration email");

                return null;
            }
        }
    }
}
