using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Genres;
using LibraryManagementSystem.Server.Tests.Fakes;

namespace LibraryManagementSystem.Server.Tests.Services
{
    // How genres are ranked by borrows, with no database (GenrePopularityDatabaseTests runs the query on a real one).
    public class GenrePopularityServiceTests
    {
        private readonly InMemoryUnitOfWork unitOfWork = new();
        private readonly GenrePopularityService service;

        public GenrePopularityServiceTests() => service = new GenrePopularityService(unitOfWork);

        private static Book BookIn(Genre genre) => new() { Id = Guid.NewGuid(), Title = "A book", Genre = genre, GenreId = genre.Id };

        private void Lend(Book book, int times, DateTime? returnedAtUtc = null)
        {
            for (var i = 0; i < times; i++)
            {
                unitOfWork.Fake<Borrowing>().Items.Add(
                    new Borrowing { Id = Guid.NewGuid(), Book = book, BookId = book.Id, ReturnedAtUtc = returnedAtUtc });
            }
        }

        private static Genre Named(string name) => new() { Id = Guid.NewGuid(), Name = name };

        [Fact]
        public async Task Genres_are_ranked_by_how_often_their_books_were_borrowed()
        {
            var fiction = Named("Fiction");
            var poetry = Named("Poetry");
            Lend(BookIn(poetry), 1);
            // Two books of one genre add up.
            Lend(BookIn(fiction), 2);
            Lend(BookIn(fiction), 1);

            var ranked = await service.GetAsync();

            Assert.Equal(["Fiction", "Poetry"], ranked.Select(g => g.GenreName));
            Assert.Equal([3, 1], ranked.Select(g => g.BorrowCount));
            Assert.Equal(fiction.Id, ranked[0].GenreId);
        }

        [Fact]
        public async Task Returned_loans_still_count()
        {
            var book = BookIn(Named("History"));
            Lend(book, 2, returnedAtUtc: new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc));
            Lend(book, 1);

            Assert.Equal(3, Assert.Single(await service.GetAsync()).BorrowCount);
        }

        [Fact]
        public async Task Equal_counts_are_listed_by_name()
        {
            Lend(BookIn(Named("Science")), 1);
            Lend(BookIn(Named("Biography")), 1);

            Assert.Equal(["Biography", "Science"], (await service.GetAsync()).Select(g => g.GenreName));
        }

        [Fact]
        public async Task A_period_counts_only_the_loans_opened_in_it()
        {
            var since = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
            var book = BookIn(Named("Fiction"));
            // These two carry no date, so they are from long before.
            Lend(book, 2);
            unitOfWork.Fake<Borrowing>().Items.Add(
                new Borrowing { Id = Guid.NewGuid(), Book = book, BookId = book.Id, BorrowedAtUtc = since.AddDays(1) });

            Assert.Equal(1, Assert.Single(await service.GetAsync(since)).BorrowCount);
        }

        [Fact]
        public async Task With_no_loans_there_is_nothing_to_rank()
        {
            Assert.Empty(await service.GetAsync());
        }
    }
}
