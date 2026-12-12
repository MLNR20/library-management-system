using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Reservations;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // Filing room requests through the service, against a real PostgreSQL: the queries behind the rules, retries, and
    // requests sent at the same moment. See PostgresFactAttribute for how to run these.
    public sealed class RoomReservationRequestTests : ThrowawayDatabaseTests
    {
        private static readonly DateTime Start = DateTime.UtcNow.Date.AddDays(7).AddHours(9);

        private readonly RecordingAudit audit = new();

        [PostgresFact]
        public async Task A_request_is_saved_waiting_with_its_times_cut_to_whole_minutes()
        {
            var library = await SeedAsync();
            var request = new RoomReservationRequest(
                library.Room, Start.AddSeconds(42), Start.AddHours(1).AddSeconds(59), "  Debate club ");

            var filed = await FileAsync(library.Student, request);

            await using var db = NewContext();
            var saved = await db.RoomReservations.SingleAsync();
            Assert.Equal(filed.Id, saved.Id);
            Assert.Equal(ReservationStatus.Pending, saved.Status);
            Assert.Equal(Start, saved.StartUtc);
            Assert.Equal(Start.AddHours(1), saved.EndUtc);
            Assert.Equal("Debate club", saved.Note);
            Assert.Equal([AuditActions.RoomRequested], audit.Actions);
        }

        // PostgreSQL keeps microseconds and .NET a tenth of that, which used to make the retry look like a new request.
        [PostgresFact]
        public async Task A_retry_with_fractions_of_a_second_returns_the_first_reservation()
        {
            var library = await SeedAsync();
            var request = Slot(library.Room, 0) with { StartUtc = Start.AddTicks(1_234_567) };

            var first = await FileAsync(library.Student, request, "key-1");
            var retry = await FileAsync(library.Student, request, "key-1");

            Assert.Equal(first.Id, retry.Id);
            Assert.Equal(1, await CountAsync());
            Assert.Single(audit.Actions);
        }

        [PostgresFact]
        public async Task A_key_used_again_with_another_note_is_refused()
        {
            var library = await SeedAsync();
            await FileAsync(library.Student, Slot(library.Room, 0), "key-1");

            var exception = await Assert.ThrowsAsync<ReservationException>(
                () => FileAsync(library.Student, Slot(library.Room, 0) with { Note = "Something else" }, "key-1"));

            Assert.Contains("Idempotency-Key", exception.Message);
            Assert.Equal(1, await CountAsync());
        }

        [PostgresFact]
        public async Task A_room_already_reserved_for_that_time_is_refused()
        {
            var library = await SeedAsync();
            await AddAsync(new RoomReservation { SectionId = library.Room }, library.OtherStudent, 0, ReservationStatus.Approved);

            var exception = await Assert.ThrowsAsync<ReservationException>(
                () => FileAsync(library.Student, Slot(library.Room, 0)));

            Assert.Contains("already reserved", exception.Message);
            Assert.Empty(audit.Actions);
        }

        [PostgresFact]
        public async Task A_room_with_a_reserved_table_is_refused_but_another_room_is_not()
        {
            var library = await SeedAsync();
            await AddAsync(new TableReservation { TableId = library.Table }, library.OtherStudent, 0, ReservationStatus.Approved);

            var exception = await Assert.ThrowsAsync<ReservationException>(
                () => FileAsync(library.Student, Slot(library.Room, 0)));
            await FileAsync(library.Student, Slot(library.OtherRoom, 0));

            Assert.Contains("A table in", exception.Message);
            Assert.Equal(1, await CountAsync());
        }

        [PostgresFact]
        public async Task A_student_cannot_ask_for_two_rooms_at_the_same_time()
        {
            var library = await SeedAsync();
            await FileAsync(library.Student, Slot(library.Room, 0));

            var exception = await Assert.ThrowsAsync<ReservationException>(
                () => FileAsync(library.Student, Slot(library.OtherRoom, 0)));

            Assert.StartsWith("You already have", exception.Message);
            // Someone else may still ask: a waiting request holds nothing.
            await FileAsync(library.OtherStudent, Slot(library.Room, 0));
            Assert.Equal(2, await CountAsync());
        }

        [PostgresFact]
        public async Task Finished_requests_do_not_count_towards_the_limit()
        {
            var library = await SeedAsync();
            // Left waiting after its day passed.
            await AddAsync(new RoomReservation { SectionId = library.Room }, library.Student, -24 * 14, ReservationStatus.Pending);
            await FileAsync(library.Student, Slot(library.Room, 0));
            await FileAsync(library.Student, Slot(library.Room, 2));
            await FileAsync(library.Student, Slot(library.Room, 4));

            var exception = await Assert.ThrowsAsync<ReservationException>(
                () => FileAsync(library.Student, Slot(library.Room, 6)));

            Assert.Contains("at most 3", exception.Message);
            Assert.Equal(4, await CountAsync());
        }

        [PostgresFact]
        public async Task Overlapping_requests_sent_at_once_file_only_one()
        {
            var library = await SeedAsync();
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(
                () => FileAsync(library.Student, Slot(library.Room, 0), "key-1", hold),
                () => FileAsync(library.Student, Slot(library.OtherRoom, 0), "key-2", hold));

            AssertOneWasRefused(errors);
            Assert.Equal(1, await CountAsync());
            Assert.Single(audit.Actions);
        }

        [PostgresFact]
        public async Task Requests_sent_at_once_cannot_pass_the_waiting_limit()
        {
            var library = await SeedAsync();
            await FileAsync(library.Student, Slot(library.Room, 0));
            await FileAsync(library.Student, Slot(library.Room, 2));
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(
                () => FileAsync(library.Student, Slot(library.Room, 4), "key-1", hold),
                () => FileAsync(library.Student, Slot(library.Room, 6), "key-2", hold));

            AssertOneWasRefused(errors);
            Assert.Equal(3, await CountAsync());
        }

        [PostgresFact]
        public async Task The_same_request_sent_twice_at_once_is_filed_once_and_answers_both()
        {
            var library = await SeedAsync();
            var hold = new HoldUntilBothAreSaving();

            var answers = await Task.WhenAll(
                FileAsync(library.Student, Slot(library.Room, 0), "key-1", hold),
                FileAsync(library.Student, Slot(library.Room, 0), "key-1", hold));

            Assert.Equal(answers[0].Id, answers[1].Id);
            Assert.Equal(1, await CountAsync());
            Assert.Single(audit.Actions);
        }

        [PostgresFact]
        public async Task Different_students_asking_at_once_are_both_filed()
        {
            var library = await SeedAsync();
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(
                () => FileAsync(library.Student, Slot(library.Room, 0), "key-1", hold),
                () => FileAsync(library.OtherStudent, Slot(library.OtherRoom, 2), "key-2", hold));

            Assert.All(errors, Assert.Null);
            Assert.Equal(2, await CountAsync());
        }

        // A one-hour request starting that many hours after Start.
        private static RoomReservationRequest Slot(Guid room, int hour) =>
            new(room, Start.AddHours(hour), Start.AddHours(hour + 1), null);

        // Each call gets its own scope, as each HTTP request does.
        private async Task<RoomReservationDto> FileAsync(
            string userId, RoomReservationRequest request, string? key = null, params IInterceptor[] interceptors)
        {
            await using var services = NewServices(interceptors);
            await using var scope = services.CreateAsyncScope();
            var service = ActivatorUtilities.CreateInstance<RoomReservationService>(scope.ServiceProvider, audit);

            return await service.RequestAsync(userId, request, key);
        }

        private static Task<Exception?[]> BothAsync(Func<Task> first, Func<Task> second) =>
            Task.WhenAll(Record.ExceptionAsync(first), Record.ExceptionAsync(second));

        private static void AssertOneWasRefused(Exception?[] errors)
        {
            var refused = Assert.Single(errors, error => error is not null);
            Assert.IsType<ReservationException>(refused);
        }

        private async Task<int> CountAsync()
        {
            await using var db = NewContext();

            return await db.RoomReservations.CountAsync();
        }

        // A one-hour reservation put straight into the database, past the rules for filing one.
        private async Task AddAsync(ReservationBase reservation, string userId, int hour, ReservationStatus status)
        {
            reservation.Id = Guid.NewGuid();
            reservation.UserId = userId;
            reservation.StartUtc = Start.AddHours(hour);
            reservation.EndUtc = Start.AddHours(hour + 1);
            reservation.RequestedAtUtc = DateTime.UtcNow;
            reservation.Status = status;

            await using var db = NewContext();
            db.Add(reservation);
            await db.SaveChangesAsync();
        }

        // Two reading rooms, a table in the first, and two active students.
        private async Task<(Guid Room, Guid OtherRoom, Guid Table, string Student, string OtherStudent)> SeedAsync()
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground" };
            var shelf = new Shelf { Id = Guid.NewGuid(), Name = "A", Floor = floor };
            Section ReadingRoom(string name) =>
                new() { Id = Guid.NewGuid(), Name = name, Model = SectionModel.ReadingRoom, Floor = floor, Shelf = shelf };
            var room = ReadingRoom("Quiet room");
            var otherRoom = ReadingRoom("Group room");
            var table = new StudyTable { Id = Guid.NewGuid(), Name = "Table 1", Section = room };
            db.AddRange(table, otherRoom);
            await db.SaveChangesAsync();

            Assert.True((await roles.CreateAsync(new IdentityRole(AppRoles.Student))).Succeeded);

            async Task<string> StudentAsync(string name)
            {
                var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test", IsActive = true };
                user.StartSubscription(DateTime.UtcNow);
                Assert.True((await users.CreateAsync(user)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, AppRoles.Student)).Succeeded);

                return user.Id;
            }

            return (room.Id, otherRoom.Id, table.Id, await StudentAsync("reader1"), await StudentAsync("reader2"));
        }
    }
}
