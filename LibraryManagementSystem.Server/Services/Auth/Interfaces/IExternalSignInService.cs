namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    public interface IExternalSignInService
    {
        // Finds the user this provider login belongs to, or creates one. The account has no password and no role,
        // exactly like a fresh registration: an administrator grants the role. A created account starts with a
        // one-month subscription, as a registered one does.
        Task<ExternalSignInResult> FindOrCreateAsync(ExternalIdentity identity, CancellationToken cancellationToken = default);
    }
}
