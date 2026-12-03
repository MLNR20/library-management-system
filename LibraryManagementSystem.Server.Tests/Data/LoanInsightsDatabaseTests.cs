using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Borrowings;
using LibraryManagementSystem.Server.Settings;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // PostgreSQL is strict about the kind of the dates it is compared with, which the in-memory repository cannot show.
    public sealed class LoanInsightsDatabaseTests : ThrowawayDatabaseTests
    {
        [PostgresFact]
        public async Task The_database_answers_both_loan_queries()
        {
            var now = DateTime.UtcNow;
            var reader = new ApplicationUser { UserName = "reader", Email = "reader@example.test", IsActive = true };
            var genre = new Genre { Id = Guid.NewGuid(), Name = "Fiction" };
            var book = new Book { Id = Guid.NewGuid(), Title = "Dune", Isbn = "9780441013593", Pages = 100, Genre = genre };

            await using (var db = NewContext())
            {
                db.Add(new Borrowing
                {
                    Id = Guid.NewGuid(),
                    Book = book,
                    User = reader,
                    UserId = reader.Id,
                    BorrowedAtUtc = now.AddDays(-3),
                    DueAtUtc = now.AddDays(-1)
                });
                await db.SaveChangesAsync();
            }

            await using var context = NewContext();
            var service = new LoanInsightsService(
                new UnitOfWork(context), Options.Create(new BorrowingSettings()), Options.Create(new ReminderSettings()));

            var daily = await service.GetDailyLoansAsync(now, days: 7, utcOffsetMinutes: 480);
            var due = await service.GetDueLoansAsync(now);

            Assert.Equal(7, daily.Count);
            Assert.Equal(1, daily.Sum(d => d.Count));
            Assert.Equal("reader", Assert.Single(due.Overdue).UserName);

            var counts = await service.GetDueCountsAsync(now);
            Assert.Equal((1, 0), (counts.Overdue, counts.DueSoon));
        }
    }
}
