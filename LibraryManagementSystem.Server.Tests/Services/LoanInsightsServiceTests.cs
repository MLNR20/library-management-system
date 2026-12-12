using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Borrowings;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Services
{
    // Daily loan counts and the due lists, with no database (LoanInsightsDatabaseTests runs the queries on a real one).
    public class LoanInsightsServiceTests
    {
        private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

        private readonly InMemoryUnitOfWork unitOfWork = new();
        private readonly LoanInsightsService service;

        public LoanInsightsServiceTests() => service = new LoanInsightsService(
            unitOfWork,
            Options.Create(new BorrowingSettings { PenaltyPerDay = 2m }),
            Options.Create(new ReminderSettings { DueSoonDays = 3 }));

        private Borrowing Lend(
            DateTime borrowedAtUtc, DateTime? dueAtUtc = null, DateTime? returnedAtUtc = null, DateTime? returnRequestedAtUtc = null,
            string title = "A book")
        {
            var user = new ApplicationUser { Id = "reader-1", UserName = "reader" };
            var book = new Book { Id = Guid.NewGuid(), Title = title };
            var loan = new Borrowing
            {
                Id = Guid.NewGuid(),
                Book = book,
                BookId = book.Id,
                User = user,
                UserId = user.Id,
                BorrowedAtUtc = borrowedAtUtc,
                DueAtUtc = dueAtUtc ?? borrowedAtUtc.AddDays(14),
                ReturnedAtUtc = returnedAtUtc,
                ReturnRequestedAtUtc = returnRequestedAtUtc
            };
            unitOfWork.Fake<Borrowing>().Items.Add(loan);

            return loan;
        }

        [Fact]
        public async Task Every_day_is_listed_oldest_first_with_zero_for_a_quiet_one()
        {
            Lend(Now.AddHours(-1));
            Lend(Now.AddHours(-2), returnedAtUtc: Now);
            Lend(Now.AddDays(-2));
            // Before the window.
            Lend(Now.AddDays(-3));

            var days = await service.GetDailyLoansAsync(Now, days: 3, utcOffsetMinutes: 0);

            Assert.Equal([new DateOnly(2026, 6, 13), new DateOnly(2026, 6, 14), new DateOnly(2026, 6, 15)], days.Select(d => d.Date));
            Assert.Equal([1, 0, 2], days.Select(d => d.Count));
        }

        [Fact]
        public async Task Days_are_counted_in_the_callers_time_zone()
        {
            // 20:00 UTC on the 14th is already the 15th eight hours ahead of UTC.
            Lend(new DateTime(2026, 6, 14, 20, 0, 0, DateTimeKind.Utc));

            var days = await service.GetDailyLoansAsync(Now, days: 2, utcOffsetMinutes: 8 * 60);

            Assert.Equal([0, 1], days.Select(d => d.Count));
        }

        [Fact]
        public async Task Late_loans_and_loans_about_to_fall_due_are_listed_apart()
        {
            Lend(Now.AddDays(-20), dueAtUtc: Now.AddDays(-1), title: "Late");
            Lend(Now.AddDays(-30), dueAtUtc: Now.AddDays(-5), title: "Later");
            Lend(Now.AddDays(-12), dueAtUtc: Now.AddDays(2), title: "Soon");
            Lend(Now.AddDays(-1), dueAtUtc: Now.AddDays(13), title: "Not yet");

            var due = await service.GetDueLoansAsync(Now);

            Assert.Equal(3, due.DueSoonDays);
            Assert.Equal(["Later", "Late"], due.Overdue.Select(l => l.BookTitle));
            Assert.Equal([5, 1], due.Overdue.Select(l => l.OverdueDays));
            Assert.Equal([10m, 2m], due.Overdue.Select(l => l.PenaltyAmount));
            Assert.Equal("Soon", Assert.Single(due.DueSoon).BookTitle);
        }

        [Fact]
        public async Task The_counts_match_the_lists()
        {
            Lend(Now.AddDays(-20), dueAtUtc: Now.AddDays(-1));
            Lend(Now.AddDays(-30), dueAtUtc: Now.AddDays(-5));
            Lend(Now.AddDays(-12), dueAtUtc: Now.AddDays(2));
            Lend(Now.AddDays(-1), dueAtUtc: Now.AddDays(13));
            // Neither of these is chased, so neither is counted.
            Lend(Now.AddDays(-20), dueAtUtc: Now.AddDays(-1), returnedAtUtc: Now);
            Lend(Now.AddDays(-20), dueAtUtc: Now.AddDays(-1), returnRequestedAtUtc: Now);

            var counts = await service.GetDueCountsAsync(Now);
            var lists = await service.GetDueLoansAsync(Now);

            Assert.Equal((3, 2, 1), (counts.DueSoonDays, counts.Overdue, counts.DueSoon));
            Assert.Equal((lists.Overdue.Count, lists.DueSoon.Count), (counts.Overdue, counts.DueSoon));
        }

        [Fact]
        public async Task Books_already_brought_back_are_not_chased()
        {
            Lend(Now.AddDays(-20), dueAtUtc: Now.AddDays(-1), returnedAtUtc: Now);
            // Waiting for a librarian to approve the return.
            Lend(Now.AddDays(-20), dueAtUtc: Now.AddDays(-1), returnRequestedAtUtc: Now);

            var due = await service.GetDueLoansAsync(Now);

            Assert.Empty(due.Overdue);
            Assert.Empty(due.DueSoon);
        }
    }
}
