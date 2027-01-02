namespace LibraryManagementSystem.Server.Security
{
    // Headers that tell the browser what this site is allowed to do. The Content-Security-Policy is the list of places the
    // website may load from: adding an outside script, font, image or service means adding it here, or the browser blocks it.
    public static class SecurityHeaders
    {
        private static readonly string ContentSecurityPolicy = string.Join("; ",
            "default-src 'self'",
            // Google sign-in (Firebase) loads its popup helper from apis.google.com.
            "script-src 'self' https://apis.google.com",
            // 'unsafe-inline' is for styles only: the text editor and formatted announcements set them.
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
            "font-src 'self' data: https://fonts.gstatic.com",
            "img-src 'self' data: blob:",
            // 'self' covers the SignalR WebSocket. The rest are Google sign-in and, when set up, crash reports to Sentry.
            "connect-src 'self' https://identitytoolkit.googleapis.com https://securetoken.googleapis.com https://www.googleapis.com https://*.sentry.io",
            "frame-src https://*.firebaseapp.com https://apis.google.com https://accounts.google.com",
            "worker-src 'self' blob:",
            "object-src 'none'",
            "base-uri 'self'",
            "form-action 'self'",
            // No other site may show this one in a frame.
            "frame-ancestors 'none'");

        public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use((context, next) =>
        {
            // Set as the answer is sent, so that the error handler clearing the response does not take them with it.
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.ContentSecurityPolicy = ContentSecurityPolicy;
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

                return Task.CompletedTask;
            });

            return next(context);
        });
    }
}
