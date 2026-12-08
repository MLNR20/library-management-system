using System.Text.Json;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Tests.Data
{
    public class UtcTimesModelTests
    {
        [Fact]
        public void Every_stored_time_is_read_back_as_utc()
        {
            // The model is built without connecting to anything.
            using var db = new ApplicationDbContext(
                new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=unused").Options);

            var times = db.Model.GetEntityTypes()
                .SelectMany(type => type.GetProperties())
                .Where(property => (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(DateTime))
                .ToList();

            Assert.NotEmpty(times);
            Assert.All(times, property => Assert.IsType<UtcDateTimeConverter>(property.GetValueConverter()));
        }
    }

    public sealed class UtcTimesDatabaseTests : ThrowawayDatabaseTests
    {
        [SqlServerFact]
        public async Task Times_from_the_database_go_out_marked_as_utc()
        {
            var borrowedAt = new DateTime(2026, 6, 15, 6, 30, 0, DateTimeKind.Utc);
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
                    BorrowedAtUtc = borrowedAt,
                    DueAtUtc = borrowedAt.AddDays(14),
                    ReturnedAtUtc = borrowedAt.AddDays(1)
                });
                await db.SaveChangesAsync();
            }

            await using var context = NewContext();
            var loan = await context.Borrowings.AsNoTracking().SingleAsync();

            Assert.Equal(borrowedAt, loan.BorrowedAtUtc);
            Assert.Equal("\"2026-06-15T06:30:00Z\"", JsonSerializer.Serialize(loan.BorrowedAtUtc));
            Assert.Equal(DateTimeKind.Utc, loan.ReturnedAtUtc!.Value.Kind);
        }
    }
}
