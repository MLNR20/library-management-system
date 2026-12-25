namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    public interface IAccountDeactivationService
    {
        // Activates or deactivates the account and records it; deactivating also removes it from Firebase. False when
        // there is no such account.
        Task<bool> SetActiveAsync(string userId, bool isActive);

        // Removes the account's Firebase user and records what happened. Never throws for a Firebase failure: the account
        // stays deactivated here either way. actorName is who the audit log names when nobody is signed in.
        Task RemoveFromFirebaseAsync(string userId, string? actorName = null);
    }
}
