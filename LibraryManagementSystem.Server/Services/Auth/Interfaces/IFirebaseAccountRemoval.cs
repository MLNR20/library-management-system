namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    public interface IFirebaseAccountRemoval
    {
        // Removes an account's Firebase user and records what happened. Never throws for a Firebase failure: the account
        // stays deactivated here either way. actorName is who the audit log names when nobody is signed in.
        Task RemoveAsync(string userId, string? actorName = null);
    }
}
