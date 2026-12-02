using LibraryManagementSystem.Server.Logging;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sentry;
using Serilog.Events;

namespace LibraryManagementSystem.Server.Tests.Services
{
    // What reaches Sentry and how loudly each request is logged.
    public class OperationsTests
    {
        private static PostgresException UniqueViolation() =>
            new("duplicate", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation);

        public static TheoryData<Exception> Expected =>
        [
            new OperationCanceledException(),
            new TaskCanceledException(),
            new DbUpdateConcurrencyException("stale"),
            new DbUpdateException("duplicate", UniqueViolation()),
            new BookStateException("not allowed"),
            new BookReservationException("not allowed"),
            new BorrowingException("not allowed"),
            new ReservationException("clash"),
            new StudyTableException("not a reading room"),
            new IdentityException([new IdentityError { Code = "x", Description = "y" }]),
            new BadHttpRequestException("bad")
        ];

        public static TheoryData<Exception> Unexpected =>
        [
            new InvalidOperationException("a bug"),
            new NullReferenceException(),
            new KeyNotFoundException("missing"),
            new DbUpdateException("another database error", new InvalidOperationException()),
            new DbUpdateException("a different violation", new PostgresException("fk", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation))
        ];

        [Theory]
        [MemberData(nameof(Expected))]
        public void Failures_the_api_answers_on_purpose_are_not_sent(Exception exception)
        {
            Assert.True(SentryFilter.IsExpected(exception));
            Assert.Null(SentryFilter.BeforeSend(new SentryEvent(exception), new SentryHint()));
        }

        [Theory]
        [MemberData(nameof(Unexpected))]
        public void Anything_else_is_sent(Exception exception)
        {
            Assert.False(SentryFilter.IsExpected(exception));
            Assert.NotNull(SentryFilter.BeforeSend(new SentryEvent(exception), new SentryHint()));
        }

        [Fact]
        public void An_event_without_an_exception_is_sent()
        {
            Assert.NotNull(SentryFilter.BeforeSend(new SentryEvent(), new SentryHint()));
        }

        [Fact]
        public void The_query_string_is_removed_because_signalr_puts_the_access_token_there()
        {
            var sentryEvent = new SentryEvent(new InvalidOperationException("a bug"))
            {
                Request = new SentryRequest { Url = "https://api.example.test/hubs/borrowings?access_token=SECRET", QueryString = "access_token=SECRET" }
            };

            var sent = SentryFilter.BeforeSend(sentryEvent, new SentryHint());

            Assert.NotNull(sent);
            Assert.Equal("https://api.example.test/hubs/borrowings", sent.Request.Url);
            Assert.Null(sent.Request.QueryString);
        }

        private static LogEventLevel LevelFor(string path, int status, Exception? exception = null)
        {
            var context = new DefaultHttpContext();
            context.Request.Path = path;
            context.Response.StatusCode = status;

            return ConsoleLogging.RequestLevel(context, 5, exception);
        }

        [Theory]
        [InlineData("/api/books", 200, LogEventLevel.Information)]
        [InlineData("/api/books", 404, LogEventLevel.Information)]
        [InlineData("/api/books", 500, LogEventLevel.Error)]
        [InlineData("/health/live", 200, LogEventLevel.Verbose)]
        [InlineData("/health/ready", 200, LogEventLevel.Verbose)]
        [InlineData("/health/ready", 503, LogEventLevel.Error)]
        public void Requests_are_logged_at_the_level_that_fits_them(string path, int status, LogEventLevel expected)
        {
            Assert.Equal(expected, LevelFor(path, status));
        }

        [Fact]
        public void A_request_that_threw_is_an_error_even_on_a_health_path()
        {
            Assert.Equal(LogEventLevel.Error, LevelFor("/health/ready", 200, new InvalidOperationException()));
        }
    }
}
