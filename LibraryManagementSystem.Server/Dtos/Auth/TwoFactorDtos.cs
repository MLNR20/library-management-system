namespace LibraryManagementSystem.Server.Dtos.Auth
{
    // One device that may sign in without a code. IsCurrent marks the browser the request came from.
    public record TrustedDeviceDto(
        Guid Id,
        DateTime CreatedAtUtc,
        DateTime LastUsedAtUtc,
        DateTime ExpiresAtUtc,
        string? IpAddress,
        string? UserAgent,
        bool IsCurrent);

    // HasPassword is false for accounts that only sign in with Google, which have no password to confirm.
    public record TwoFactorStatusDto(
        bool Enabled, bool HasPassword, int RecoveryCodesLeft, IReadOnlyList<TrustedDeviceDto> Devices);

    public record TwoFactorSetupRequest(string? Password);

    // What an authenticator app needs: the key to type in, or the address that opens the app with it filled in.
    public record TwoFactorSetupDto(string SharedKey, string AuthenticatorUri);

    public record TwoFactorCodeRequest(string Code);

    // Shown once; each works one time in place of an authenticator code.
    public record RecoveryCodesDto(IReadOnlyList<string> RecoveryCodes);

    // One line of the login history: a sign-in, a refused one, a sign-out or a change to how the account signs in.
    public record LoginHistoryDto(
        Guid Id,
        DateTime TimestampUtc,
        string Action,
        bool Success,
        string? Details,
        string? IpAddress,
        string? UserAgent);
}
