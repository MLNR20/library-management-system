using System.Security.Claims;
using LibraryManagementSystem.Server.Controllers;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Announcements;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Authors;
using LibraryManagementSystem.Server.Services.BookReservations;
using LibraryManagementSystem.Server.Services.Books;
using LibraryManagementSystem.Server.Services.Borrowings;
using LibraryManagementSystem.Server.Services.Floors;
using LibraryManagementSystem.Server.Services.Genres;
using LibraryManagementSystem.Server.Services.Languages;
using LibraryManagementSystem.Server.Services.News;
using LibraryManagementSystem.Server.Services.Penalties;
using LibraryManagementSystem.Server.Services.Reservations;
using LibraryManagementSystem.Server.Services.Roles;
using LibraryManagementSystem.Server.Services.Rows;
using LibraryManagementSystem.Server.Services.Sections;
using LibraryManagementSystem.Server.Services.Shelves;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // The tables are searched, filtered, sorted and paged by queries that only the database can show to be runnable.
    public sealed class TablePagingDatabaseTests : ThrowawayDatabaseTests
    {
        private readonly DateTime now = DateTime.UtcNow;

        [PostgresFact]
        public async Task The_catalogue_tables_search_filter_sort_and_page()
        {
            var genre = new Genre { Id = Guid.NewGuid(), Name = "Science Fiction", DeweyNumber = "813.6" };
            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground Floor", Wings = 4 };
            var shelf = new Shelf { Id = Guid.NewGuid(), Name = "Shelf A", Floor = floor };
            var row = new Row { Id = Guid.NewGuid(), Name = "Row 1", Shelf = shelf };
            var herbert = new Author { Id = Guid.NewGuid(), Name = "Frank Herbert" };
            var gone = new Author { Id = Guid.NewGuid(), Name = "Deleted Writer", IsArchived = true };
            var english = new Language { Id = Guid.NewGuid(), Name = "English", Code = "en" };
            var dune = new Book { Id = Guid.NewGuid(), Title = "Dune", Isbn = "978-044101359X", Pages = 412, Genre = genre };
            dune.Authors.Add(herbert);
            dune.Rows.Add(row);
            var emma = new Book { Id = Guid.NewGuid(), Title = "Emma", Isbn = "9780141439587", Pages = 474, Genre = genre };
            emma.ChangeCondition(BookStatus.Lost);
            var fifth = new Section { Id = Guid.NewGuid(), Name = "Reading Room V", Floor = floor, Shelf = shelf, Model = SectionModel.ReadingRoom };
            var ninth = new Section { Id = Guid.NewGuid(), Name = "Reading Room IX", Floor = floor, Shelf = shelf, Model = SectionModel.StudyRoom };
            var wing = new Section { Id = Guid.NewGuid(), Name = "East wing", Floor = floor, Shelf = shelf, Model = SectionModel.Wing };

            await using (var db = NewContext())
            {
                db.AddRange(dune, emma, gone, english, fifth, ninth, wing);
                db.AddRange(
                    new StudyTable { Id = Guid.NewGuid(), Name = "Table 10", Seats = 2, Section = fifth },
                    new StudyTable { Id = Guid.NewGuid(), Name = "Table 2", Seats = 6, IsActive = false });
                db.AddRange(
                    new Announcement { Id = Guid.NewGuid(), Title = "Hours", Body = "<p>We close <strong>early</strong> &amp; open late</p>", CreatedAt = now },
                    new Announcement { Id = Guid.NewGuid(), Title = "Lift", Body = "<p>Out of order</p>", Floor = floor, CreatedAt = now.AddDays(-1) });
                db.Add(new NewsPost { Id = Guid.NewGuid(), Title = "New wing", Body = "<p>Opening in May</p>" });
                db.Add(new Faq { Id = Guid.NewGuid(), Question = "How many books?", Answer = "<p>Five at a time</p>", Position = 1 });
                await db.SaveChangesAsync();
            }

            await using var context = NewContext();
            var work = new UnitOfWork(context);

            var books = new BookService(work, new FakeImageStore());
            await EverySortRuns(
                ["title", "authors", "genreName", "isbn", "status", "location", "pages", "dateAcquired"],
                sort => books.GetPageAsync(new BookPageQuery { Sort = sort.Column, Desc = sort.Desc }));
            var secondPage = await books.GetPageAsync(new BookPageQuery { Page = 2, PageSize = 1 });
            Assert.Equal(2, secondPage.Total);
            Assert.Equal("Emma", Assert.Single(secondPage.Items).Title);
            // Searches reach the columns that compare without case: ISBN, genre and the place on the shelves.
            foreach (var search in new[] { "101359x", "ground floor", "shelf a", "HERBERT", "dune" })
            {
                var found = await books.GetPageAsync(new BookPageQuery { Search = search });
                Assert.Equal("Dune", Assert.Single(found.Items).Title);
            }

            Assert.Equal(2, (await books.GetPageAsync(new BookPageQuery { Search = "science" })).Total);
            Assert.Equal("Emma", Assert.Single((await books.GetPageAsync(new BookPageQuery { Status = BookStatus.Lost })).Items).Title);
            Assert.Equal("Emma", Assert.Single((await books.GetPageAsync(new BookPageQuery { Search = "lost" })).Items).Title);
            Assert.Equal(2, (await books.GetPageAsync(new BookPageQuery { GenreId = genre.Id })).Total);

            var announcements = new AnnouncementService(work);
            await EverySortRuns(
                ["title", "floor", "body", "createdAt"],
                sort => announcements.GetPageAsync(new AnnouncementPageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Equal("Hours", Assert.Single((await announcements.GetPageAsync(new AnnouncementPageQuery { Search = "EARLY" })).Items).Title);
            Assert.Equal("Hours", Assert.Single((await announcements.GetPageAsync(new AnnouncementPageQuery { Search = "& open" })).Items).Title);
            // A tag's name is not part of the message.
            Assert.Empty((await announcements.GetPageAsync(new AnnouncementPageQuery { Search = "strong" })).Items);
            Assert.Equal("Lift", Assert.Single((await announcements.GetPageAsync(new AnnouncementPageQuery { Search = "ground" })).Items).Title);
            Assert.Equal("Hours", Assert.Single((await announcements.GetPageAsync(new AnnouncementPageQuery { Floor = "library" })).Items).Title);
            Assert.Equal("Lift", Assert.Single((await announcements.GetPageAsync(new AnnouncementPageQuery { Floor = floor.Id.ToString() })).Items).Title);

            var authors = new AuthorService(work);
            await EverySortRuns(["name"], sort => authors.GetPageAsync(new PageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Equal("Frank Herbert", Assert.Single((await authors.GetPageAsync(new PageQuery())).Items).Name);

            var genres = new GenreService(work);
            await EverySortRuns(["name", "deweyNumber", "description"], sort => genres.GetPageAsync(new PageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await genres.GetPageAsync(new PageQuery { Search = "fiction" })).Items);

            var languages = new LanguageService(work);
            await EverySortRuns(["name", "code"], sort => languages.GetPageAsync(new PageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await languages.GetPageAsync(new PageQuery { Search = "ENG" })).Items);

            var floors = new FloorService(work);
            await EverySortRuns(["name", "wings"], sort => floors.GetPageAsync(new FloorPageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await floors.GetPageAsync(new FloorPageQuery { Search = "ground", Wings = 4 })).Items);
            Assert.Empty((await floors.GetPageAsync(new FloorPageQuery { Wings = 2 })).Items);

            var shelves = new ShelfService(work);
            await EverySortRuns(["name", "floorName", "rotation"], sort => shelves.GetPageAsync(new ShelfPageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await shelves.GetPageAsync(new ShelfPageQuery { Search = "ground", FloorId = floor.Id, Rotation = 90 })).Items);

            var rows = new RowService(work);
            await EverySortRuns(["name", "shelfName", "floorName"], sort => rows.GetPageAsync(new RowPageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await rows.GetPageAsync(new RowPageQuery { Search = "shelf a", FloorId = floor.Id, ShelfId = shelf.Id })).Items);

            var sections = new SectionService(work);
            await EverySortRuns(["name", "floorName", "shelfName", "model"], sort => sections.GetPageAsync(new SectionPageQuery { Sort = sort.Column, Desc = sort.Desc }));
            var rooms = await sections.GetPageAsync(new SectionPageQuery { Rooms = true });
            Assert.Equal(["Reading Room V", "Reading Room IX"], rooms.Items.Select(s => s.Name));
            Assert.Equal("East wing", Assert.Single((await sections.GetPageAsync(new SectionPageQuery { Model = SectionModel.Wing })).Items).Name);
            Assert.Equal("Reading Room IX", Assert.Single((await sections.GetPageAsync(new SectionPageQuery { Search = "glass" })).Items).Name);

            var tables = new StudyTableService(work);
            await EverySortRuns(["name", "seats", "section", "status"], sort => tables.GetPageAsync(new TablePageQuery { Sort = sort.Column, Desc = sort.Desc }, true));
            Assert.Equal(["Table 2", "Table 10"], (await tables.GetPageAsync(new TablePageQuery(), true)).Items.Select(t => t.Name));
            Assert.Equal("Table 10", Assert.Single((await tables.GetPageAsync(new TablePageQuery { Search = "room v", SectionId = fifth.Id }, true)).Items).Name);
            Assert.Equal("Table 2", Assert.Single((await tables.GetPageAsync(new TablePageQuery { Active = false }, true)).Items).Name);

            var news = new NewsService(work, new FakeImageStore());
            await EverySortRuns(["title", "body", "createdAt"], sort => news.GetPageAsync(new PageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await news.GetPageAsync(new PageQuery { Search = "may" })).Items);

            var faqs = new FaqService(work);
            await EverySortRuns(["position", "question", "answer"], sort => faqs.GetPageAsync(new PageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await faqs.GetPageAsync(new PageQuery { Search = "five at" })).Items);
        }

        [PostgresFact]
        public async Task The_people_and_lending_tables_search_filter_sort_and_page()
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var provider = scope.ServiceProvider;
            var roleManager = provider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
            var work = provider.GetRequiredService<IUnitOfWork>();
            var context = provider.GetRequiredService<ApplicationDbContext>();

            Assert.True((await roleManager.CreateAsync(new IdentityRole("Student"))).Succeeded);
            Assert.True((await roleManager.CreateAsync(new IdentityRole("Librarian"))).Succeeded);
            var zoe = new ApplicationUser { UserName = "zoe", Email = "zoe@example.test", IsActive = true };
            var adam = new ApplicationUser { UserName = "adam", Email = "adam@example.test", IsActive = false };
            Assert.True((await userManager.CreateAsync(zoe)).Succeeded);
            Assert.True((await userManager.CreateAsync(adam)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(zoe, "Student")).Succeeded);

            var genre = new Genre { Id = Guid.NewGuid(), Name = "Fiction" };
            var late = new Book { Id = Guid.NewGuid(), Title = "Dune", Isbn = "9780441013593", Pages = 100, Genre = genre };
            var returned = new Book { Id = Guid.NewGuid(), Title = "Emma", Isbn = "9780141439587", Pages = 100, Genre = genre };
            context.AddRange(late, returned);
            context.Add(new Borrowing { Id = Guid.NewGuid(), Book = late, UserId = zoe.Id, BorrowedAtUtc = now.AddDays(-20), DueAtUtc = now.AddDays(-6) });
            context.Add(new Borrowing
            {
                Id = Guid.NewGuid(), Book = returned, UserId = zoe.Id,
                BorrowedAtUtc = now.AddDays(-30), DueAtUtc = now.AddDays(-16), ReturnedAtUtc = now.AddDays(-20)
            });
            context.Add(new PenaltyFee { Id = Guid.NewGuid(), UserId = zoe.Id, Book = late, PenaltyAmount = 12.5m, DateIssuedUtc = now, Remarks = "Torn cover" });
            context.Add(new BookReservation { Id = Guid.NewGuid(), StudentId = zoe.Id, Book = returned, Status = BookReservationStatus.Cancelled, ReservedAtUtc = now });
            context.Add(new AuditLog { Id = Guid.NewGuid(), UserId = zoe.Id, Action = AuditActions.Login, TimestampUtc = now, UserAgent = "Firefox", IpAddress = "10.0.0.1" });
            context.Add(new AuditLog { Id = Guid.NewGuid(), UserId = zoe.Id, Action = AuditActions.LoginFailed, Success = false, TimestampUtc = now.AddHours(-1) });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var audit = new RecordingAudit();
            var options = Options.Create(new BorrowingSettings());

            var userRoles = new UserRoleService(userManager, roleManager, work);
            await EverySortRuns(["userName", "email", "roles", "status"], sort => userRoles.GetUserPageAsync(new UserPageQuery { Sort = sort.Column, Desc = sort.Desc }));
            var student = Assert.Single((await userRoles.GetUserPageAsync(new UserPageQuery { Role = "Student" })).Items);
            Assert.Equal(["Student"], student.Roles);
            Assert.Equal("adam", Assert.Single((await userRoles.GetUserPageAsync(new UserPageQuery { Active = false })).Items).User.UserName);
            Assert.Equal("zoe", Assert.Single((await userRoles.GetUserPageAsync(new UserPageQuery { Search = "STUD" })).Items).User.UserName);

            var roles = new RoleService(roleManager, userManager);
            await EverySortRuns(["name"], sort => roles.GetPageAsync(new PageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await roles.GetPageAsync(new PageQuery { Search = "librar" })).Items);

            var loans = new BorrowingService(work, userManager, audit, options);
            foreach (var isReturned in new[] { false, true })
            {
                await EverySortRuns(
                    ["bookTitle", "borrowedAtUtc", "dueAtUtc", "returnedAtUtc", "overdueDays", "penaltyAmount"],
                    sort => loans.GetPageAsync(zoe.Id, false, new LoanPageQuery { Returned = isReturned, Sort = sort.Column, Desc = sort.Desc }));
            }

            Assert.Equal("Dune", Assert.Single((await loans.GetPageAsync(zoe.Id, false, new LoanPageQuery { Returned = false })).Items).BookTitle);
            Assert.Equal("Dune", Assert.Single((await loans.GetPageAsync(zoe.Id, false, new LoanPageQuery { Late = true })).Items).BookTitle);
            Assert.Equal("Emma", Assert.Single((await loans.GetPageAsync(zoe.Id, false, new LoanPageQuery { Late = false })).Items).BookTitle);
            Assert.Empty((await loans.GetPageAsync(adam.Id, false, new LoanPageQuery())).Items);

            var fees = new PenaltyFeeService(work, userManager, audit);
            await EverySortRuns(
                ["userName", "bookTitle", "penaltyAmount", "status", "dateIssuedUtc", "clearedDateUtc", "remarks"],
                sort => fees.GetPageAsync(zoe.Id, true, new PenaltyFeePageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await fees.GetPageAsync(zoe.Id, false, new PenaltyFeePageQuery { Search = "torn", Status = PenaltyFeeStatus.Unpaid })).Items);
            Assert.Single((await fees.GetPageAsync(zoe.Id, false, new PenaltyFeePageQuery { Search = "unpaid" })).Items);
            Assert.Empty((await fees.GetPageAsync(adam.Id, false, new PenaltyFeePageQuery())).Items);

            var reservations = new BookReservationService(work, userManager, audit, options);
            await EverySortRuns(
                ["bookTitle", "reservedAtUtc", "status"],
                sort => reservations.GetPageAsync(zoe.Id, false, new BookReservationPageQuery { History = true, Sort = sort.Column, Desc = sort.Desc }));
            Assert.Single((await reservations.GetPageAsync(zoe.Id, false, new BookReservationPageQuery { History = true, Search = "cancel" })).Items);
            Assert.Empty((await reservations.GetPageAsync(zoe.Id, false, new BookReservationPageQuery { Status = BookReservationStatus.Returned })).Items);

            var sessions = new SessionsController(null!, audit)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, zoe.Id)], "test"))
                    }
                }
            };
            async Task<PagedResult<LoginHistoryDto>> History(LoginHistoryPageQuery query) =>
                (PagedResult<LoginHistoryDto>)((OkObjectResult)(await sessions.GetHistoryPage(work, query, default)).Result!).Value!;

            await EverySortRuns(
                ["timestampUtc", "action", "result", "device", "address", "details"],
                sort => History(new LoginHistoryPageQuery { Sort = sort.Column, Desc = sort.Desc }));
            Assert.Equal(2, (await History(new LoginHistoryPageQuery())).Total);
            Assert.Equal(AuditActions.LoginFailed, Assert.Single((await History(new LoginHistoryPageQuery { Search = "refused" })).Items).Action);
            Assert.Single((await History(new LoginHistoryPageQuery { Success = true, Search = "firefox" })).Items);
        }

        private static async Task EverySortRuns<T>(string[] columns, Func<(string Column, bool Desc), Task<PagedResult<T>>> page)
        {
            foreach (var column in columns)
            {
                await page((column, false));
                await page((column, true));
            }
        }
    }
}
