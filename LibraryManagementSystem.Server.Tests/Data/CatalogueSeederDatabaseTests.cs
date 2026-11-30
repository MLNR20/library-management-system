using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // The whole seeder against a real PostgreSQL: it saves in several steps, and each step reads what the last one wrote.
    public sealed class CatalogueSeederDatabaseTests : ThrowawayDatabaseTests
    {
        private static readonly int AllBooks = CatalogueSeeder.Catalogue.Count + CatalogueSeeder.ExpansionCatalogue.Count;

        [PostgresFact]
        public async Task Seeding_fills_an_empty_library_and_seeding_again_adds_nothing()
        {
            await using var services = NewServices();
            await AddStudentAsync(services);

            await CatalogueSeeder.SeedAsync(services);
            var first = await CountAsync();
            await CatalogueSeeder.SeedAsync(services);

            Assert.Equal(first, await CountAsync());
            Assert.Equal(AllBooks, first.Books);
            Assert.Equal(CatalogueSeeder.GenreNames.Count, first.Genres);
            Assert.Equal(3, first.Floors);
            Assert.Equal(0, first.BooksWithoutAShelf);
            Assert.True(first.Sections > 0 && first.StudyTables > 0 && first.Announcements > 0);
            Assert.True(first.TableReservations > 0 && first.RoomReservations > 0);
        }

        [PostgresFact]
        public async Task Seeding_tops_up_a_library_that_already_has_some_of_it()
        {
            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground Floor" };
            var shelf = new Shelf { Id = Guid.NewGuid(), Name = "Poetry corner", FloorId = floor.Id };
            var table = new StudyTable { Id = Guid.NewGuid(), Name = "Window table", Seats = 2 };

            await using (var db = NewContext())
            {
                db.AddRange(floor, shelf, table);
                await db.SaveChangesAsync();
            }

            await using var services = NewServices();
            await CatalogueSeeder.SeedAsync(services);

            await using var saved = NewContext();
            Assert.Equal([floor.Id], await saved.Floors.Select(f => f.Id).ToListAsync());
            Assert.True(await saved.Shelves.AnyAsync(s => s.Id == shelf.Id && s.Name == "Poetry corner"));
            // The library's own table is moved into a reading room rather than replaced.
            Assert.NotNull((await saved.StudyTables.SingleAsync(t => t.Id == table.Id)).SectionId);
            Assert.Equal(AllBooks, await saved.Books.CountAsync());
            // With nobody to book for, there are no sample reservations.
            Assert.False(await saved.TableReservations.AnyAsync());
        }

        private static async Task AddStudentAsync(IServiceProvider services)
        {
            await using var scope = services.CreateAsyncScope();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var student = new ApplicationUser { UserName = "sample.student", Email = "sample.student@example.test" };

            Assert.True((await roles.CreateAsync(new IdentityRole(AppRoles.Borrowers[0]))).Succeeded);
            Assert.True((await users.CreateAsync(student)).Succeeded);
            Assert.True((await users.AddToRoleAsync(student, AppRoles.Borrowers[0])).Succeeded);
        }

        // Read through a fresh context, so only what reached the database counts.
        private async Task<Counts> CountAsync()
        {
            await using var db = NewContext();

            return new Counts(
                await db.Floors.CountAsync(),
                await db.Shelves.CountAsync(),
                await db.Rows.CountAsync(),
                await db.Sections.CountAsync(),
                await db.StudyTables.CountAsync(),
                await db.Genres.CountAsync(),
                await db.Authors.CountAsync(),
                await db.Languages.CountAsync(),
                await db.Books.CountAsync(),
                await db.Books.CountAsync(b => !b.Rows.Any()),
                await db.Announcements.CountAsync(),
                await db.TableReservations.CountAsync(),
                await db.RoomReservations.CountAsync());
        }

        private sealed record Counts(
            int Floors, int Shelves, int Rows, int Sections, int StudyTables, int Genres, int Authors, int Languages,
            int Books, int BooksWithoutAShelf, int Announcements, int TableReservations, int RoomReservations);
    }
}
