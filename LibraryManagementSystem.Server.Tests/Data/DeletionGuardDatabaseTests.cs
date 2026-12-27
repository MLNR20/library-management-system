using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Books;
using LibraryManagementSystem.Server.Dtos.Languages;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Authors;
using LibraryManagementSystem.Server.Services.Books;
using LibraryManagementSystem.Server.Services.Languages;
using LibraryManagementSystem.Server.Services.Sections;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // What may be deleted or registered, against a real PostgreSQL.
    public sealed class DeletionGuardDatabaseTests : ThrowawayDatabaseTests
    {
        private async Task<T> UsingAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();

            return await action(scope.ServiceProvider);
        }

        private static AuthorService Authors(IServiceProvider s) => ActivatorUtilities.CreateInstance<AuthorService>(s);

        private static LanguageService Languages(IServiceProvider s) => ActivatorUtilities.CreateInstance<LanguageService>(s);

        private static BookService Books(IServiceProvider s) => ActivatorUtilities.CreateInstance<BookService>(s, new FakeImageStore());

        private async Task<(Genre Genre, Author Used, Author Unused, Language Language, Guid Book)> CatalogueAsync()
        {
            await using var db = NewContext();
            var genre = new Genre { Id = Guid.NewGuid(), Name = "Fiction" };
            var used = new Author { Id = Guid.NewGuid(), Name = "Frank Herbert" };
            var unused = new Author { Id = Guid.NewGuid(), Name = "Typo" };
            var language = new Language { Id = Guid.NewGuid(), Name = "French", Code = "fr" };
            var book = new Book { Id = Guid.NewGuid(), Title = "Dune", Isbn = "9780441013593", Pages = 600, Genre = genre };
            book.Authors.Add(used);
            book.Languages.Add(language);
            db.AddRange(book, unused);
            await db.SaveChangesAsync();

            return (genre, used, unused, language, book.Id);
        }

        private static BookRequest Request(Guid genre, Guid[] authors, Guid[] languages) =>
            new("Dune Messiah", "9780441015610", null, 300, BookStatus.Available, new DateOnly(2026, 1, 1), genre,
                [.. authors], [.. languages], []);

        [PostgresFact]
        public async Task A_used_author_and_language_are_archived_and_an_unused_author_is_removed()
        {
            var c = await CatalogueAsync();

            Assert.True(await UsingAsync(s => Authors(s).DeleteAsync(c.Used.Id)));
            Assert.True(await UsingAsync(s => Authors(s).DeleteAsync(c.Unused.Id)));
            Assert.True(await UsingAsync(s => Languages(s).DeleteAsync(c.Language.Id)));

            await using var db = NewContext();
            Assert.True((await db.Authors.SingleAsync()).IsArchived);
            Assert.True((await db.Languages.SingleAsync()).IsArchived);
            var book = await db.Books.Include(b => b.Authors).Include(b => b.Languages).SingleAsync();
            Assert.Equal(c.Used.Id, Assert.Single(book.Authors).Id);
            Assert.Equal(c.Language.Id, Assert.Single(book.Languages).Id);
        }

        [PostgresFact]
        public async Task An_archived_one_stays_on_its_book_but_cannot_be_given_to_another()
        {
            var c = await CatalogueAsync();
            await UsingAsync(s => Authors(s).DeleteAsync(c.Used.Id));

            var kept = await UsingAsync(s => Books(s).UpdateAsync(c.Book, Request(c.Genre.Id, [c.Used.Id], [c.Language.Id])));
            Assert.True(Assert.Single(kept!.Authors).IsArchived);

            await Assert.ThrowsAsync<KeyNotFoundException>(
                () => UsingAsync(s => Books(s).CreateAsync(Request(c.Genre.Id, [c.Used.Id], []))));
        }

        [PostgresFact]
        public async Task Adding_an_archived_language_again_brings_it_back()
        {
            var c = await CatalogueAsync();
            await UsingAsync(s => Languages(s).DeleteAsync(c.Language.Id));

            var restored = await UsingAsync(s => Languages(s).CreateAsync(new LanguageRequest("french", "fr")));

            Assert.Equal(c.Language.Id, restored.Id);
            Assert.False(restored.IsArchived);
        }

        [PostgresFact]
        public async Task A_reading_room_is_deleted_only_once_it_has_no_tables()
        {
            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground" };
            var shelf = new Shelf { Id = Guid.NewGuid(), Name = "A", Floor = floor };
            var room = new Section { Id = Guid.NewGuid(), Name = "Quiet room", Floor = floor, Shelf = shelf, Model = SectionModel.ReadingRoom };
            var table = new StudyTable { Id = Guid.NewGuid(), Name = "Table 1", Seats = 4, Section = room };
            await using (var db = NewContext())
            {
                db.Add(table);
                await db.SaveChangesAsync();
            }

            Task<bool> DeleteRoom() => UsingAsync(s => ActivatorUtilities.CreateInstance<SectionService>(s).DeleteAsync(room.Id));
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(DeleteRoom);
            Assert.Contains("has tables", refused.Message);

            await using (var db = NewContext())
            {
                Assert.Equal(room.Id, (await db.Set<StudyTable>().SingleAsync()).SectionId);
                db.Remove(await db.Set<StudyTable>().SingleAsync());
                await db.SaveChangesAsync();
            }

            Assert.True(await DeleteRoom());
        }

        [Theory]
        [InlineData(true, true, false, true)]   // active here and in Firebase: refused by the check
        [InlineData(true, false, false, false)] // here only, or disabled in Firebase
        [InlineData(false, true, false, false)] // deactivated here
        [InlineData(true, true, true, false)]   // Firebase cannot be asked
        public async Task An_email_is_refused_only_when_it_is_active_in_both_places(
            bool activeHere, bool activeInFirebase, bool firebaseFails, bool refused)
        {
            // A theory has no skip of its own here; CI always sets the variable.
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable)))
            {
                return;
            }

            const string email = "grace@example.test";
            await UsingAsync(async s => (await s.GetRequiredService<UserManager<ApplicationUser>>()
                .CreateAsync(new ApplicationUser { UserName = "grace", Email = email, IsActive = activeHere })).Succeeded);

            var problem = await UsingAsync(s => new RegistrationEmailCheck(
                s.GetRequiredService<UserManager<ApplicationUser>>(),
                new StubFirebaseUsers(firebaseFails, activeInFirebase ? [email] : []),
                NullLogger<RegistrationEmailCheck>.Instance).ProblemAsync(email.ToUpperInvariant()));

            Assert.Equal(refused ? RegistrationEmailCheck.Message : null, problem);
        }

        [PostgresFact]
        public async Task An_email_only_Firebase_knows_can_register()
        {
            var problem = await UsingAsync(s => new RegistrationEmailCheck(
                s.GetRequiredService<UserManager<ApplicationUser>>(),
                new StubFirebaseUsers(false, "new@example.test"),
                NullLogger<RegistrationEmailCheck>.Instance).ProblemAsync("new@example.test"));

            Assert.Null(problem);
        }
    }
}
