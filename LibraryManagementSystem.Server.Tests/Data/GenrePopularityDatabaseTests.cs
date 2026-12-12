using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Genres;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // The grouping has to be one PostgreSQL can run, which the in-memory repository cannot show.
    public sealed class GenrePopularityDatabaseTests : ThrowawayDatabaseTests
    {
        [PostgresFact]
        public async Task Borrows_are_counted_per_genre_by_the_database()
        {
            var now = DateTime.UtcNow;
            var reader = new ApplicationUser { UserName = "reader", Email = "reader@example.test", IsActive = true };
            var fiction = new Genre { Id = Guid.NewGuid(), Name = "Fiction" };
            var poetry = new Genre { Id = Guid.NewGuid(), Name = "Poetry" };
            var unread = new Genre { Id = Guid.NewGuid(), Name = "Drama" };
            var dune = NewBook("Dune", "9780441013593", fiction);
            var odes = NewBook("Odes", "9780140424201", poetry);

            await using (var db = NewContext())
            {
                db.AddRange(reader, unread, dune, odes);
                // One open loan a book at most, so the earlier ones are returned.
                db.AddRange(
                    Loan(dune, reader, now.AddDays(-30), returnedAtUtc: now.AddDays(-20)),
                    Loan(dune, reader, now.AddDays(-10), returnedAtUtc: null),
                    Loan(odes, reader, now.AddDays(-5), returnedAtUtc: null));
                await db.SaveChangesAsync();
            }

            await using var context = NewContext();
            var ranked = await new GenrePopularityService(new UnitOfWork(context)).GetAsync();

            Assert.Equal(["Fiction", "Poetry"], ranked.Select(g => g.GenreName));
            Assert.Equal([2, 1], ranked.Select(g => g.BorrowCount));
        }

        private static Book NewBook(string title, string isbn, Genre genre) =>
            new() { Id = Guid.NewGuid(), Title = title, Isbn = isbn, Pages = 100, Genre = genre };

        private static Borrowing Loan(Book book, ApplicationUser user, DateTime borrowedAtUtc, DateTime? returnedAtUtc) => new()
        {
            Id = Guid.NewGuid(),
            Book = book,
            User = user,
            UserId = user.Id,
            BorrowedAtUtc = borrowedAtUtc,
            DueAtUtc = borrowedAtUtc.AddDays(14),
            ReturnedAtUtc = returnedAtUtc
        };
    }
}
