namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    public interface IFirebaseTokenValidator
    {
        bool IsConfigured { get; }

        // Null when the token is not a valid, current Firebase token for this project from an allowed provider.
        Task<ExternalIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken = default);
    }
}
