using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Dashboard;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Dashboard;
using LibraryManagementSystem.Server.Tests.Fakes;

namespace LibraryManagementSystem.Server.Tests.Services
{
    // The dashboard summaries with no database (DashboardDatabaseTests runs the queries on a real one).
    public class DashboardServiceTests
    {
        private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

        private readonly InMemoryUnitOfWork unitOfWork = new();
        private readonly DashboardService service;
        private readonly ApplicationUser reader = new() { Id = "reader-1", UserName = "reader", Email = "reader@example.test" };

        public DashboardServiceTests() => service = new DashboardService(unitOfWork);

        private void BookTable(string name, DateTime startUtc, ReservationStatus status = ReservationStatus.Approved) =>
            unitOfWork.Fake<TableReservation>().Items.Add(new TableReservation
            {
                Id = Guid.NewGuid(),
                Table = new StudyTable { Id = Guid.NewGuid(), Name = name },
                User = reader,
                UserId = reader.Id,
                StartUtc = startUtc,
                EndUtc = startUtc.AddHours(1),
                Status = status
            });

        private Book Shelve(string title, int year)
        {
            var book = new Book { Id = Guid.NewGuid(), Title = title, DateAcquired = new DateOnly(year, 1, 1) };
            unitOfWork.Fake<Book>().Items.Add(book);

            return book;
        }

        private void Lend(Book book, int times)
        {
            for (var i = 0; i < times; i++)
            {
                unitOfWork.Fake<Borrowing>().Items.Add(new Borrowing { Id = Guid.NewGuid(), Book = book, BookId = book.Id });
            }
        }

        [Fact]
        public async Task Only_approved_bookings_in_the_window_are_listed_tables_and_rooms_together()
        {
            BookTable("Table 2", Now.AddHours(2));
            BookTable("Not approved", Now, ReservationStatus.Pending);
            BookTable("Tomorrow", Now.AddDays(1));
            unitOfWork.Fake<RoomReservation>().Items.Add(new RoomReservation
            {
                Id = Guid.NewGuid(),
                Section = new Section { Id = Guid.NewGuid(), Name = "Room I" },
                User = reader,
                UserId = reader.Id,
                StartUtc = Now,
                EndUtc = Now.AddHours(1),
                Status = ReservationStatus.Approved
            });

            var bookings = await service.GetBookingsAsync(Now.Date, Now.Date.AddDays(1));

            Assert.Equal(["Room I", "Table 2"], bookings.Select(b => b.Name));
            Assert.Equal([BookingKind.Room, BookingKind.Table], bookings.Select(b => b.Kind));
        }

        [Fact]
        public async Task Only_active_subscriptions_about_to_run_out_are_listed_soonest_first()
        {
            void Subscribe(int expiresInDays, SubscriptionStatus status = SubscriptionStatus.Active) =>
                unitOfWork.Fake<Subscription>().Items.Add(new Subscription
                {
                    Id = Guid.NewGuid(),
                    User = reader,
                    UserId = reader.Id,
                    ExpiresAtUtc = Now.AddDays(expiresInDays),
                    Status = status
                });
            Subscribe(6);
            Subscribe(2);
            Subscribe(20);
            Subscribe(-1);
            Subscribe(3, SubscriptionStatus.Cancelled);

            var expiring = await service.GetExpiringSubscriptionsAsync(Now, days: 7);

            Assert.Equal([Now.AddDays(2), Now.AddDays(6)], expiring.Select(s => s.ExpiresAtUtc));
        }

        [Fact]
        public async Task Books_are_ranked_by_loans_and_the_never_lent_are_counted_oldest_first()
        {
            Lend(Shelve("Popular", 2020), 3);
            Lend(Shelve("Read once", 2021), 1);
            Shelve("Newer, untouched", 2024);
            Shelve("Older, untouched", 2019);

            var rankings = await service.GetBookRankingsAsync(top: 1);

            Assert.Equal("Popular", Assert.Single(rankings.MostBorrowed).Title);
            Assert.Equal(2, rankings.NeverBorrowedCount);
            Assert.Equal("Older, untouched", Assert.Single(rankings.NeverBorrowed).Title);
        }
    }
}
