using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Services.Auth
{
    // A trusted device is kept in Identity's own token table (AspNetUserTokens), one row each, so it needs no table of its
    // own and goes away with its user. The row holds only a hash of the device's secret.
    public class TwoFactorService(UserManager<ApplicationUser> users, IUnitOfWork unitOfWork) : ITwoFactorService
    {
        // How long a device is remembered before it has to give a code again.
        public static readonly TimeSpan DeviceLifetime = TimeSpan.FromDays(90);

        private const string Provider = "TrustedDevice";

        // Stamp is the account's security stamp at the time. Changing the password or the authenticator replaces the
        // stamp, which drops every trusted device without having to find them.
        private sealed record Device(
            string TokenHash, string Stamp, DateTime CreatedAtUtc, DateTime LastUsedAtUtc, DateTime ExpiresAtUtc,
            string? IpAddress, string? UserAgent);

        public async Task<bool> VerifyCodeAsync(ApplicationUser user, string code)
        {
            // Apps show the code in two groups, and people type it that way.
            var typed = code.Replace(" ", string.Empty).Trim();
            if (typed.Length == 6 && typed.All(char.IsAsciiDigit))
            {
                return await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, typed);
            }

            // Recovery codes look like ABCDE-FGHJK; accept them in either case and without the dash.
            var recovery = typed.ToUpperInvariant();
            if (recovery.Length == 10 && !recovery.Contains('-'))
            {
                recovery = $"{recovery[..5]}-{recovery[5..]}";
            }

            return (await users.RedeemTwoFactorRecoveryCodeAsync(user, recovery)).Succeeded;
        }

        public async Task<string> TrustDeviceAsync(ApplicationUser user, string? ipAddress, string? userAgent)
        {
            var id = Guid.NewGuid();
            var (token, hash) = RefreshTokens.Create(id);
            var now = DateTime.UtcNow;

            await SaveAsync(user, id, new Device(
                hash, await users.GetSecurityStampAsync(user), now, now, now + DeviceLifetime,
                Truncate(ipAddress, 45), Truncate(userAgent, 300)));

            return token;
        }

        public async Task<bool> IsTrustedAsync(ApplicationUser user, string? deviceToken, string? ipAddress)
        {
            if (!RefreshTokens.TryParse(deviceToken, out var id, out var hash))
            {
                return false;
            }

            var device = Read(await users.GetAuthenticationTokenAsync(user, Provider, id.ToString("N")));
            if (device is null || !Honoured(device, await users.GetSecurityStampAsync(user)) || !SameHash(hash, device.TokenHash))
            {
                return false;
            }

            await SaveAsync(user, id, device with { LastUsedAtUtc = DateTime.UtcNow, IpAddress = Truncate(ipAddress, 45) });

            return true;
        }

        public async Task<IReadOnlyList<TrustedDeviceDto>> GetDevicesAsync(
            ApplicationUser user, string? currentToken, CancellationToken cancellationToken = default)
        {
            var stamp = await users.GetSecurityStampAsync(user);
            var rows = await RowsAsync(user, cancellationToken);
            RefreshTokens.TryParse(currentToken, out var currentId, out var currentHash);

            return rows
                .Select(row => (Id: Guid.ParseExact(row.Name, "N"), Device: Read(row.Value)))
                .Where(row => row.Device is not null && Honoured(row.Device, stamp))
                .OrderByDescending(row => row.Device!.LastUsedAtUtc)
                .Select(row => new TrustedDeviceDto(
                    row.Id, row.Device!.CreatedAtUtc, row.Device.LastUsedAtUtc, row.Device.ExpiresAtUtc,
                    row.Device.IpAddress, row.Device.UserAgent,
                    row.Id == currentId && SameHash(currentHash, row.Device.TokenHash)))
                .ToList();
        }

        public async Task<bool> RemoveDeviceAsync(ApplicationUser user, Guid deviceId)
        {
            var name = deviceId.ToString("N");
            if (await users.GetAuthenticationTokenAsync(user, Provider, name) is null)
            {
                return false;
            }

            IdentityException.ThrowIfFailed(await users.RemoveAuthenticationTokenAsync(user, Provider, name));

            return true;
        }

        public async Task RemoveAllDevicesAsync(ApplicationUser user, CancellationToken cancellationToken = default)
        {
            foreach (var row in await RowsAsync(user, cancellationToken))
            {
                IdentityException.ThrowIfFailed(await users.RemoveAuthenticationTokenAsync(user, Provider, row.Name));
            }
        }

        private Task<List<IdentityUserToken<string>>> RowsAsync(ApplicationUser user, CancellationToken cancellationToken) =>
            unitOfWork.Repository<IdentityUserToken<string>>().Query()
                .Where(t => t.UserId == user.Id && t.LoginProvider == Provider)
                .ToListAsync(cancellationToken);

        private async Task SaveAsync(ApplicationUser user, Guid id, Device device) =>
            IdentityException.ThrowIfFailed(
                await users.SetAuthenticationTokenAsync(user, Provider, id.ToString("N"), JsonSerializer.Serialize(device)));

        private static Device? Read(string? json) => json is null ? null : JsonSerializer.Deserialize<Device>(json);

        private static bool Honoured(Device device, string stamp) => device.ExpiresAtUtc > DateTime.UtcNow && device.Stamp == stamp;

        private static bool SameHash(string a, string b) =>
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

        private static string? Truncate(string? value, int max) =>
            string.IsNullOrEmpty(value) ? null : value.Length <= max ? value : value[..max];
    }

    // The trusted device's token travels as a cookie that scripts cannot read. One per account, so that people sharing a
    // browser do not replace each other's.
    public static class DeviceCookie
    {
        public static string Name(string userId) =>
            "lms_device_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(userId)))[..16];

        public static void Append(HttpResponse response, string userId, string token) =>
            response.Cookies.Append(Name(userId), token, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = "/api",
                MaxAge = TwoFactorService.DeviceLifetime,
                IsEssential = true
            });
    }
}
