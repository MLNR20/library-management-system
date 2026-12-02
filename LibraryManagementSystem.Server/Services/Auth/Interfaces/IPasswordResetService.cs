namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    public interface IPasswordResetService
    {
        // Emails a reset link when the address belongs to a password account. Callers must not tell the requester the outcome.
        Task<PasswordResetRequestResult> RequestAsync(string email);

        // Sets the new password if the link is still good, then signs the account out everywhere.
        Task<PasswordResetResult> ResetAsync(string userId, string token, string newPassword, CancellationToken cancellationToken = default);
    }
}
