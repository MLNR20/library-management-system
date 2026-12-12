using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // The generic Repository<T> against a real PostgreSQL: what it reads, and what reaches the database when saved.
    // InMemoryRepository imitates it in the service tests, so these are what keep that imitation honest.
    public sealed class RepositoryTests : ThrowawayDatabaseTests
    {
        [PostgresFact]
        public async Task Added_entities_reach_the_database_only_when_the_unit_of_work_saves()
        {
            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);

            await unitOfWork.Genres.AddAsync(NewGenre("Fiction"));
            await unitOfWork.Genres.AddRangeAsync([NewGenre("Poetry"), NewGenre("Drama")]);

            Assert.Empty(await SavedGenresAsync());
            Assert.Equal(3, await unitOfWork.SaveChangesAsync());
            Assert.Equal(["Drama", "Fiction", "Poetry"], await SavedGenresAsync());
        }

        [PostgresFact]
        public async Task The_read_methods_find_what_was_saved()
        {
            var fiction = NewGenre("Fiction");
            await SaveAsync(fiction, NewGenre("Poetry"));

            await using var db = NewContext();
            IRepository<Genre> genres = new Repository<Genre>(db);

            Assert.Equal("Fiction", (await genres.GetByIdAsync(fiction.Id))?.Name);
            Assert.Null(await genres.GetByIdAsync(Guid.NewGuid()));
            Assert.Equal(2, (await genres.GetAllAsync()).Count);
            // Not StartsWith: genre names ignore case, and PostgreSQL has no LIKE for such a column.
            Assert.Equal("Poetry", Assert.Single(await genres.FindAsync(g => g.Id != fiction.Id)).Name);
            Assert.Equal(fiction.Id, (await genres.FirstOrDefaultAsync(g => g.Name == "Fiction"))?.Id);
            Assert.True(await genres.AnyAsync(g => g.Name == "Poetry"));
            Assert.False(await genres.AnyAsync(g => g.Name == "Drama"));
            Assert.Equal(2, await genres.CountAsync());
            Assert.Equal(1, await genres.CountAsync(g => g.Name == "Poetry"));
        }

        [PostgresFact]
        public async Task A_change_to_a_queried_entity_is_saved_only_when_the_query_tracks()
        {
            await SaveAsync(NewGenre("Fiction"));

            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);

            (await unitOfWork.Genres.Query().SingleAsync()).Name = "Ignored";
            await unitOfWork.SaveChangesAsync();
            Assert.Equal(["Fiction"], await SavedGenresAsync());

            (await unitOfWork.Genres.Query(asNoTracking: false).SingleAsync()).Name = "Novels";
            await unitOfWork.SaveChangesAsync();
            Assert.Equal(["Novels"], await SavedGenresAsync());
        }

        [PostgresFact]
        public async Task Update_saves_an_entity_that_was_loaded_somewhere_else()
        {
            var genre = NewGenre("Fiction");
            await SaveAsync(genre);

            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);
            unitOfWork.Genres.Update(new Genre { Id = genre.Id, Name = "Novels" });
            await unitOfWork.SaveChangesAsync();

            Assert.Equal(["Novels"], await SavedGenresAsync());
        }

        [PostgresFact]
        public async Task Remove_and_remove_range_delete_when_saved()
        {
            await SaveAsync(NewGenre("Drama"), NewGenre("Fiction"), NewGenre("Poetry"));

            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);
            var drama = await unitOfWork.Genres.FirstOrDefaultAsync(g => g.Name == "Drama");

            unitOfWork.Genres.Remove(drama!);
            await unitOfWork.SaveChangesAsync();
            Assert.Equal(["Fiction", "Poetry"], await SavedGenresAsync());

            unitOfWork.Genres.RemoveRange(await unitOfWork.Genres.Query(asNoTracking: false).ToListAsync());
            await unitOfWork.SaveChangesAsync();
            Assert.Empty(await SavedGenresAsync());
        }

        [PostgresFact]
        public async Task The_unit_of_work_hands_out_one_repository_for_each_entity_type()
        {
            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);

            Assert.Same(unitOfWork.Genres, unitOfWork.Repository<Genre>());
            Assert.Same(unitOfWork.Repository<Faq>(), unitOfWork.Repository<Faq>());
        }

        private static Genre NewGenre(string name) => new() { Id = Guid.NewGuid(), Name = name };

        private async Task SaveAsync(params Genre[] genres)
        {
            await using var db = NewContext();
            db.Genres.AddRange(genres);
            await db.SaveChangesAsync();
        }

        // Read through a fresh context, so only what reached the database counts.
        private async Task<List<string>> SavedGenresAsync()
        {
            await using var db = NewContext();

            return await db.Genres.OrderBy(g => g.Name).Select(g => g.Name).ToListAsync();
        }
    }
}
