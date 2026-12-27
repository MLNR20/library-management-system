using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Google.Apis.Auth.OAuth2;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Identity;

namespace LibraryManagementSystem.Server.Services.Auth
{
    public class FirebaseUsers : IFirebaseUsers
    {
        private readonly Lazy<FirebaseAuth>? _auth;

        public FirebaseUsers(FirebaseSettings settings)
        {
            var projectId = settings.ProjectId.Trim();
            var serviceAccount = settings.ServiceAccount.Trim();
            if (projectId.Length == 0 || serviceAccount.Length == 0)
            {
                return;
            }

            // Read on first use, so a bad key fails the removal that needed it, not the whole API.
            _auth = new Lazy<FirebaseAuth>(
                () => FirebaseAuth.GetAuth(FirebaseApp.Create(
                    new AppOptions { ProjectId = projectId, Credential = ReadCredential(serviceAccount) },
                    $"accounts-{Guid.NewGuid():N}")),
                LazyThreadSafetyMode.PublicationOnly);
        }

        public bool IsConfigured => _auth is not null;

        public async Task<bool> IsActiveAsync(string email, CancellationToken cancellationToken = default)
        {
            if (_auth is null)
            {
                return false;
            }

            try
            {
                return !(await _auth.Value.GetUserByEmailAsync(email, cancellationToken)).Disabled;
            }
            catch (FirebaseAuthException ex) when (ex.AuthErrorCode == AuthErrorCode.UserNotFound)
            {
                return false;
            }
        }

        public async Task<int> DeleteAsync(string? email, IReadOnlyCollection<UserLoginInfo> logins, CancellationToken cancellationToken = default)
        {
            if (_auth is null)
            {
                return 0;
            }

            // The provider's own id finds the Google user even if its email address differs from the one kept here.
            var identifiers = new List<UserIdentifier>();
            identifiers.AddRange(logins.Select(login => new ProviderIdentifier(login.LoginProvider, login.ProviderKey)));
            if (!string.IsNullOrWhiteSpace(email))
            {
                identifiers.Add(new EmailIdentifier(email));
            }

            if (identifiers.Count == 0)
            {
                return 0;
            }

            var found = await _auth.Value.GetUsersAsync(identifiers, cancellationToken);
            var uids = found.Users.Select(user => user.Uid).Distinct().ToList();
            foreach (var uid in uids)
            {
                try
                {
                    await _auth.Value.DeleteUserAsync(uid, cancellationToken);
                }
                catch (FirebaseAuthException ex) when (ex.AuthErrorCode == AuthErrorCode.UserNotFound)
                {
                    // Already gone, which is what was wanted.
                }
            }

            return uids.Count;
        }

        // The setting is either the key itself (handy as a hosting variable) or the path of the downloaded file.
        private static GoogleCredential ReadCredential(string serviceAccount) =>
            (serviceAccount.StartsWith('{')
                ? CredentialFactory.FromJson<ServiceAccountCredential>(serviceAccount)
                : CredentialFactory.FromFile<ServiceAccountCredential>(serviceAccount))
            .ToGoogleCredential();
    }
}
