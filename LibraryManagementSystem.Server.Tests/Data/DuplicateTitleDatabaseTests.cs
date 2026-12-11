using LibraryManagementSystem.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // A library can own two copies of a title. Each is its own book, with the same ISBN, and each lends on its own.
    public sealed class DuplicateTitleDatabaseTests : ThrowawayDatabaseTests
    {
        [PostgresFact]
        public async Task Two_books_with_the_same_title_and_isbn_can_both_be_saved_and_stay_available()
        {
            var genre = new Genre { Id = Guid.NewGuid(), Name = "Fantasy" };

            await using (var db = NewContext())
            {
                db.AddRange(
                    new Book { Id = Guid.NewGuid(), Title = "The Lord of the Rings", Isbn = "9780261103252", Pages = 1178, Genre = genre },
                    new Book { Id = Guid.NewGuid(), Title = "The Lord of the Rings", Isbn = "9780261103252", Pages = 1178, Genre = genre });
                await db.SaveChangesAsync();
            }

            await using var context = NewContext();
            var copies = await context.Books.Where(b => b.Isbn == "9780261103252").ToListAsync();

            Assert.Equal(2, copies.Count);
            Assert.All(copies, book => Assert.Equal(BookStatus.Available, book.Status));
        }
    }
}
