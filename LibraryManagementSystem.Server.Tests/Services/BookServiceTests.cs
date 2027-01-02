using LibraryManagementSystem.Server.Dtos.Books;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Books;
using LibraryManagementSystem.Server.Tests.Fakes;

namespace LibraryManagementSystem.Server.Tests.Services
{
    // Book create, read, update and delete through the generic repository, with no database.
    public class BookServiceTests
    {
        private readonly InMemoryUnitOfWork unitOfWork = new();
        private readonly BookService service;

        private readonly Genre fiction = new() { Id = Guid.NewGuid(), Name = "Fiction" };
        private readonly Genre poetry = new() { Id = Guid.NewGuid(), Name = "Poetry" };
        private readonly Author herbert = new() { Id = Guid.NewGuid(), Name = "Frank Herbert" };
        private readonly Author homer = new() { Id = Guid.NewGuid(), Name = "Homer" };
        private readonly Language english = new() { Id = Guid.NewGuid(), Name = "English", Code = "en" };
        private readonly Row row;

        public BookServiceTests()
        {
            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground" };
            var shelf = new Shelf { Id = Guid.NewGuid(), Name = "A", Floor = floor, FloorId = floor.Id };
            row = new Row { Id = Guid.NewGuid(), Name = "A1", Shelf = shelf, ShelfId = shelf.Id };

            unitOfWork.Fake<Genre>().Items.AddRange([fiction, poetry]);
            unitOfWork.Fake<Author>().Items.AddRange([herbert, homer]);
            unitOfWork.Fake<Language>().Items.Add(english);
            unitOfWork.Fake<Row>().Items.Add(row);
            service = new BookService(unitOfWork, images);
        }

        private readonly FakeImageStore images = new();

        private const string CoverA = "0123456789abcdef0123456789abcdef.png";
        private const string CoverB = "fedcba9876543210fedcba9876543210.jpg";

        private List<Book> SavedBooks => unitOfWork.Fake<Book>().Items;

        private BookRequest Request(
            string title = "Dune", Guid? genreId = null, Guid? authorId = null, BookStatus status = BookStatus.Available) =>
            new(title, "9780441013593", null, 600, status, new DateOnly(2024, 1, 1), genreId ?? fiction.Id,
                [authorId ?? herbert.Id], [english.Id], [row.Id]);

        // ---- Create ----

        [Fact]
        public async Task Create_saves_the_book_with_its_genre_authors_languages_and_rows()
        {
            var created = await service.CreateAsync(Request());

            var saved = Assert.Single(SavedBooks);
            Assert.NotEqual(Guid.Empty, created.Id);
            Assert.Equal(saved.Id, created.Id);
            Assert.Equal("Fiction", created.GenreName);
            Assert.Equal("Frank Herbert", Assert.Single(created.Authors).Name);
            Assert.Equal(english.Id, Assert.Single(created.Languages).Id);
            Assert.Equal(row.Id, Assert.Single(created.Rows).Id);
            Assert.Equal(1, unitOfWork.Saves);
        }

        [Fact]
        public async Task Create_with_an_unknown_author_saves_nothing()
        {
            var missing = Guid.NewGuid();

            var error = await Assert.ThrowsAsync<KeyNotFoundException>(() => service.CreateAsync(Request(authorId: missing)));

            Assert.Contains(missing.ToString(), error.Message);
            Assert.Empty(SavedBooks);
            Assert.Equal(0, unitOfWork.Saves);
        }

        [Fact]
        public async Task Create_cannot_catalogue_a_book_as_borrowed()
        {
            await Assert.ThrowsAsync<BookStateException>(() => service.CreateAsync(Request(status: BookStatus.Borrowed)));

            Assert.Empty(SavedBooks);
        }

        // ---- Read ----

        [Fact]
        public async Task GetAll_lists_books_by_title()
        {
            await service.CreateAsync(Request("The Odyssey"));
            await service.CreateAsync(Request("Dune"));

            var books = await service.GetAllAsync();

            Assert.Equal(["Dune", "The Odyssey"], books.Select(b => b.Title));
        }

        [Fact]
        public async Task GetById_returns_the_book()
        {
            var created = await service.CreateAsync(Request());

            var found = await service.GetByIdAsync(created.Id);

            Assert.Equal("Dune", found?.Title);
        }

        [Fact]
        public async Task GetById_returns_null_for_an_unknown_book()
        {
            Assert.Null(await service.GetByIdAsync(Guid.NewGuid()));
        }

        // ---- Update ----

        [Fact]
        public async Task Update_replaces_the_details_and_relations()
        {
            var created = await service.CreateAsync(Request());

            var updated = await service.UpdateAsync(created.Id, Request("The Odyssey", poetry.Id, homer.Id));

            Assert.Equal("The Odyssey", updated?.Title);
            Assert.Equal("Poetry", updated?.GenreName);
            var saved = Assert.Single(SavedBooks);
            Assert.Same(homer, Assert.Single(saved.Authors));
            Assert.Equal(2, unitOfWork.Saves);
        }

        [Fact]
        public async Task Update_of_an_unknown_book_returns_null_and_saves_nothing()
        {
            Assert.Null(await service.UpdateAsync(Guid.NewGuid(), Request()));
            Assert.Equal(0, unitOfWork.Saves);
        }

        // ---- Delete ----

        [Fact]
        public async Task Delete_removes_the_book()
        {
            var created = await service.CreateAsync(Request());

            Assert.True(await service.DeleteAsync(created.Id));

            Assert.Empty(SavedBooks);
        }

        [Fact]
        public async Task Delete_of_an_unknown_book_returns_false_and_saves_nothing()
        {
            Assert.False(await service.DeleteAsync(Guid.NewGuid()));
            Assert.Equal(0, unitOfWork.Saves);
        }

        // ---- Covers ----

        [Fact]
        public async Task A_book_without_an_uploaded_cover_has_no_cover_url()
        {
            var created = await service.CreateAsync(Request());

            Assert.Null(created.CoverUrl);
        }

        [Fact]
        public async Task Create_with_an_uploaded_cover_returns_its_url()
        {
            images.Stored.Add(CoverA);

            var created = await service.CreateAsync(Request() with { CoverFileName = CoverA, Edition = "2nd" });

            Assert.Equal($"/api/v1/news/images/{CoverA}", created.CoverUrl);
            Assert.Equal("2nd", created.Edition);
            Assert.Equal(CoverA, Assert.Single(SavedBooks).CoverFileName);
        }

        [Fact]
        public async Task Create_with_a_cover_that_was_never_uploaded_saves_nothing()
        {
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.CreateAsync(Request() with { CoverFileName = CoverA }));

            Assert.Empty(SavedBooks);
        }

        [Fact]
        public async Task Replacing_the_cover_deletes_the_old_file_and_removing_it_deletes_the_last()
        {
            images.Stored.UnionWith([CoverA, CoverB]);
            var created = await service.CreateAsync(Request() with { CoverFileName = CoverA });

            var replaced = await service.UpdateAsync(created.Id, Request() with { CoverFileName = CoverB });
            Assert.Equal($"/api/v1/news/images/{CoverB}", replaced!.CoverUrl);
            Assert.Equal([CoverA], images.Deleted);

            var removed = await service.UpdateAsync(created.Id, Request());
            Assert.Null(removed!.CoverUrl);
            Assert.Equal([CoverA, CoverB], images.Deleted);
        }

        [Fact]
        public async Task Deleting_a_book_deletes_its_cover_file()
        {
            images.Stored.Add(CoverA);
            var created = await service.CreateAsync(Request() with { CoverFileName = CoverA });

            await service.DeleteAsync(created.Id);

            Assert.Equal([CoverA], images.Deleted);
        }

        // ---- Deleting a book with history ----

        [Theory]
        [InlineData("loan")]
        [InlineData("reservation")]
        [InlineData("fee")]
        public async Task Delete_is_refused_and_keeps_the_book_when_it_has_history(string history)
        {
            var created = await service.CreateAsync(Request());
            switch (history)
            {
                case "loan":
                    unitOfWork.Fake<Borrowing>().Items.Add(new Borrowing { BookId = created.Id, ReturnedAtUtc = DateTime.UtcNow });
                    break;
                case "reservation":
                    unitOfWork.Fake<BookReservation>().Items.Add(
                        new BookReservation { BookId = created.Id, Status = BookReservationStatus.Cancelled });
                    break;
                default:
                    unitOfWork.Fake<PenaltyFee>().Items.Add(new PenaltyFee { BookId = created.Id });
                    break;
            }

            await Assert.ThrowsAsync<BookHasHistoryException>(() => service.DeleteAsync(created.Id));

            Assert.Single(SavedBooks);
        }
    }
}
