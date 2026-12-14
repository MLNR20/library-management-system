using System.Text.RegularExpressions;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sentry;
using Sentry.AspNetCore;
using Sentry.Extensions.Logging;

namespace LibraryManagementSystem.Server.Logging
{
    // What goes to Sentry: errors nobody expected. The failures the API answers on purpose (a rule broken, someone else got
    // there first, a duplicate, a client that hung up) are not bugs, so they are dropped, and the address of what is
    // sent is stripped of its query string, because SignalR puts the access token there. Email addresses are blanked out,
    // because a mail server's error message can name the recipient.
    public static partial class SentryFilter
    {
        // The framework logs these as errors too, but they only repeat a failure that reaches the caller (a database
        // query, a request) or that the API logs itself (a health check). Passed on, one database outage would use up a
        // month of Sentry's free quota, since every health probe would send several.
        private static readonly string[] Echoes =
        [
            "Microsoft.EntityFrameworkCore",
            "Microsoft.Extensions.Diagnostics.HealthChecks",
            "Serilog.AspNetCore.RequestLoggingMiddleware"
        ];

        public static void Apply(SentryAspNetCoreOptions options)
        {
            options.SendDefaultPii = false;
            options.Release ??= Environment.GetEnvironmentVariable("RENDER_GIT_COMMIT");
            // A log entry filter, not BeforeSend: it must act before Sentry remembers the exception, or the later, real
            // report of the same exception would be thrown away as a duplicate.
            options.AddLogEntryFilter((category, _, _, _) => IsEcho(category));
            options.SetBeforeBreadcrumb((breadcrumb, _) => Redact(breadcrumb));
            options.SetBeforeSend(BeforeSend);
        }

        public static bool IsEcho(string category) => Echoes.Any(echo => category.StartsWith(echo, StringComparison.Ordinal));

        [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+")]
        private static partial Regex EmailAddress();

        public static string? Redact(string? text) => text is null ? null : EmailAddress().Replace(text, "[email]");

        private static Breadcrumb Redact(Breadcrumb breadcrumb) => new(
            Redact(breadcrumb.Message) ?? string.Empty,
            breadcrumb.Type ?? string.Empty,
            breadcrumb.Data?.ToDictionary(entry => entry.Key, entry => Redact(entry.Value)!),
            breadcrumb.Category,
            breadcrumb.Level);

        public static bool IsExpected(Exception? exception) => exception switch
        {
            null => false,
            OperationCanceledException => true,
            BadHttpRequestException => true,
            DbUpdateConcurrencyException => true,
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => true,
            BorrowingException or ReservationException or StudyTableException or IdentityException => true,
            _ => false
        };

        public static SentryEvent? BeforeSend(SentryEvent sentryEvent, SentryHint hint)
        {
            if (IsExpected(sentryEvent.Exception))
            {
                return null;
            }

            if (sentryEvent.Request is { } request)
            {
                request.QueryString = null;
                request.Url = request.Url?.Split('?')[0];
            }

            foreach (var exception in sentryEvent.SentryExceptions ?? [])
            {
                exception.Value = Redact(exception.Value);
            }

            if (sentryEvent.Message is { } message)
            {
                message.Formatted = Redact(message.Formatted);
                message.Params = message.Params?.Select(value => value is string text ? Redact(text)! : value).ToList();
            }

            return sentryEvent;
        }
    }
}
