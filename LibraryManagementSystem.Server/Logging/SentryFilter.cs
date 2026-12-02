using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sentry;

namespace LibraryManagementSystem.Server.Logging
{
    // What goes to Sentry: errors nobody expected. The failures the API answers on purpose (a rule broken, someone else got
    // there first, a duplicate, a client that hung up) are not bugs, so they are dropped, and the address of what is
    // sent is stripped of its query string, because SignalR puts the access token there.
    public static class SentryFilter
    {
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

            return sentryEvent;
        }
    }
}
