using System.Linq.Expressions;
using LibraryManagementSystem.Server.Data;

namespace LibraryManagementSystem.Server.Models
{
    // One student's request for a whole reading room for one stretch of time. Once a librarian approves it the room is held:
    // no other room reservation and none of the room's tables can be approved for that time.
    public class RoomReservation : ReservationBase
    {
        // How many room requests one student can have waiting for a librarian.
        public const int MaxPendingPerUser = 3;

        // The reading room (a Section whose model is ReadingRoom).
        public Guid SectionId { get; set; }

        public Section Section { get; set; } = null!;

        // A retry of the same request asks for the same room and time with the same note; reusing a key for something else
        // is a client bug.
        public bool IsSameRequestAs(Guid sectionId, DateTime startUtc, DateTime endUtc, string? note) =>
            SectionId == sectionId && StartUtc == startUtc && EndUtc == endUtc && Note == NormalizeNote(note);

        // What the availability view shows: pending and approved reservations that overlap [fromUtc, toUtc).
        public static Expression<Func<RoomReservation, bool>> OccupiesWindow(DateTime fromUtc, DateTime toUtc) =>
            r => (r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.Approved)
                && r.StartUtc < toUtc && r.EndUtc > fromUtc;

        // Only active students and visitors may reserve, only reading rooms, and only for a slot EnsureValidTimes allows.
        public static RoomReservation Request(
            Section section, ApplicationUser user, IEnumerable<string> roles, DateTime startUtc, DateTime endUtc, string? note, DateTime nowUtc)
        {
            EnsureCanReserve(user, roles, "reading rooms");

            if (!section.Model.IsReadingRoom())
            {
                throw new ReservationException(
                    $"Section '{section.Name}' is not a reading room and cannot be reserved.", ReservationError.Invalid);
            }

            EnsureValidTimes(startUtc, endUtc, nowUtc);

            return new RoomReservation
            {
                Id = Guid.NewGuid(),
                Section = section,
                SectionId = section.Id,
                User = user,
                UserId = user.Id,
                StartUtc = startUtc,
                EndUtc = endUtc,
                Note = NormalizeNote(note),
                Status = ReservationStatus.Pending,
                RequestedAtUtc = nowUtc
            };
        }

        // A new request is refused when its student already has a room for that time or too many requests waiting, or when
        // it could never be approved. ownUpcoming are the student's room reservations that have not finished; the other two
        // are as for Approve.
        public void EnsureCanBeFiled(
            IReadOnlyCollection<RoomReservation> ownUpcoming,
            IEnumerable<RoomReservation> approvedOnSameRoom,
            IEnumerable<TableReservation> approvedTablesInRoom)
        {
            var live = ownUpcoming
                .Where(other => other.Id != Id && other.Status is ReservationStatus.Pending or ReservationStatus.Approved)
                .ToList();

            if (live.Any(OverlapsInTime))
            {
                throw new ReservationException("You already have a reading room requested or reserved for part of that time.");
            }

            if (live.Count(other => other.Status == ReservationStatus.Pending) >= MaxPendingPerUser)
            {
                throw new ReservationException(
                    $"You can have at most {MaxPendingPerUser} room requests waiting. Cancel one or wait for a librarian.");
            }

            if (FindClash(approvedOnSameRoom, approvedTablesInRoom) is { } clash)
            {
                throw new ReservationException(clash);
            }
        }

        // A librarian approves it. approvedOnSameRoom are the room's already approved reservations and approvedTablesInRoom the
        // approved table reservations of tables in the room: the new one may not overlap any, because an approval is a promise
        // that the whole room is free.
        public void Approve(
            string deciderName,
            DateTime nowUtc,
            IEnumerable<RoomReservation> approvedOnSameRoom,
            IEnumerable<TableReservation> approvedTablesInRoom) =>
            ApproveUnlessClashing(deciderName, nowUtc, FindClash(approvedOnSameRoom, approvedTablesInRoom));

        // What is already approved in the way of this reservation, as a message, or null when the room is free.
        private string? FindClash(
            IEnumerable<RoomReservation> approvedOnSameRoom, IEnumerable<TableReservation> approvedTablesInRoom) =>
            approvedOnSameRoom.Any(other => other.Id != Id && other.Status == ReservationStatus.Approved && OverlapsInTime(other))
                ? $"'{Section.Name}' is already reserved for part of that time."
            : approvedTablesInRoom.Any(table => table.Status == ReservationStatus.Approved && OverlapsInTime(table))
                ? $"A table in '{Section.Name}' is already reserved for part of that time."
                : null;
    }
}
