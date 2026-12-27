namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    public interface IRegistrationEmailCheck
    {
        // Why this email cannot be registered, or null when this check has no objection.
        Task<string?> ProblemAsync(string email, CancellationToken cancellationToken = default);
    }
}
