using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;

namespace LibraryManagementSystem.Server.Services.Auth.Interfaces
{
    // The second step of a sign-in: a code from an authenticator app, and the devices that need not be asked again.
    public interface ITwoFactorService
    {
        // True for the current authenticator code, or for an unused recovery code, which this uses up.
        Task<bool> VerifyCodeAsync(ApplicationUser user, string code);

        // Remembers a device and returns the token it keeps. Any number of devices can be trusted at once.
        Task<string> TrustDeviceAsync(ApplicationUser user, string? ipAddress, string? userAgent);

        // Whether the token is one this account gave out and still honours. Records that it was used.
        Task<bool> IsTrustedAsync(ApplicationUser user, string? deviceToken, string? ipAddress);

        // The trusted devices, most recently used first. IsCurrent marks the one the given token belongs to.
        Task<IReadOnlyList<TrustedDeviceDto>> GetDevicesAsync(ApplicationUser user, string? currentToken, CancellationToken cancellationToken = default);

        // False when this account has no such device.
        Task<bool> RemoveDeviceAsync(ApplicationUser user, Guid deviceId);

        Task RemoveAllDevicesAsync(ApplicationUser user, CancellationToken cancellationToken = default);
    }
}
