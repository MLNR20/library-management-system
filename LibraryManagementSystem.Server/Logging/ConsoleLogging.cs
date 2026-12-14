using System.Security.Claims;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace LibraryManagementSystem.Server.Logging
{
    public static class ConsoleLogging
    {
        // One JSON object per line outside development, so a log service (Better Stack, Grafana Loki, Render's own search)
        // can filter by field: level, message, request id, status. Plain readable text while developing.
        public static LoggerConfiguration WriteToConsole(this LoggerConfiguration configuration, bool json) =>
            json ? configuration.WriteTo.Console(new RenderedCompactJsonFormatter()) : configuration.WriteTo.Console();

        // How loudly the one line written per request is logged. Errors stay Error; the health probes, which a host and an
        // uptime monitor call every few seconds, drop to Verbose so they do not bury everything else.
        public static LogEventLevel RequestLevel(HttpContext http, double elapsedMilliseconds, Exception? exception) =>
            exception is not null || http.Response.StatusCode >= 500 ? LogEventLevel.Error
            : http.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose
            : LogEventLevel.Information;

        // Adds who asked to that line, as the account's id only: enough to follow one person's problem through the log
        // without putting names or email addresses in it.
        public static void EnrichRequest(IDiagnosticContext diagnostics, HttpContext http)
        {
            var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? http.User.FindFirstValue("sub");
            if (userId is not null)
            {
                diagnostics.Set("UserId", userId);
            }
        }
    }
}
