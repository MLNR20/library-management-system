using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.AuditLogs;
using LibraryManagementSystem.Server.Dtos.Books;
using LibraryManagementSystem.Server.Dtos.Roles;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // Requests that arrive at the same moment, against a real SQL Server. Each test makes its own database and drops it.
    // See SqlServerFactAttribute for how to run these.
    public sealed class ConcurrencyTests : IAsyncLifetime
    {
        private static readonly DateTime Start = DateTime.UtcNow.Date.AddDays(7).AddHours(9);

        private readonly string databaseName = $"LmsRaces_{Guid.NewGuid():N}";
        private readonly string? server = Environment.GetEnvironmentVariable(SqlServerFactAttribute.Variable);
        private readonly RecordingAudit audit = new();

        private static IOptions<BorrowingSettings> Lending =>
            Options.Create(new BorrowingSettings { PenaltyPerDay = 1m, LoanPeriodDays = 10 });

        private static IOptions<JwtSettings> Jwt => Options.Create(new JwtSettings { RefreshTokenDays = 7 });

        // ---- Table and room reservations ----

        [SqlServerFact]
        public async Task Overlapping_requests_for_a_table_cannot_both_be_approved()
        {
            var library = await LibraryAsync();
            var first = await AddAsync(TableRequest(library.Table, library.First));
            var second = await AddAsync(TableRequest(library.Table, library.Second));
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(() => ApproveTableAsync(first, hold), () => ApproveTableAsync(second, hold));

            Assert.IsType<ReservationException>(Assert.Single(errors, error => error is not null));
            await using var db = NewContext();
            Assert.Equal(1, await db.TableReservations.CountAsync(r => r.Status == ReservationStatus.Approved));
        }

        [SqlServerFact]
        public async Task A_room_and_a_table_inside_it_cannot_both_be_approved_for_the_same_time()
        {
            var library = await LibraryAsync();
            var room = await AddAsync(RoomRequest(library.Room, library.First));
            var table = await AddAsync(TableRequest(library.Table, library.Second));
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(() => ApproveRoomAsync(room, hold), () => ApproveTableAsync(table, hold));

            Assert.IsType<ReservationException>(Assert.Single(errors, error => error is not null));
            await using var db = NewContext();
            var approved = await db.RoomReservations.CountAsync(r => r.Status == ReservationStatus.Approved)
                + await db.TableReservations.CountAsync(r => r.Status == ReservationStatus.Approved);
            Assert.Equal(1, approved);
        }

        // Whichever goes first wins, and the other is told why not: neither is silently overwritten.
        [SqlServerFact]
        public async Task A_table_approval_and_rejection_at_once_cannot_both_succeed()
        {
            var library = await LibraryAsync();
            var id = await AddAsync(TableRequest(library.Table, library.First));
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(() => ApproveTableAsync(id, hold), () => RejectTableAsync(id, hold));

            Assert.IsType<ReservationException>(Assert.Single(errors, error => error is not null));
            await using var db = NewContext();
            var expected = errors[0] is null ? ReservationStatus.Approved : ReservationStatus.Rejected;
            Assert.Equal(expected, (await db.TableReservations.SingleAsync()).Status);
            Assert.Single(audit.Actions);
        }

        [SqlServerFact]
        public async Task A_room_approval_and_cancellation_at_once_leave_it_cancelled()
        {
            var library = await LibraryAsync();
            var id = await AddAsync(RoomRequest(library.Room, library.First));
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(
                () => ApproveRoomAsync(id, hold),
                () => UsingAsync(s => Rooms(s).CancelAsync(id, library.First, isStaff: false), hold));

            // A cancellation is allowed after an approval, so it always goes through; an approval after it does not.
            Assert.Null(errors[1]);
            Assert.True(errors[0] is null or ReservationException);
            await using var db = NewContext();
            Assert.Equal(ReservationStatus.Cancelled, (await db.RoomReservations.SingleAsync()).Status);
        }

        // ---- Penalties ----

        // The approval starts after the refresh has read the loan and before it writes. SQL Server makes it wait for the
        // refresh's locks, so the refresh only gives it a moment before carrying on.
        [SqlServerFact]
        public async Task A_return_approved_while_penalties_refresh_keeps_the_frozen_penalty()
        {
            var library = await LibraryAsync();
            var loan = await OverdueLoanAsync(library.First);
            var approveMeanwhile = new StartBeforeFirstSave(
                () => UsingAsync(s => Loans(s).ApproveReturnAsync(loan, "librarian")), TimeSpan.FromSeconds(3));

            await UsingAsync(s => Loans(s).RefreshPenaltiesAsync(), approveMeanwhile);
            await approveMeanwhile.Started!;

            await using var db = NewContext();
            var saved = await db.Borrowings.SingleAsync();
            Assert.NotNull(saved.ReturnedAtUtc);
            Assert.Equal(5m, saved.PenaltyAmount);
        }

        // ---- Clocking in, refresh tokens, administrators ----

        [SqlServerFact]
        public async Task Two_clock_ins_at_once_open_one_shift()
        {
            var library = await LibraryAsync();
            await using (var setup = NewContext())
            {
                setup.Add(new TimeCard { UserId = library.First, Date = DateOnly.FromDateTime(DateTime.UtcNow) });
                await setup.SaveChangesAsync();
            }

            var hold = new HoldUntilBothAreSaving();
            Task ClockIn() => UsingAsync(
                s => ActivatorUtilities.CreateInstance<ClockService>(s, audit).ClockInAsync(library.First), hold);

            var errors = await BothAsync(ClockIn, ClockIn);

            Assert.IsType<InvalidOperationException>(Assert.Single(errors, error => error is not null));
            await using var db = NewContext();
            Assert.Equal(1, await db.Set<ClockEntry>().CountAsync(e => e.ClockOutUtc == null));
        }

        [SqlServerFact]
        public async Task A_refresh_token_shown_twice_at_once_is_accepted_once()
        {
            var library = await LibraryAsync();
            var issued = await UsingAsync(s => Sessions(s).StartAsync(library.First, null, null));
            var hold = new HoldUntilBothAreSaving();

            var both = await Task.WhenAll(
                UsingAsync(s => Sessions(s).RefreshAsync(issued.RefreshToken), hold),
                UsingAsync(s => Sessions(s).RefreshAsync(issued.RefreshToken), hold));

            var winner = Assert.Single(both, r => r.Outcome == RefreshOutcome.Rotated);
            Assert.Single(both, r => r.Outcome == RefreshOutcome.Superseded);
            var next = await UsingAsync(s => Sessions(s).RefreshAsync(winner.RefreshToken!));
            Assert.Equal(RefreshOutcome.Rotated, next.Outcome);
        }

        [SqlServerFact]
        public async Task Two_administrators_removing_each_other_at_once_leaves_one()
        {
            var library = await LibraryAsync();
            var hold = new HoldUntilBothAreSaving();
            Task Remove(string id) => UsingAsync(s => Roles(s).RemoveAsync(id, AppRoles.Administrator), hold);

            var errors = await BothAsync(() => Remove(library.First), () => Remove(library.Second));

            await AssertOneAdministratorRemainsAsync(errors);
        }

        [SqlServerFact]
        public async Task Replacing_the_roles_of_both_administrators_at_once_leaves_one()
        {
            var library = await LibraryAsync();
            var hold = new HoldUntilBothAreSaving();
            Task Clear(string id) => UsingAsync(s => Roles(s).SetRolesAsync(id, new SetUserRolesRequest([])), hold);

            var errors = await BothAsync(() => Clear(library.First), () => Clear(library.Second));

            await AssertOneAdministratorRemainsAsync(errors);
        }

        // ---- Two librarians editing one book ----

        [SqlServerFact]
        public async Task An_edit_made_from_an_out_of_date_copy_of_a_book_is_refused()
        {
            var book = await BookAsync();
            var seen = await VersionAsync(book);
            await EditAsync(book, "Dune Messiah", seen);

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => EditAsync(book, "Children of Dune", seen));

            await using var db = NewContext();
            Assert.Equal("Dune Messiah", (await db.Books.SingleAsync()).Title);
        }

        [SqlServerFact]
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
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => EditAsync(book, "Dune", seen));
            await EditAsync(book, "Dune", saved.Version);
        }

        // ---- Helpers ----

        public async Task InitializeAsync()
        {
            if (string.IsNullOrWhiteSpace(server))
            {
                return;
            }

            await using var db = NewContext();
            await db.Database.EnsureCreatedAsync();
        }

        public async Task DisposeAsync()
        {
            if (string.IsNullOrWhiteSpace(server))
            {
                return;
            }

            await using var db = NewContext();
            await db.Database.EnsureDeletedAsync();
        }

        // Retries on, as in Program.cs: a transaction the database refuses is run again. The name is always the throwaway
        // one, because DisposeAsync drops it.
        private ApplicationDbContext NewContext(params IInterceptor[] interceptors) => new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer($"{server};Database={databaseName}", sql => sql.EnableRetryOnFailure())
                .AddInterceptors(interceptors)
                .Options);

        // Each call gets its own scope, as each HTTP request does.
        private async Task<T> UsingAsync<T>(Func<IServiceProvider, Task<T>> action, params IInterceptor[] interceptors)
        {
            var collection = new ServiceCollection();
            collection.AddLogging();
            collection.AddScoped(_ => NewContext(interceptors));
            collection.AddScoped(typeof(IRepository<>), typeof(Repository<>));
            collection.AddScoped<IUnitOfWork, UnitOfWork>();
            collection.AddIdentityCore<ApplicationUser>()
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>();

            await using var services = collection.BuildServiceProvider(validateScopes: true);
            await using var scope = services.CreateAsyncScope();

            return await action(scope.ServiceProvider);
        }

        private static Task<Exception?[]> BothAsync(Func<Task> first, Func<Task> second) =>
            Task.WhenAll(Record.ExceptionAsync(first), Record.ExceptionAsync(second));

        private RoomReservationService Rooms(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<RoomReservationService>(services, audit);

        private TableReservationService Tables(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<TableReservationService>(services, audit);

        private BorrowingService Loans(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<BorrowingService>(services, audit, Lending);

        private static SessionService Sessions(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<SessionService>(services, Jwt);

        private static UserRoleService Roles(IServiceProvider services) =>
            ActivatorUtilities.CreateInstance<UserRoleService>(services);

        private Task ApproveRoomAsync(Guid id, params IInterceptor[] interceptors) =>
            UsingAsync(s => Rooms(s).ApproveAsync(id, "librarian"), interceptors);

        private Task ApproveTableAsync(Guid id, params IInterceptor[] interceptors) =>
            UsingAsync(s => Tables(s).ApproveAsync(id, "librarian"), interceptors);

        private Task RejectTableAsync(Guid id, params IInterceptor[] interceptors) =>
            UsingAsync(s => Tables(s).RejectAsync(id, "librarian", null), interceptors);

        private static TableReservation TableRequest(Guid tableId, string userId) => new()
        {
            Id = Guid.NewGuid(), TableId = tableId, UserId = userId,
            StartUtc = Start, EndUtc = Start.AddHours(2), RequestedAtUtc = DateTime.UtcNow
        };

        private static RoomReservation RoomRequest(Guid sectionId, string userId) => new()
        {
            Id = Guid.NewGuid(), SectionId = sectionId, UserId = userId,
            StartUtc = Start, EndUtc = Start.AddHours(2), RequestedAtUtc = DateTime.UtcNow
        };

        private async Task<Guid> AddAsync(ReservationBase reservation)
        {
            await using var db = NewContext();
            db.Add(reservation);
            await db.SaveChangesAsync();

            return reservation.Id;
        }

        // A reading room with a table in it, and two active administrators who double as the people booking.
        private async Task<(Guid Room, Guid Table, string First, string Second)> LibraryAsync() => await UsingAsync(async services =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();

            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground" };
            var room = new Section
            {
                Id = Guid.NewGuid(),
                Name = "Quiet room",
                Model = SectionModel.ReadingRoom,
                Floor = floor,
                Shelf = new Shelf { Id = Guid.NewGuid(), Name = "A", Floor = floor }
            };
            var table = new StudyTable { Id = Guid.NewGuid(), Name = "Table 1", Section = room };
            db.Add(table);
            await db.SaveChangesAsync();

            Assert.True((await roles.CreateAsync(new IdentityRole(AppRoles.Administrator))).Succeeded);

            async Task<string> AdministratorAsync(string name)
            {
                var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test", IsActive = true };
                Assert.True((await users.CreateAsync(user)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, AppRoles.Administrator)).Succeeded);

                return user.Id;
            }

            return (room.Id, table.Id, await AdministratorAsync("first"), await AdministratorAsync("second"));
        });

        private async Task AssertOneAdministratorRemainsAsync(Exception?[] errors)
        {
            Assert.IsType<InvalidOperationException>(Assert.Single(errors, error => error is not null));
            await using var db = NewContext();
            Assert.Equal(1, await db.UserRoles.CountAsync());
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
        private async Task<Guid> OverdueLoanAsync(string userId)
        {
            var bookId = await BookAsync();

            await using var db = NewContext();
            var now = DateTime.UtcNow;
            var book = await db.Books.SingleAsync(b => b.Id == bookId);
            var user = await db.Users.SingleAsync(u => u.Id == userId);
            var loan = Borrowing.Start(book, user, [AppRoles.Student], now.AddDays(-20), TimeSpan.FromDays(10));
            loan.Id = Guid.NewGuid();
            loan.RequestReturn(now.AddDays(-5));
            db.Add(loan);
            await db.SaveChangesAsync();

            return loan.Id;
        }

        private async Task<byte[]> VersionAsync(Guid bookId)
        {
            await using var db = NewContext();

            return (await db.Books.SingleAsync(b => b.Id == bookId)).RowVersion;
        }

        private async Task<BookDto?> EditAsync(Guid bookId, string title, byte[] version, params Guid[] authorIds)
        {
            Guid genre;
            await using (var db = NewContext())
            {
                genre = (await db.Books.SingleAsync(b => b.Id == bookId)).GenreId;
            }

            var request = new BookRequest(
                title, "9780441013593", null, 600, BookStatus.Available, new DateOnly(2024, 1, 1), genre, authorIds, [], [], version);

            return await UsingAsync(s => ActivatorUtilities.CreateInstance<BookService>(s).UpdateAsync(bookId, request));
        }

        // Holds the first two saves until both have arrived, so both sides have done their reading before either writes.
        // Later saves, such as a retry, pass straight through.
        private sealed class HoldUntilBothAreSaving : SaveChangesInterceptor
        {
            private readonly TaskCompletionSource bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private int arrived;

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                if (Interlocked.Increment(ref arrived) >= 2)
                {
                    bothArrived.TrySetResult();
                }

                await bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

                return result;
            }
        }

        // Starts something else, once, just before the first save, and waits for it no longer than the patience given.
        private sealed class StartBeforeFirstSave(Func<Task> other, TimeSpan patience) : SaveChangesInterceptor
        {
            private int saves;

            public Task? Started { get; private set; }

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                if (Interlocked.Increment(ref saves) == 1)
                {
                    // On its own, as another request would be. Started from in here it would inherit this side's retry
                    // strategy, and EF does not retry inside a retry: a deadlock would reach the test.
                    using (ExecutionContext.SuppressFlow())
                    {
                        Started = Task.Run(other, CancellationToken.None);
                    }

                    await Task.WhenAny(Started, Task.Delay(patience, cancellationToken));
                }

                return result;
            }
        }

        private sealed class RecordingAudit : IAuditService
        {
            public System.Collections.Concurrent.ConcurrentQueue<string> Actions { get; } = new();

            public Task WriteAsync(
                string action, bool success = true, string? target = null, string? details = null,
                string? userId = null, string? userName = null, CancellationToken cancellationToken = default)
            {
                Actions.Enqueue(action);

                return Task.CompletedTask;
            }

            public Task<PagedResult<AuditLogDto>> QueryAsync(AuditLogQuery query, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<IReadOnlyList<string>> GetActionsAsync(CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();
        }
    }
}
