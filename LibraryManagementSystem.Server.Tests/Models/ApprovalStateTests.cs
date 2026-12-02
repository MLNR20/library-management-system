using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Settings;

namespace LibraryManagementSystem.Server.Tests.Models
{
    // A request can wait for days, so what it was filed against is checked again when a librarian approves it.
    public class ApprovalStateTests
    {
        private static readonly DateTime Now = new(2026, 11, 9, 9, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime Start = Now.AddDays(1);

        private readonly ApplicationUser student = new() { Id = "student-1", UserName = "reader", IsActive = true };
        private readonly StudyTable table = new() { Id = Guid.NewGuid(), Name = "Table 1", Seats = 4, IsActive = true };
        private readonly Section room = new() { Id = Guid.NewGuid(), Name = "Quiet room", Model = SectionModel.ReadingRoom };

        private TableReservation TableRequest() =>
            TableReservation.Request(table, student, [AppRoles.Student], Start, Start.AddHours(1), null, Now);

        [Fact]
        public void A_table_taken_out_of_service_cannot_be_approved()
        {
            var reservation = TableRequest();
            table.IsActive = false;

            var exception = Assert.Throws<ReservationException>(() => reservation.Approve("librarian", Now, []));

            Assert.Contains("out of service", exception.Message);
            Assert.Equal(ReservationStatus.Pending, reservation.Status);
        }

        [Fact]
        public void A_table_cannot_be_approved_for_an_account_that_was_deactivated()
        {
            var reservation = TableRequest();
            student.IsActive = false;

            var exception = Assert.Throws<ReservationException>(() => reservation.Approve("librarian", Now, []));

            Assert.Contains("no longer active", exception.Message);
            Assert.Equal(ReservationStatus.Pending, reservation.Status);
        }

        [Fact]
        public void A_room_cannot_be_approved_for_an_account_that_was_deactivated()
        {
            var reservation = RoomReservation.Request(
                room, student, [AppRoles.Student], Start, Start.AddHours(1), null, Now);
            student.IsActive = false;

            Assert.Throws<ReservationException>(() => reservation.Approve("librarian", Now, [], []));
            Assert.Equal(ReservationStatus.Pending, reservation.Status);
        }

        [Fact]
        public void A_deactivated_accounts_request_can_still_be_rejected()
        {
            var reservation = TableRequest();
            student.IsActive = false;

            reservation.Reject("librarian", Now, null);

            Assert.Equal(ReservationStatus.Rejected, reservation.Status);
        }

        [Theory]
        [InlineData(BookStatus.Lost)]
        [InlineData(BookStatus.Damaged)]
        public void A_lost_or_damaged_book_that_is_still_out_or_held_cannot_be_made_available(BookStatus status)
        {
            var book = new Book { Title = "Dune" };
            book.ChangeCondition(status);

            Assert.Throws<BookStateException>(() => book.ChangeCondition(BookStatus.Available, hasOpenLoanOrReservation: true));
            Assert.Equal(status, book.Status);

            book.ChangeCondition(BookStatus.Available, hasOpenLoanOrReservation: false);
            Assert.Equal(BookStatus.Available, book.Status);
        }
    }
}
