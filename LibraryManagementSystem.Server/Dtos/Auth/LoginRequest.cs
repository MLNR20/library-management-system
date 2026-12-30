namespace LibraryManagementSystem.Server.Dtos.Auth
{
    // Code is only needed on a device the account does not trust yet; RememberDevice then trusts it.
    public record LoginRequest(string UserName, string Password, string? Code = null, bool RememberDevice = false);
}
