using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.BookReservations;
using LibraryManagementSystem.Server.Dtos.Borrowings;
using LibraryManagementSystem.Server.Dtos.Penalties;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.BookReservations;
using LibraryManagementSystem.Server.Services.Books;
using LibraryManagementSystem.Server.Services.Borrowings;
using LibraryManagementSystem.Server.Services.Penalties;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // Closing a lost or damaged loan, the fee it leaves and what that fee blocks, against a real PostgreSQL.
    public sealed class PenaltyFeeDatabaseTests : ThrowawayDatabaseTests
    {
        private readonly RecordingAudit audit = new();

        private static IOptions<BorrowingSettings> Lending =>
            Options.Create(new BorrowingSettings { PenaltyPerDay = 1m, LoanPeriodDays = 10 });

        private async Task<T> UsingAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();

            return await action(scope.ServiceProvider);
        }

        private BorrowingService Loans(IServiceProvider s) => ActivatorUtilities.CreateInstance<BorrowingService>(s, audit, Lending);

        private BookReservationService Reservations(IServiceProvider s) =>
            ActivatorUtilities.CreateInstance<BookReservationService>(s, audit, Lending);

        private PenaltyFeeService Fees(IServiceProvider s) => ActivatorUtilities.CreateInstance<PenaltyFeeService>(s, audit);

        private Task<string> UserAsync(string name, string role) => UsingAsync(async s =>
        {
            var roles = s.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roles.RoleExistsAsync(role))
            {
                Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
            }

            var users = s.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test", IsActive = true };
            user.StartSubscription(DateTime.UtcNow);
            Assert.True((await users.CreateAsync(user)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);

            return user.Id;
        });

        private async Task<Guid> BookAsync(string title = "Dune")
        {
            await using var db = NewContext();
            var genre = await db.Genres.FirstOrDefaultAsync() ?? new Genre { Id = Guid.NewGuid(), Name = "Fiction" };
            var book = new Book { Id = Guid.NewGuid(), Title = title, Isbn = "9780441013593", Pages = 600, Genre = genre };
            db.Add(book);
            await db.SaveChangesAsync();

            return book.Id;
        }

        private async Task SetStatusAsync(Guid bookId, BookStatus status)
        {
            await using var db = NewContext();
            var book = await db.Books.SingleAsync(b => b.Id == bookId);
            book.ChangeCondition(status, hasOpenLoanOrReservation: true);
            await db.SaveChangesAsync();
        }

        // Reserved and collected, then made overdue by moving its dates back.
        private async Task<(Guid Loan, Guid Reservation)> OverdueLoanAsync(string userId, Guid bookId, int daysLate)
        {
            var reservation = await UsingAsync(s => Reservations(s).ReserveAsync(userId, new BookReservationRequest(bookId)));
            var collected = await UsingAsync(s => Reservations(s).CollectAsync(reservation.Id, userId, isStaff: false));
            var loanId = collected!.Value.Borrowing.Id;

            await using var db = NewContext();
            var loan = await db.Borrowings.SingleAsync(b => b.Id == loanId);
            loan.BorrowedAtUtc = DateTime.UtcNow.AddDays(-30);
            loan.DueAtUtc = DateTime.UtcNow.AddDays(-daysLate).AddHours(1);
            await db.SaveChangesAsync();

            return (loanId, reservation.Id);
        }

        [PostgresFact]
        public async Task Charging_a_damaged_loan_closes_it_and_the_overdue_penalty_stops_growing()
        {
            var student = await UserAsync("first", AppRoles.Student);
            var book = await BookAsync();
            var (loan, reservation) = await OverdueLoanAsync(student, book, daysLate: 5);
            await SetStatusAsync(book, BookStatus.Damaged);

            var closed = await UsingAsync(s => Loans(s).CloseForReimbursementAsync(loan, new ChargeLoanRequest(20m, "Water damage")));

            Assert.Equal(BorrowingStatus.ForReimbursement, closed!.Status);
            Assert.NotNull(closed.ReturnedAtUtc);
            Assert.Equal(5m, closed.PenaltyAmount);
            Assert.Empty(await UsingAsync(s => Loans(s).RefreshPenaltiesAsync()));

            await using var db = NewContext();
            Assert.Equal(BookReservationStatus.ForReimbursement, (await db.BookReservations.SingleAsync(r => r.Id == reservation)).Status);
            Assert.Equal(BookStatus.Damaged, (await db.Books.SingleAsync()).Status);
            var fee = await db.PenaltyFees.SingleAsync();
            Assert.Equal((25m, PenaltyFeeStatus.Unpaid, "Water damage"), (fee.PenaltyAmount, fee.Status, fee.Remarks));
            Assert.Equal(student, fee.UserId);
        }

        [PostgresFact]
        public async Task A_lost_book_that_comes_back_is_returned_with_the_late_penalty_and_no_fee()
        {
            var student = await UserAsync("first", AppRoles.Student);
            var book = await BookAsync();
            var (loan, reservation) = await OverdueLoanAsync(student, book, daysLate: 3);
            await SetStatusAsync(book, BookStatus.Lost);

            var closed = await UsingAsync(s => Loans(s).ReturnFoundAsync(loan, "libby"));

            Assert.Equal(BorrowingStatus.Returned, closed!.Status);
            Assert.Equal(3m, closed.PenaltyAmount);
            await using var db = NewContext();
            Assert.Equal(BookStatus.Available, (await db.Books.SingleAsync()).Status);
            Assert.Equal(BookReservationStatus.Returned, (await db.BookReservations.SingleAsync(r => r.Id == reservation)).Status);
            Assert.Empty(await db.PenaltyFees.ToListAsync());
            Assert.Contains(AuditActions.BookFound, audit.Actions);
            await UsingAsync(s => Reservations(s).ReserveAsync(student, new BookReservationRequest(book)));
            await Assert.ThrowsAsync<BorrowingException>(() => UsingAsync(s => Loans(s).ReturnFoundAsync(loan, "libby")));
        }

        [PostgresFact]
        public async Task A_book_that_is_not_lost_or_damaged_cannot_be_marked_as_found()
        {
            var student = await UserAsync("first", AppRoles.Student);
            var (loan, _) = await OverdueLoanAsync(student, await BookAsync(), daysLate: 1);

            await Assert.ThrowsAsync<BorrowingException>(() => UsingAsync(s => Loans(s).ReturnFoundAsync(loan, "libby")));
        }

        [PostgresFact]
        public async Task A_loan_of_a_book_that_is_not_lost_or_damaged_cannot_be_charged()
        {
            var student = await UserAsync("first", AppRoles.Student);
            var (loan, _) = await OverdueLoanAsync(student, await BookAsync(), daysLate: 1);

            await Assert.ThrowsAsync<BorrowingException>(
                () => UsingAsync(s => Loans(s).CloseForReimbursementAsync(loan, new ChargeLoanRequest(20m, null))));
        }

        [PostgresFact]
        public async Task An_unpaid_fee_blocks_reserving_collecting_and_borrowing_until_it_is_resolved()
        {
            var student = await UserAsync("first", AppRoles.Student);
            var librarian = await UserAsync("libby", AppRoles.Librarian);
            var lost = await BookAsync("Lost one");
            var held = await BookAsync("Held one");
            var wanted = await BookAsync("Wanted one");
            var (loan, _) = await OverdueLoanAsync(student, lost, daysLate: 2);
            var hold = await UsingAsync(s => Reservations(s).ReserveAsync(student, new BookReservationRequest(held)));
            await SetStatusAsync(lost, BookStatus.Lost);
            await UsingAsync(s => Loans(s).CloseForReimbursementAsync(loan, new ChargeLoanRequest(10m, null)));

            await Assert.ThrowsAsync<OutstandingPenaltyException>(
                () => UsingAsync(s => Reservations(s).ReserveAsync(student, new BookReservationRequest(wanted))));
            await Assert.ThrowsAsync<OutstandingPenaltyException>(
                () => UsingAsync(s => Reservations(s).CollectAsync(hold.Id, student, isStaff: false)));
            await Assert.ThrowsAsync<OutstandingPenaltyException>(
                () => UsingAsync(s => Loans(s).BorrowAsync(student, new BorrowRequest(wanted, null))));

            var fee = Assert.Single(await UsingAsync(s => Fees(s).GetAsync(student, isStaff: false)));
            var cleared = await UsingAsync(s => Fees(s).ResolveAsync(fee.Id, librarian, "Paid at the desk"));

            Assert.Equal((PenaltyFeeStatus.Cleared, "libby", "Paid at the desk"), (cleared!.Status, cleared.ClearedByName, cleared.Remarks));
            Assert.NotNull(cleared.ClearedDateUtc);
            Assert.NotNull(await UsingAsync(s => Reservations(s).CollectAsync(hold.Id, student, isStaff: false)));
            await UsingAsync(s => Reservations(s).ReserveAsync(student, new BookReservationRequest(wanted)));
            await Assert.ThrowsAsync<BorrowingException>(() => UsingAsync(s => Fees(s).ResolveAsync(fee.Id, librarian, null)));
            // A cleared fee is locked.
            await Assert.ThrowsAsync<BorrowingException>(
                () => UsingAsync(s => Fees(s).UpdateAsync(fee.Id, new UpdatePenaltyFeeRequest(1m, "changed"))));
            await Assert.ThrowsAsync<BorrowingException>(() => UsingAsync(s => Fees(s).DeleteAsync(fee.Id)));
            var untouched = Assert.Single(await UsingAsync(s => Fees(s).GetAsync(student, isStaff: false)));
            Assert.Equal((fee.PenaltyAmount, "Paid at the desk"), (untouched.PenaltyAmount, untouched.Remarks));
        }

        [PostgresFact]
        public async Task Staff_can_create_edit_and_delete_a_fee_and_readers_see_only_their_own()
        {
            var first = await UserAsync("first", AppRoles.Student);
            var second = await UserAsync("second", AppRoles.Visitor);
            var librarian = await UserAsync("libby", AppRoles.Librarian);
            var book = await BookAsync();

            var fee = await UsingAsync(s => Fees(s).CreateAsync(new CreatePenaltyFeeRequest(first, book, 7.5m, "Torn page")));
            await UsingAsync(s => Fees(s).CreateAsync(new CreatePenaltyFeeRequest(second, book, 3m, null)));
            await Assert.ThrowsAsync<BorrowingException>(
                () => UsingAsync(s => Fees(s).CreateAsync(new CreatePenaltyFeeRequest(librarian, book, 1m, null))));

            Assert.Equal(first, Assert.Single(await UsingAsync(s => Fees(s).GetAsync(first, isStaff: false))).UserId);
            Assert.Equal(2, (await UsingAsync(s => Fees(s).GetAsync(librarian, isStaff: true))).Count);
            Assert.Equal(["first", "second"], (await UsingAsync(s => Fees(s).GetBorrowersAsync())).Select(b => b.UserName));

            var edited = await UsingAsync(s => Fees(s).UpdateAsync(fee.Id, new UpdatePenaltyFeeRequest(9m, "Two torn pages")));
            Assert.Equal((9m, "Two torn pages"), (edited!.PenaltyAmount, edited.Remarks));

            Assert.True(await UsingAsync(s => Fees(s).DeleteAsync(fee.Id)));
            Assert.False(await UsingAsync(s => Fees(s).DeleteAsync(fee.Id)));
            await UsingAsync(s => Reservations(s).ReserveAsync(first, new BookReservationRequest(book)));
        }

        [PostgresFact]
        public async Task A_book_with_history_is_refused_before_the_database_has_to()
        {
            var student = await UserAsync("first", AppRoles.Student);
            var book = await BookAsync();
            var reservation = await UsingAsync(s => Reservations(s).ReserveAsync(student, new BookReservationRequest(book)));
            await UsingAsync(s => Reservations(s).CancelAsync(reservation.Id, student, isStaff: false));

            await Assert.ThrowsAsync<BookHasHistoryException>(
                () => UsingAsync(s => ActivatorUtilities.CreateInstance<BookService>(s, new FakeImageStore()).DeleteAsync(book)));
        }
    }
}
