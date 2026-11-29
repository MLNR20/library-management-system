using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.AuditLogs;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // Two librarians approving reservations at the same moment, against a real PostgreSQL. See PostgresFactAttribute for
    // how to run these.
    public sealed class ReservationConcurrencyTests : ThrowawayDatabaseTests
    {
        private static readonly DateTime Start = DateTime.UtcNow.Date.AddDays(7).AddHours(9);

        private readonly RecordingAudit audit = new();

        [PostgresFact]
        public async Task Overlapping_requests_for_a_table_cannot_both_be_approved()
        {
            var library = await SeedAsync();
            var first = await AddAsync(TableRequest(library.FirstTable, "reader-1"));
            var second = await AddAsync(TableRequest(library.FirstTable, "reader-2"));
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(() => ApproveTableAsync(first, hold), () => ApproveTableAsync(second, hold));

            AssertOneWasRefused(errors);
            await using var db = NewContext();
            Assert.Equal(1, await db.TableReservations.CountAsync(r => r.Status == ReservationStatus.Approved));
            Assert.Single(audit.Actions);
        }

        // The two rows live in different tables, so a rule on one database table could not catch this.
        [PostgresFact]
        public async Task A_room_and_a_table_inside_it_cannot_both_be_approved_for_the_same_time()
        {
            var library = await SeedAsync();
            var room = await AddAsync(RoomRequest(library.Room, "reader-1"));
            var table = await AddAsync(TableRequest(library.FirstTable, "reader-2"));
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(() => ApproveRoomAsync(room, hold), () => ApproveTableAsync(table, hold));

            AssertOneWasRefused(errors);
            await using var db = NewContext();
            var approved = await db.RoomReservations.CountAsync(r => r.Status == ReservationStatus.Approved)
                + await db.TableReservations.CountAsync(r => r.Status == ReservationStatus.Approved);
            Assert.Equal(1, approved);
        }

        // The database may still see these two as a possible conflict; the retry has to get both through.
        [PostgresFact]
        public async Task Requests_for_different_tables_are_both_approved_at_once()
        {
            var library = await SeedAsync();
            var first = await AddAsync(TableRequest(library.FirstTable, "reader-1"));
            var second = await AddAsync(TableRequest(library.SecondTable, "reader-2"));
            var hold = new HoldUntilBothAreSaving();

            var errors = await BothAsync(() => ApproveTableAsync(first, hold), () => ApproveTableAsync(second, hold));

            Assert.All(errors, Assert.Null);
            await using var db = NewContext();
            Assert.Equal(2, await db.TableReservations.CountAsync(r => r.Status == ReservationStatus.Approved));
            Assert.Equal(2, audit.Actions.Count);
        }

        // A rejection or cancellation changes only its own row, so the row's version is what protects it.
        [PostgresFact]
        public async Task A_rejection_cannot_overwrite_an_approval_it_did_not_see()
        {
            var library = await SeedAsync();
            var id = await AddAsync(TableRequest(library.FirstTable, "reader-1"));
            var approveMeanwhile = new RunBeforeFirstSave(() => ApproveTableAsync(id));

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => RejectTableAsync(id, approveMeanwhile));

            Assert.Equal(ReservationStatus.Approved, await TableStatusAsync(id));
            Assert.Equal([AuditActions.TableApproved], audit.Actions);
        }

        [PostgresFact]
        public async Task A_cancellation_cannot_overwrite_an_approval_it_did_not_see()
        {
            var library = await SeedAsync();
            var id = await AddAsync(TableRequest(library.FirstTable, "reader-1"));
            var approveMeanwhile = new RunBeforeFirstSave(() => ApproveTableAsync(id));

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => CancelTableAsync(id, approveMeanwhile));

            Assert.Equal(ReservationStatus.Approved, await TableStatusAsync(id));
        }

        // The other way round: the approval is run again, finds the request rejected and refuses.
        [PostgresFact]
        public async Task An_approval_cannot_overwrite_a_rejection_it_did_not_see()
        {
            var library = await SeedAsync();
            var id = await AddAsync(TableRequest(library.FirstTable, "reader-1"));
            var rejectMeanwhile = new RunBeforeFirstSave(() => RejectTableAsync(id));

            await Assert.ThrowsAsync<ReservationException>(() => ApproveTableAsync(id, rejectMeanwhile));

            Assert.Equal(ReservationStatus.Rejected, await TableStatusAsync(id));
            Assert.Equal([AuditActions.TableRejected], audit.Actions);
        }

        [PostgresFact]
        public async Task A_room_rejection_cannot_overwrite_an_approval_it_did_not_see()
        {
            var library = await SeedAsync();
            var id = await AddAsync(RoomRequest(library.Room, "reader-1"));
            var approveMeanwhile = new RunBeforeFirstSave(() => ApproveRoomAsync(id));

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => RejectRoomAsync(id, approveMeanwhile));

            Assert.Equal(ReservationStatus.Approved, await RoomStatusAsync(id));
        }

        [PostgresFact]
        public async Task A_room_cancellation_cannot_overwrite_an_approval_it_did_not_see()
        {
            var library = await SeedAsync();
            var id = await AddAsync(RoomRequest(library.Room, "reader-1"));
            var approveMeanwhile = new RunBeforeFirstSave(() => ApproveRoomAsync(id));

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => CancelRoomAsync(id, approveMeanwhile));

            Assert.Equal(ReservationStatus.Approved, await RoomStatusAsync(id));
        }

        private async Task ApproveTableAsync(Guid id, params IInterceptor[] interceptors)
        {
            await using var db = NewContext(interceptors);
            // Deciding and cancelling never look a user up, so the service needs no user manager here.
            await new TableReservationService(new UnitOfWork(db), null!, audit).ApproveAsync(id, "librarian");
        }

        private async Task RejectTableAsync(Guid id, params IInterceptor[] interceptors)
        {
            await using var db = NewContext(interceptors);
            await new TableReservationService(new UnitOfWork(db), null!, audit).RejectAsync(id, "librarian", null);
        }

        private async Task CancelTableAsync(Guid id, params IInterceptor[] interceptors)
        {
            await using var db = NewContext(interceptors);
            await new TableReservationService(new UnitOfWork(db), null!, audit).CancelAsync(id, "reader-1", isStaff: false);
        }

        private async Task ApproveRoomAsync(Guid id, params IInterceptor[] interceptors)
        {
            await using var db = NewContext(interceptors);
            await new RoomReservationService(new UnitOfWork(db), null!, audit).ApproveAsync(id, "librarian");
        }

        private async Task RejectRoomAsync(Guid id, params IInterceptor[] interceptors)
        {
            await using var db = NewContext(interceptors);
            await new RoomReservationService(new UnitOfWork(db), null!, audit).RejectAsync(id, "librarian", null);
        }

        private async Task CancelRoomAsync(Guid id, params IInterceptor[] interceptors)
        {
            await using var db = NewContext(interceptors);
            await new RoomReservationService(new UnitOfWork(db), null!, audit).CancelAsync(id, "reader-1", isStaff: false);
        }

        private async Task<ReservationStatus> TableStatusAsync(Guid id)
        {
            await using var db = NewContext();

            return (await db.TableReservations.SingleAsync(r => r.Id == id)).Status;
        }

        private async Task<ReservationStatus> RoomStatusAsync(Guid id)
        {
            await using var db = NewContext();

            return (await db.RoomReservations.SingleAsync(r => r.Id == id)).Status;
        }

        private static Task<Exception?[]> BothAsync(Func<Task> first, Func<Task> second) =>
            Task.WhenAll(Record.ExceptionAsync(first), Record.ExceptionAsync(second));

        // One approval goes through; the other is refused with the error the API answers as a 409.
        private static void AssertOneWasRefused(Exception?[] errors)
        {
            var refused = Assert.Single(errors, error => error is not null);
            Assert.IsType<ReservationException>(refused);
        }

        private static TableReservation TableRequest(Guid tableId, string userId) => new()
        {
            Id = Guid.NewGuid(),
            TableId = tableId,
            UserId = userId,
            StartUtc = Start,
            EndUtc = Start.AddHours(2),
            RequestedAtUtc = DateTime.UtcNow
        };

        private static RoomReservation RoomRequest(Guid sectionId, string userId) => new()
        {
            Id = Guid.NewGuid(),
            SectionId = sectionId,
            UserId = userId,
            StartUtc = Start,
            EndUtc = Start.AddHours(2),
            RequestedAtUtc = DateTime.UtcNow
        };

        private async Task<Guid> AddAsync(ReservationBase reservation)
        {
            await using var db = NewContext();
            db.Add(reservation);
            await db.SaveChangesAsync();

            return reservation.Id;
        }

        // A reading room with two tables, and two readers.
        private async Task<(Guid Room, Guid FirstTable, Guid SecondTable)> SeedAsync()
        {
            await using var db = NewContext();
            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground" };
            var room = new Section
            {
                Id = Guid.NewGuid(),
                Name = "Quiet room",
                Model = SectionModel.ReadingRoom,
                Floor = floor,
                Shelf = new Shelf { Id = Guid.NewGuid(), Name = "A", Floor = floor }
            };
            var first = new StudyTable { Id = Guid.NewGuid(), Name = "Table 1", Section = room };
            var second = new StudyTable { Id = Guid.NewGuid(), Name = "Table 2", Section = room };
            db.AddRange(first, second);
            db.Users.AddRange(
                new ApplicationUser { Id = "reader-1", UserName = "reader1", NormalizedUserName = "READER1" },
                new ApplicationUser { Id = "reader-2", UserName = "reader2", NormalizedUserName = "READER2" });
            await db.SaveChangesAsync();

            return (room.Id, first.Id, second.Id);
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
