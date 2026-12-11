using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.BookReservations;
using LibraryManagementSystem.Server.Dtos.Books;
using LibraryManagementSystem.Server.Dtos.Borrowings;
using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Dtos.Roles;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.BookReservations;
using LibraryManagementSystem.Server.Services.Books;
using LibraryManagementSystem.Server.Services.Borrowings;
using LibraryManagementSystem.Server.Services.Clock;
using LibraryManagementSystem.Server.Services.Reservations;
using LibraryManagementSystem.Server.Services.Roles;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // Rules that span more than one row, and the requests that could break them by arriving at the same moment, against a
    // real PostgreSQL. See PostgresFactAttribute for how to run these.
    public sealed class ConcurrencyAndStateTests : ThrowawayDatabaseTests
    {
        private static readonly DateTime Start = DateTime.UtcNow.Date.AddDays(7).AddHours(9);

        private readonly RecordingAudit audit = new();

        private static IOptions<BorrowingSettings> Lending =>
            Options.Create(new BorrowingSettings { PenaltyPerDay = 1m, LoanPeriodDays = 10 });

        private static IOptions<JwtSettings> Jwt => Options.Create(new JwtSettings { RefreshTokenDays = 7 });

        // ---- A book that is out or held ----

        [PostgresFact]
        public async Task A_lost_book_that_is_still_reserved_cannot_be_made_available_until_the_reservation_is_cancelled()
        {
            var (first, _) = await TwoUsersAsync(AppRoles.Student);
            var book = await BookAsync();
            var reservation = await UsingAsync(s => Reservations(s).ReserveAsync(first, new BookReservationRequest(book)));
            await SetStatusAsync(book, BookStatus.Lost);

            await Assert.ThrowsAsync<BookStateException>(() => SetStatusAsync(book, BookStatus.Available));
            // Another route to Available is no way round it.
            await SetStatusAsync(book, BookStatus.Damaged);
            await Assert.ThrowsAsync<BookStateException>(() => SetStatusAsync(book, BookStatus.Available));

            await UsingAsync(s => Reservations(s).CancelAsync(reservation.Id, first, isStaff: false));
            await SetStatusAsync(book, BookStatus.Available);

            Assert.Equal(BookStatus.Available, await BookStatusAsync(book));
        }

        [PostgresFact]
        public async Task A_lost_book_that_is_still_on_loan_cannot_be_made_available_until_it_is_returned()
        {
            var (first, _) = await TwoUsersAsync(AppRoles.Student);
            var book = await BookAsync();
            var loan = await UsingAsync(s => Loans(s).BorrowAsync(first, new BorrowRequest(book, null)));
            await SetStatusAsync(book, BookStatus.Lost);

            await Assert.ThrowsAsync<BookStateException>(() => SetStatusAsync(book, BookStatus.Available));
            Assert.Equal(BookStatus.Lost, await BookStatusAsync(book));

            await UsingAsync(s => Loans(s).ApproveReturnAsync(loan.Id, "librarian"));
            await SetStatusAsync(book, BookStatus.Available);

            Assert.Equal(BookStatus.Available, await BookStatusAsync(book));
        }

        // ---- Two librarians editing one book ----

        [PostgresFact]
        public async Task An_edit_made_from_an_out_of_date_copy_of_a_book_is_refused()
        {
            var book = await BookAsync();
            var seen = await VersionAsync(book);
            await EditAsync(book, "Dune Messiah", seen);

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => EditAsync(book, "Children of Dune", seen));

            await using var db = NewContext();
            Assert.Equal("Dune Messiah", (await db.Books.SingleAsync()).Title);
        }

        // Authors live in a join table, so without touching the book's own row its version would stay put.
        [PostgresFact]
        public async Task Changing_only_a_books_authors_also_moves_its_version_on()
        {
            var book = await BookAsync();
            var author = new Author { Id = Guid.NewGuid(), Name = "Frank Herbert" };
            await using (var db = NewContext())
            {
                db.Add(author);
                await db.SaveChangesAsync();
            }

            var seen = await VersionAsync(book);

            var saved = await EditAsync(book, "Dune", seen, author.Id);

            Assert.NotEqual(seen, saved!.Version);
            Assert.Equal(await VersionAsync(book), saved.Version);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => EditAsync(book, "Dune", seen));
            // The version the update answered with is good for the next one.
            await EditAsync(book, "Dune", saved.Version);
        }

        // ---- The penalty frozen at return ----

        [PostgresFact]
        public async Task A_penalty_refresh_does_not_overwrite_a_return_approved_while_it_ran()
        {
            var loan = await OverdueLoanAsync();
            var approveMeanwhile = new RunBeforeFirstSave(
                () => UsingAsync(s => Loans(s).ApproveReturnAsync(loan, "librarian")));

            var changed = await UsingAsync(s => Loans(s).RefreshPenaltiesAsync(), approveMeanwhile);

            Assert.Empty(changed);
            await AssertReturnedWithPenaltyAsync(loan, 5m);
        }

        [PostgresFact]
        public async Task A_return_approved_while_the_penalty_was_refreshed_keeps_the_frozen_penalty()
        {
            var loan = await OverdueLoanAsync();
            var refreshMeanwhile = new RunBeforeFirstSave(() => UsingAsync(s => Loans(s).RefreshPenaltiesAsync()));

            await UsingAsync(s => Loans(s).ApproveReturnAsync(loan, "librarian"), refreshMeanwhile);

            await AssertReturnedWithPenaltyAsync(loan, 5m);
            Assert.Equal([AuditActions.BookReturned], audit.Actions);
        }

        // ---- Clocking in ----

        [PostgresFact]
        public async Task Two_clock_ins_at_once_open_one_shift()
        {
            var (first, _) = await TwoUsersAsync(AppRoles.Librarian);
            await AddTodaysCardAsync(first);
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(() => ClockInAsync(first, hold), () => ClockInAsync(first, hold));

            Assert.IsType<InvalidOperationException>(Assert.Single(errors, error => error is not null));
            await using var db = NewContext();
            Assert.Equal(1, await db.Set<ClockEntry>().CountAsync(e => e.ClockOutUtc == null));
        }

        [PostgresFact]
        public async Task Two_people_clocking_in_at_once_both_get_in()
        {
            var (first, second) = await TwoUsersAsync(AppRoles.Librarian);
            await AddTodaysCardAsync(first);
            await AddTodaysCardAsync(second);
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(() => ClockInAsync(first, hold), () => ClockInAsync(second, hold));

            Assert.All(errors, Assert.Null);
        }

        // ---- Refresh tokens ----

        [PostgresFact]
        public async Task A_refresh_token_shown_twice_at_once_is_accepted_once()
        {
            var (first, _) = await TwoUsersAsync(AppRoles.Student);
            var issued = await UsingAsync(s => Sessions(s).StartAsync(first, null, null));
            var hold = new HoldUntilBothAreSaving();

            var both = await Task.WhenAll(
                UsingAsync(s => Sessions(s).RefreshAsync(issued.RefreshToken), hold),
                UsingAsync(s => Sessions(s).RefreshAsync(issued.RefreshToken), hold));

            var winner = Assert.Single(both, r => r.Outcome == RefreshOutcome.Rotated);
            Assert.Single(both, r => r.Outcome == RefreshOutcome.Superseded);
            // The token that was handed out works, so the session carries on.
            var next = await UsingAsync(s => Sessions(s).RefreshAsync(winner.RefreshToken!));
            Assert.Equal(RefreshOutcome.Rotated, next.Outcome);
        }

        // ---- The last administrator ----

        [PostgresFact]
        public async Task Two_administrators_removing_each_other_at_once_leaves_one()
        {
            var (first, second) = await TwoUsersAsync(AppRoles.Administrator);
            var hold = new HoldUntilBothAreSaving();
            Task Remove(string id) => UsingAsync(s => Roles(s).RemoveAsync(id, AppRoles.Administrator), hold);

            var errors = await BothAsync(() => Remove(first), () => Remove(second));

            await AssertOneAdministratorRemainsAsync(errors);
        }

        [PostgresFact]
        public async Task Replacing_the_roles_of_both_administrators_at_once_leaves_one()
        {
            var (first, second) = await TwoUsersAsync(AppRoles.Administrator);
            var hold = new HoldUntilBothAreSaving();
            Task Clear(string id) => UsingAsync(s => Roles(s).SetRolesAsync(id, new SetUserRolesRequest([])), hold);

            var errors = await BothAsync(() => Clear(first), () => Clear(second));

            await AssertOneAdministratorRemainsAsync(errors);
        }

        // ---- Moving a table ----

        [PostgresFact]
        public async Task A_booked_table_cannot_move_into_a_room_reserved_for_that_time()
        {
            var library = await RoomAndTableAsync(tableHour: 0);
            await ApproveRoomAsync(library.RoomReservation);
            await ApproveTableAsync(library.TableReservation);

            await Assert.ThrowsAsync<StudyTableException>(() => MoveAsync(library.Table, library.Room));

            Assert.Null(await SectionOfAsync(library.Table));
        }

        [PostgresFact]
        public async Task A_booked_table_can_move_into_a_room_reserved_for_another_time()
        {
            var library = await RoomAndTableAsync(tableHour: 1);
            await ApproveRoomAsync(library.RoomReservation);
            await ApproveTableAsync(library.TableReservation);

            await MoveAsync(library.Table, library.Room);

            Assert.Equal(library.Room, await SectionOfAsync(library.Table));
        }

        [PostgresFact]
        public async Task A_move_and_an_approval_at_once_cannot_double_book_the_table()
        {
            var library = await RoomAndTableAsync(tableHour: 0);
            await ApproveRoomAsync(library.RoomReservation);
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(
                () => MoveAsync(library.Table, library.Room, hold),
                () => ApproveTableAsync(library.TableReservation, hold));

            Assert.Single(errors, error => error is not null);
            await using var db = NewContext();
            var moved = await SectionOfAsync(library.Table) == library.Room;
            var approved = (await db.TableReservations.SingleAsync()).Status == ReservationStatus.Approved;
            Assert.True(moved ^ approved);
        }

        // ---- Helpers ----

        private BookReservationService Reservations(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<BookReservationService>(services, audit, Lending);

        private BorrowingService Loans(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<BorrowingService>(services, audit, Lending);

        private static SessionService Sessions(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<SessionService>(services, Jwt);

        private static UserRoleService Roles(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<UserRoleService>(services);

        // Each call gets its own scope, as each HTTP request does.
        private async Task<T> UsingAsync<T>(Func<IServiceProvider, Task<T>> action, params IInterceptor[] interceptors)
        {
            await using var services = NewServices(interceptors);
            await using var scope = services.CreateAsyncScope();

            return await action(scope.ServiceProvider);
        }

        private Task ClockInAsync(string userId, params IInterceptor[] interceptors) => UsingAsync(
            s => ActivatorUtilities.CreateInstance<ClockService>(s, audit).ClockInAsync(userId), interceptors);

        private Task ApproveRoomAsync(Guid id) => UsingAsync(
            s => ActivatorUtilities.CreateInstance<RoomReservationService>(s, audit).ApproveAsync(id, "librarian"));

        private Task ApproveTableAsync(Guid id, params IInterceptor[] interceptors) => UsingAsync(
            s => ActivatorUtilities.CreateInstance<TableReservationService>(s, audit).ApproveAsync(id, "librarian"), interceptors);

        private Task MoveAsync(Guid table, Guid room, params IInterceptor[] interceptors) => UsingAsync(
            s => ActivatorUtilities.CreateInstance<StudyTableService>(s)
                .UpdateAsync(table, new StudyTableRequest("Table 1", 4, true, room)),
            interceptors);

        private static Task<Exception?[]> BothAsync(Func<Task> first, Func<Task> second) =>
            Task.WhenAll(Record.ExceptionAsync(first), Record.ExceptionAsync(second));

        // Saves the book as the edit form does, with a new status.
        private async Task SetStatusAsync(Guid bookId, BookStatus status)
        {
            Guid genre;
            await using (var db = NewContext())
            {
                genre = (await db.Books.SingleAsync(b => b.Id == bookId)).GenreId;
            }

            var request = new BookRequest("Dune", "9780441013593", null, 600, status, new DateOnly(2024, 1, 1), genre, [], [], []);
            await UsingAsync(s => ActivatorUtilities.CreateInstance<BookService>(s, new FakeImageStore()).UpdateAsync(bookId, request));
        }

        private async Task<uint> VersionAsync(Guid bookId)
        {
            await using var db = NewContext();

            return (await db.Books.SingleAsync(b => b.Id == bookId)).RowVersion;
        }

        private async Task<BookDto?> EditAsync(Guid bookId, string title, uint version, params Guid[] authorIds)
        {
            Guid genre;
            await using (var db = NewContext())
            {
                genre = (await db.Books.SingleAsync(b => b.Id == bookId)).GenreId;
            }

            var request = new BookRequest(
                title, "9780441013593", null, 600, BookStatus.Available, new DateOnly(2024, 1, 1), genre, authorIds, [], [], version);

            return await UsingAsync(s => ActivatorUtilities.CreateInstance<BookService>(s, new FakeImageStore()).UpdateAsync(bookId, request));
        }

        private async Task<BookStatus> BookStatusAsync(Guid bookId)
        {
            await using var db = NewContext();

            return (await db.Books.SingleAsync(b => b.Id == bookId)).Status;
        }

        private async Task<Guid> BookAsync()
        {
            await using var db = NewContext();
            var book = new Book
            {
                Id = Guid.NewGuid(),
                Title = "Dune",
                Isbn = "9780441013593",
                Pages = 600,
                Genre = new Genre { Id = Guid.NewGuid(), Name = "Fiction" }
            };
            db.Add(book);
            await db.SaveChangesAsync();

            return book.Id;
        }

        // Due ten days ago and handed back five days ago, still waiting for a librarian: the penalty is for five days.
        private async Task<Guid> OverdueLoanAsync()
        {
            var (first, _) = await TwoUsersAsync(AppRoles.Student);
            var bookId = await BookAsync();

            await using var db = NewContext();
            var now = DateTime.UtcNow;
            var book = await db.Books.SingleAsync(b => b.Id == bookId);
            var user = await db.Users.SingleAsync(u => u.Id == first);
            var loan = Borrowing.Start(book, user, [AppRoles.Student], now.AddDays(-20), TimeSpan.FromDays(10));
            loan.Id = Guid.NewGuid();
            loan.RequestReturn(now.AddDays(-5));
            db.Add(loan);
            await db.SaveChangesAsync();

            return loan.Id;
        }

        private async Task AssertReturnedWithPenaltyAsync(Guid loanId, decimal penalty)
        {
            await using var db = NewContext();
            var loan = await db.Borrowings.SingleAsync(b => b.Id == loanId);
            Assert.NotNull(loan.ReturnedAtUtc);
            Assert.Equal(penalty, loan.PenaltyAmount);
        }

        private async Task AddTodaysCardAsync(string userId)
        {
            await using var db = NewContext();
            db.Add(new TimeCard { UserId = userId, Date = DateOnly.FromDateTime(DateTime.UtcNow) });
            await db.SaveChangesAsync();
        }

        private async Task AssertOneAdministratorRemainsAsync(Exception?[] errors)
        {
            Assert.IsType<InvalidOperationException>(Assert.Single(errors, error => error is not null));
            await using var db = NewContext();
            Assert.Equal(1, await db.UserRoles.CountAsync());
        }

        // A reading room asked for during the first hour, and a table outside it asked for tableHour hours later.
        private async Task<(Guid Room, Guid Table, Guid RoomReservation, Guid TableReservation)> RoomAndTableAsync(int tableHour)
        {
            var (first, second) = await TwoUsersAsync(AppRoles.Student);
            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground" };
            var room = new Section
            {
                Id = Guid.NewGuid(),
                Name = "Quiet room",
                Model = SectionModel.ReadingRoom,
                Floor = floor,
                Shelf = new Shelf { Id = Guid.NewGuid(), Name = "A", Floor = floor }
            };
            var table = new StudyTable { Id = Guid.NewGuid(), Name = "Table 1", Seats = 4, IsActive = true };
            var roomRequest = new RoomReservation
            {
                Id = Guid.NewGuid(), SectionId = room.Id, UserId = first, StartUtc = Start, EndUtc = Start.AddHours(1)
            };
            var tableRequest = new TableReservation
            {
                Id = Guid.NewGuid(), TableId = table.Id, UserId = second,
                StartUtc = Start.AddHours(tableHour), EndUtc = Start.AddHours(tableHour + 1)
            };

            await using var db = NewContext();
            db.AddRange(room, table, roomRequest, tableRequest);
            await db.SaveChangesAsync();

            return (room.Id, table.Id, roomRequest.Id, tableRequest.Id);
        }

        private async Task<Guid?> SectionOfAsync(Guid tableId)
        {
            await using var db = NewContext();

            return (await db.Set<StudyTable>().SingleAsync(t => t.Id == tableId)).SectionId;
        }

        private Task<(string, string)> TwoUsersAsync(string role) => UsingAsync(async services =>
        {
            var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);

            async Task<string> AddAsync(string name)
            {
                var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test", IsActive = true };
                user.StartSubscription(DateTime.UtcNow);
                Assert.True((await users.CreateAsync(user)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);

                return user.Id;
            }

            return (await AddAsync("first"), await AddAsync("second"));
        });
    }
}
