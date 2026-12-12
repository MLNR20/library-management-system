using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // IUnitOfWork's two kinds of transaction. These need a real PostgreSQL, because committing, rolling back and refusing
    // a transaction are the database's work; a stand-in would only test itself.
    public sealed class UnitOfWorkTransactionTests : ThrowawayDatabaseTests
    {
        [PostgresFact]
        public async Task A_transaction_keeps_everything_saved_inside_it()
        {
            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);

            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await unitOfWork.Genres.AddAsync(NewGenre("Fiction"), token);
                await unitOfWork.SaveChangesAsync(token);
                await unitOfWork.Genres.AddAsync(NewGenre("Poetry"), token);
                await unitOfWork.SaveChangesAsync(token);
            });

            Assert.Equal(["Fiction", "Poetry"], await SavedGenresAsync());
        }

        [PostgresFact]
        public async Task A_transaction_that_throws_keeps_nothing_even_after_saving()
        {
            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);

            await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await unitOfWork.Genres.AddAsync(NewGenre("Fiction"), token);
                await unitOfWork.SaveChangesAsync(token);
                throw new InvalidOperationException("Stop here.");
            }));

            Assert.Empty(await SavedGenresAsync());
        }

        [PostgresFact]
        public async Task A_serializable_action_that_throws_keeps_nothing_even_after_saving()
        {
            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);

            await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteSerializableAsync(async token =>
            {
                await unitOfWork.Genres.AddAsync(NewGenre("Fiction"), token);
                await unitOfWork.SaveChangesAsync(token);
                throw new InvalidOperationException("Stop here.");
            }));

            Assert.Empty(await SavedGenresAsync());
        }

        [PostgresFact]
        public async Task A_serializable_action_starts_with_nothing_tracked()
        {
            await using var db = NewContext();
            IUnitOfWork unitOfWork = new UnitOfWork(db);
            // Staged but never saved, before the action.
            await unitOfWork.Genres.AddAsync(NewGenre("Stray"));

            await unitOfWork.ExecuteSerializableAsync(async token =>
            {
                await unitOfWork.Genres.AddAsync(NewGenre("Fiction"), token);
                await unitOfWork.SaveChangesAsync(token);
            });

            Assert.Equal(["Fiction"], await SavedGenresAsync());
        }

        // "Add a genre only if there is none", twice at once: both find none, so the database has to refuse one of them.
        [PostgresFact]
        public async Task A_refused_serializable_action_runs_again_and_sees_what_the_winner_saved()
        {
            var hold = new HoldUntilBothAreSaving();
            var attempts = 0;

            async Task AddIfThereIsNoneAsync(string name)
            {
                await using var db = NewContext(hold);
                IUnitOfWork unitOfWork = new UnitOfWork(db);

                await unitOfWork.ExecuteSerializableAsync(async token =>
                {
                    Interlocked.Increment(ref attempts);
                    if (!await unitOfWork.Genres.AnyAsync(_ => true, token))
                    {
                        await unitOfWork.Genres.AddAsync(NewGenre(name), token);
                        await unitOfWork.SaveChangesAsync(token);
                    }
                });
            }

            await Task.WhenAll(AddIfThereIsNoneAsync("Fiction"), AddIfThereIsNoneAsync("Poetry"));

            Assert.Single(await SavedGenresAsync());
            Assert.True(attempts >= 3, $"Expected one of the two to run again, but there were {attempts} attempts.");
        }

        private static Genre NewGenre(string name) => new() { Id = Guid.NewGuid(), Name = name };

        // Read through a fresh context, so only what reached the database counts.
        private async Task<List<string>> SavedGenresAsync()
        {
            await using var db = NewContext();

            return await db.Genres.OrderBy(g => g.Name).Select(g => g.Name).ToListAsync();
        }
    }
}
