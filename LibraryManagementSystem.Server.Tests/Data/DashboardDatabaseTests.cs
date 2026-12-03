using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Dashboard;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // The summaries' queries have to be ones PostgreSQL can run, which the in-memory repository cannot show.
    public sealed class DashboardDatabaseTests : ThrowawayDatabaseTests
    {
        [PostgresFact]
        public async Task The_database_answers_the_dashboard_queries()
        {
            var now = DateTime.UtcNow;
            var reader = new ApplicationUser { UserName = "reader", Email = "reader@example.test", IsActive = true };
            reader.StartSubscription(now);
            var genre = new Genre { Id = Guid.NewGuid(), Name = "Fiction" };
            var lent = new Book { Id = Guid.NewGuid(), Title = "Dune", Isbn = "9780441013593", Pages = 100, Genre = genre };
            var idle = new Book { Id = Guid.NewGuid(), Title = "Odes", Isbn = "9780140424201", Pages = 100, Genre = genre };

            await using (var db = NewContext())
            {
                db.AddRange(reader, idle);
                db.Add(new Borrowing
                {
                    Id = Guid.NewGuid(),
                    Book = lent,
                    User = reader,
                    UserId = reader.Id,
                    BorrowedAtUtc = now.AddDays(-1),
                    DueAtUtc = now.AddDays(13)
                });
                await db.SaveChangesAsync();
            }

            await using var context = NewContext();
            var service = new DashboardService(new UnitOfWork(context));

            var rankings = await service.GetBookRankingsAsync(top: 10);
            var expiring = await service.GetExpiringSubscriptionsAsync(now, days: 40);
            var bookings = await service.GetBookingsAsync(now.AddDays(-1), now.AddDays(1));

            Assert.Equal("Dune", Assert.Single(rankings.MostBorrowed).Title);
            Assert.Equal("Odes", Assert.Single(rankings.NeverBorrowed).Title);
            Assert.Equal("reader", Assert.Single(expiring).UserName);
            Assert.Empty(bookings);
        }
    }
}
