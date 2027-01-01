namespace LibraryManagementSystem.Server.Services.Auth
{
    // The tokens of a signed-in browser. Scripts cannot read them (HttpOnly), they are only sent over HTTPS (Secure), and
    // no other site can make the browser send them (SameSite=Strict), which is what stops cross-site request forgery.
    public static class SessionCookies
    {
        public const string Access = "lms_access";

        public const string Refresh = "lms_refresh";

        // The access token goes with every API call, including the SignalR hub under /api/hubs. The refresh token is
        // only ever needed by refresh and logout.
        private const string AccessPath = "/api";

        private const string RefreshPath = "/api/v1/auth";

        public static void Append(
            HttpResponse response, string accessToken, DateTime accessExpiresAtUtc, string refreshToken, DateTime refreshExpiresAtUtc)
        {
            response.Cookies.Append(Access, accessToken, Options(AccessPath, accessExpiresAtUtc));
            response.Cookies.Append(Refresh, refreshToken, Options(RefreshPath, refreshExpiresAtUtc));
        }

        // A cookie is only removed by an answer that names the same path.
        public static void Clear(HttpResponse response)
        {
            response.Cookies.Delete(Access, Options(AccessPath));
            response.Cookies.Delete(Refresh, Options(RefreshPath));
        }

        private static CookieOptions Options(string path, DateTime? expiresAtUtc = null) => new()
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = path,
            Expires = expiresAtUtc is { } expires ? new DateTimeOffset(DateTime.SpecifyKind(expires, DateTimeKind.Utc)) : null,
            IsEssential = true
        };
    }
}
