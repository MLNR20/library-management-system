using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Settings;

namespace LibraryManagementSystem.Server.Tests.Models
{
    // What a new room request is checked against before it is filed: its times, the student's other requests and what is
    // already approved.
    public class RoomReservationFilingTests
    {
        private static readonly DateTime Now = new(2026, 11, 9, 9, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime Start = Now.AddDays(1);

        private static Section Room(SectionModel model = SectionModel.ReadingRoom) =>
            new() { Id = Guid.NewGuid(), Name = "Quiet room", Model = model };

        private static ApplicationUser Student(bool active = true) => new() { Id = "student-1", UserName = "reader", IsActive = active };

        private static RoomReservation Request(
            DateTime? start = null, TimeSpan? length = null, string? note = null, Section? room = null,
            ApplicationUser? user = null, string role = AppRoles.Student)
        {
            var from = start ?? Start;

            return RoomReservation.Request(
                room ?? Room(), user ?? Student(), [role], from, from + (length ?? TimeSpan.FromHours(2)), note, Now);
        }

        // A two-hour reservation that already exists, startHour hours after Start.
        private static RoomReservation Existing(int startHour, ReservationStatus status) => new()
        {
            Id = Guid.NewGuid(),
            SectionId = Guid.NewGuid(),
            StartUtc = Start.AddHours(startHour),
            EndUtc = Start.AddHours(startHour + 2),
            Status = status
        };

        private static TableReservation ExistingTable(int startHour, ReservationStatus status) => new()
        {
            Id = Guid.NewGuid(),
            TableId = Guid.NewGuid(),
            StartUtc = Start.AddHours(startHour),
            EndUtc = Start.AddHours(startHour + 2),
            Status = status
        };

        private static ReservationException Refused(Action action) => Assert.Throws<ReservationException>(action);

        // ---- Times ----

        [Theory]
        [InlineData(30)]
        [InlineData(240)]
        public void The_shortest_and_longest_lengths_are_allowed(int minutes)
        {
            Assert.Null(Record.Exception(() => Request(length: TimeSpan.FromMinutes(minutes))));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(29)]
        [InlineData(241)]
        public void A_length_outside_thirty_minutes_to_four_hours_is_invalid(int minutes)
        {
            var exception = Refused(() => Request(length: TimeSpan.FromMinutes(minutes)));

            Assert.Equal(ReservationError.Invalid, exception.Error);
        }

        [Fact]
        public void A_start_exactly_thirty_days_ahead_is_allowed()
        {
            Assert.Null(Record.Exception(() => Request(start: Now.AddDays(30))));
        }

        [Fact]
        public void A_start_more_than_thirty_days_ahead_is_invalid()
        {
            var exception = Refused(() => Request(start: Now.AddDays(30).AddMinutes(1)));

            Assert.Equal(ReservationError.Invalid, exception.Error);
            Assert.Contains("30 days", exception.Message);
        }

        [Fact]
        public void Table_reservations_follow_the_same_time_limits()
        {
            var table = new StudyTable { Id = Guid.NewGuid(), Name = "Table 1", Seats = 4, IsActive = true };

            Refused(() => TableReservation.Request(
                table, Student(), [AppRoles.Student], Start, Start.AddMinutes(29), null, Now));
            Refused(() => TableReservation.Request(
                table, Student(), [AppRoles.Student], Now.AddDays(31), Now.AddDays(31).AddHours(1), null, Now));
        }

        // ---- What kind of refusal ----

        [Fact]
        public void A_start_in_the_past_or_a_section_that_cannot_be_reserved_is_invalid()
        {
            Assert.Equal(ReservationError.Invalid, Refused(() => Request(start: Now.AddMinutes(-1))).Error);
            Assert.Equal(ReservationError.Invalid, Refused(() => Request(room: Room(SectionModel.Wing))).Error);
        }

        [Fact]
        public void An_inactive_account_or_a_staff_role_is_not_allowed()
        {
            Assert.Equal(ReservationError.NotAllowed, Refused(() => Request(user: Student(active: false))).Error);
            Assert.Equal(ReservationError.NotAllowed, Refused(() => Request(role: AppRoles.Librarian)).Error);
        }

        // ---- Repeats ----

        [Theory]
        [InlineData("Exam prep", "Exam prep", true)]
        [InlineData("Exam prep", "  Exam prep ", true)]
        [InlineData(null, "   ", true)]
        [InlineData("Exam prep", "Debate club", false)]
        [InlineData("Exam prep", null, false)]
        public void A_repeat_must_carry_the_same_note(string? filed, string? repeated, bool same)
        {
            var reservation = Request(note: filed);

            Assert.Equal(same, reservation.IsSameRequestAs(reservation.SectionId, reservation.StartUtc, reservation.EndUtc, repeated));
        }

        // ---- The student's own reservations ----

        [Fact]
        public void A_free_room_and_a_student_with_nothing_booked_pass()
        {
            Assert.Null(Record.Exception(() => Request().EnsureCanBeFiled([], [], [])));
        }

        [Theory]
        [InlineData(ReservationStatus.Pending)]
        [InlineData(ReservationStatus.Approved)]
        public void A_student_cannot_ask_for_a_second_room_at_the_same_time(ReservationStatus status)
        {
            var exception = Refused(() => Request().EnsureCanBeFiled([Existing(1, status)], [], []));

            Assert.Equal(ReservationError.Conflict, exception.Error);
            Assert.StartsWith("You already have", exception.Message);
        }

        [Theory]
        [InlineData(ReservationStatus.Rejected)]
        [InlineData(ReservationStatus.Cancelled)]
        public void A_rejected_or_cancelled_reservation_does_not_get_in_the_way(ReservationStatus status)
        {
            Assert.Null(Record.Exception(() => Request().EnsureCanBeFiled([Existing(0, status)], [], [])));
        }

        [Fact]
        public void A_student_can_ask_for_the_time_right_after_their_own_reservation()
        {
            Assert.Null(Record.Exception(() => Request().EnsureCanBeFiled([Existing(-2, ReservationStatus.Approved)], [], [])));
        }

        [Fact]
        public void A_third_request_may_wait_but_not_a_fourth()
        {
            RoomReservation[] two = [Existing(3, ReservationStatus.Pending), Existing(6, ReservationStatus.Pending)];
            RoomReservation[] three = [.. two, Existing(9, ReservationStatus.Pending)];

            Assert.Null(Record.Exception(() => Request().EnsureCanBeFiled(two, [], [])));
            var exception = Refused(() => Request().EnsureCanBeFiled(three, [], []));
            Assert.Contains("at most 3", exception.Message);
        }

        [Fact]
        public void Only_waiting_requests_count_towards_the_limit()
        {
            RoomReservation[] own =
            [
                Existing(3, ReservationStatus.Pending),
                Existing(6, ReservationStatus.Pending),
                Existing(9, ReservationStatus.Approved),
                Existing(12, ReservationStatus.Rejected),
                Existing(15, ReservationStatus.Cancelled)
            ];

            Assert.Null(Record.Exception(() => Request().EnsureCanBeFiled(own, [], [])));
        }

        // ---- What is already approved ----

        [Fact]
        public void A_room_that_is_already_reserved_for_part_of_the_time_cannot_be_asked_for()
        {
            var exception = Refused(() => Request().EnsureCanBeFiled([], [Existing(1, ReservationStatus.Approved)], []));

            Assert.Equal(ReservationError.Conflict, exception.Error);
            Assert.Contains("already reserved", exception.Message);
        }

        [Fact]
        public void A_room_with_a_reserved_table_cannot_be_asked_for()
        {
            var exception = Refused(() => Request().EnsureCanBeFiled([], [], [ExistingTable(1, ReservationStatus.Approved)]));

            Assert.Contains("A table in", exception.Message);
        }

        [Fact]
        public void Waiting_requests_of_others_and_back_to_back_approvals_leave_the_room_open()
        {
            Assert.Null(Record.Exception(() => Request().EnsureCanBeFiled(
                [],
                [Existing(0, ReservationStatus.Pending), Existing(2, ReservationStatus.Approved)],
                [ExistingTable(0, ReservationStatus.Pending), ExistingTable(-2, ReservationStatus.Approved)])));
        }
    }
}
