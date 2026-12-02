using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Services
{
    public interface IRoomReservationService
    {
        // Newest first, at most 200. Staff see everyone's, optionally narrowed to one status; everyone else only their own.
        Task<IReadOnlyList<RoomReservationDto>> GetAsync(string requesterId, bool isStaff, ReservationStatus? status, CancellationToken cancellationToken = default);

        // Pending and approved reservations that overlap [fromUtc, toUtc), earliest first, without who made them. A table
        // reserved in the room counts too, because the whole room cannot be had while one of its tables is taken.
        Task<IReadOnlyList<RoomBusySlotDto>> GetBusySlotsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

        // Files a pending request. Throws KeyNotFoundException (room or user missing) and ReservationException (rule broken).
        // Times are cut to whole minutes. With an idempotencyKey a repeat of the same request by the same user returns the
        // reservation it already filed instead of a second one; the same key for a different room, time or note is a
        // ReservationException.
        Task<RoomReservationDto> RequestAsync(
            string requesterId, RoomReservationRequest request, string? idempotencyKey = null, CancellationToken cancellationToken = default);

        // The next three return null when the reservation does not exist and throw ReservationException when the rules forbid it.
        Task<RoomReservationDto?> ApproveAsync(Guid id, string deciderName, CancellationToken cancellationToken = default);

        Task<RoomReservationDto?> RejectAsync(Guid id, string deciderName, string? reason, CancellationToken cancellationToken = default);

        // Throws UnauthorizedAccessException when a non-staff user cancels someone else's reservation.
        Task<RoomReservationDto?> CancelAsync(Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default);
    }

    public class RoomReservationService(
        IUnitOfWork unitOfWork,
        UserManager<ApplicationUser> userManager,
        IAuditService audit) : IRoomReservationService
    {
        public async Task<IReadOnlyList<RoomReservationDto>> GetAsync(
            string requesterId, bool isStaff, ReservationStatus? status, CancellationToken cancellationToken = default)
        {
            var reservations = WithRelations(unitOfWork.Repository<RoomReservation>().Query());

            if (!isStaff)
            {
                reservations = reservations.Where(r => r.UserId == requesterId);
            }

            if (status is not null)
            {
                reservations = reservations.Where(r => r.Status == status);
            }

            var page = await reservations.OrderByDescending(r => r.StartUtc).Take(200).ToListAsync(cancellationToken);

            return page.Select(ToDto).ToList();
        }

        public async Task<IReadOnlyList<RoomBusySlotDto>> GetBusySlotsAsync(
            DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
        {
            var windowStart = AsUtc(fromUtc);
            var windowEnd = AsUtc(toUtc);

            var own = await unitOfWork.Repository<RoomReservation>().Query()
                .Where(RoomReservation.OccupiesWindow(windowStart, windowEnd))
                .Select(r => new RoomBusySlotDto(r.SectionId, r.StartUtc, r.EndUtc, r.Status))
                .ToListAsync(cancellationToken);

            var viaTables = await (
                from reservation in unitOfWork.Repository<TableReservation>().Query().Where(TableReservation.OccupiesWindow(windowStart, windowEnd))
                join table in unitOfWork.Repository<StudyTable>().Query() on reservation.TableId equals table.Id
                where table.SectionId != null
                select new RoomBusySlotDto(table.SectionId!.Value, reservation.StartUtc, reservation.EndUtc, reservation.Status))
                .ToListAsync(cancellationToken);

            return own.Concat(viaTables).OrderBy(slot => slot.StartUtc).Select(WithUtcKinds).ToList();
        }

        public async Task<RoomReservationDto> RequestAsync(
            string requesterId, RoomReservationRequest request, string? idempotencyKey = null, CancellationToken cancellationToken = default)
        {
            idempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
            // Whole minutes survive a round trip through the database unchanged, so a retry compares equal.
            var startUtc = ToWholeMinute(AsUtc(request.StartUtc));
            var endUtc = ToWholeMinute(AsUtc(request.EndUtc));

            RoomReservationDto? replay = null;
            RoomReservation? reservation = null;

            try
            {
                // Checking the rules and saving must act as one step, or requests sent at the same moment could each pass
                // the per-student limits.
                await unitOfWork.ExecuteSerializableAsync(async token =>
                {
                    replay = idempotencyKey is null
                        ? null
                        : await FindByKeyAsync(requesterId, idempotencyKey, request, startUtc, endUtc, token);
                    if (replay is not null)
                    {
                        return;
                    }

                    reservation = await NewRequestAsync(requesterId, request, startUtc, endUtc, token);
                    reservation.IdempotencyKey = idempotencyKey;

                    await unitOfWork.Repository<RoomReservation>().AddAsync(reservation, token);
                    await unitOfWork.SaveChangesAsync(token);
                }, cancellationToken);
            }
            catch (DbUpdateException) when (idempotencyKey is not null)
            {
                // Two copies of the same request raced and the other one saved first: answer with its reservation.
                var winner = await FindByKeyAsync(requesterId, idempotencyKey, request, startUtc, endUtc, cancellationToken);
                if (winner is null)
                {
                    throw;
                }

                return winner;
            }

            if (replay is not null)
            {
                return replay;
            }

            await audit.WriteAsync(
                AuditActions.RoomRequested,
                target: $"{reservation!.Section.Name}: {reservation.User.UserName}",
                details: $"{reservation.StartUtc:yyyy-MM-dd HH:mm} to {reservation.EndUtc:yyyy-MM-dd HH:mm} UTC",
                cancellationToken: cancellationToken);

            return ToDto(reservation);
        }

        public async Task<RoomReservationDto?> ApproveAsync(Guid id, string deciderName, CancellationToken cancellationToken = default)
        {
            RoomReservation? reservation = null;

            // Looking for a clash and saving the approval must act as one step, or two librarians approving at the same
            // moment could both find the room free. Table approvals do the same, so the two kinds see each other.
            await unitOfWork.ExecuteSerializableAsync(async token =>
            {
                reservation = await FindTrackedAsync(id, token);
                if (reservation is null)
                {
                    return;
                }

                var sectionId = reservation.SectionId;
                var now = DateTime.UtcNow;
                var approvedRooms = await unitOfWork.Repository<RoomReservation>().Query()
                    .Where(r => r.SectionId == sectionId && r.Status == ReservationStatus.Approved && r.EndUtc > now)
                    .ToListAsync(token);
                var approvedTables = await (
                    from table in unitOfWork.Repository<StudyTable>().Query().Where(t => t.SectionId == sectionId)
                    join booking in unitOfWork.Repository<TableReservation>().Query()
                        .Where(r => r.Status == ReservationStatus.Approved && r.EndUtc > now) on table.Id equals booking.TableId
                    select booking)
                    .ToListAsync(token);

                reservation.Approve(deciderName, now, approvedRooms, approvedTables);
                await unitOfWork.SaveChangesAsync(token);
            }, cancellationToken);

            if (reservation is null)
            {
                return null;
            }

            await audit.WriteAsync(
                AuditActions.RoomApproved,
                target: $"{reservation.Section.Name}: {reservation.User.UserName}",
                cancellationToken: cancellationToken);

            return ToDto(reservation);
        }

        public async Task<RoomReservationDto?> RejectAsync(Guid id, string deciderName, string? reason, CancellationToken cancellationToken = default)
        {
            var reservation = await FindTrackedAsync(id, cancellationToken);
            if (reservation is null)
            {
                return null;
            }

            reservation.Reject(deciderName, DateTime.UtcNow, reason);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                AuditActions.RoomRejected,
                target: $"{reservation.Section.Name}: {reservation.User.UserName}",
                details: reservation.DecisionNote,
                cancellationToken: cancellationToken);

            return ToDto(reservation);
        }

        public async Task<RoomReservationDto?> CancelAsync(Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default)
        {
            var reservation = await FindTrackedAsync(id, cancellationToken);
            if (reservation is null)
            {
                return null;
            }

            if (!isStaff && reservation.UserId != requesterId)
            {
                throw new UnauthorizedAccessException("You can only cancel your own reservations.");
            }

            reservation.Cancel(DateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                AuditActions.RoomCancelled,
                target: $"{reservation.Section.Name}: {reservation.User.UserName}",
                cancellationToken: cancellationToken);

            return ToDto(reservation);
        }

        // The reservation to file for this request, once every rule allows it.
        private async Task<RoomReservation> NewRequestAsync(
            string requesterId, RoomReservationRequest request, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken)
        {
            var user = await userManager.FindByIdAsync(requesterId)
                ?? throw new KeyNotFoundException($"User {requesterId} was not found.");
            var section = await unitOfWork.Sections.GetByIdAsync(request.SectionId, cancellationToken)
                ?? throw new KeyNotFoundException($"Reading room {request.SectionId} was not found.");

            var roles = await userManager.GetRolesAsync(user);
            var now = DateTime.UtcNow;
            var reservation = RoomReservation.Request(section, user, roles, startUtc, endUtc, request.Note, now);

            // Only an active subscription can file a request. The same refusal as an account that may not reserve.
            if (SubscriptionValidator.Problem(await unitOfWork.FindAsync(requesterId, cancellationToken), now, "reserve a reading room") is { } problem)
            {
                throw new ReservationException(problem, ReservationError.NotAllowed);
            }

            var sectionId = section.Id;
            var ownUpcoming = await unitOfWork.Repository<RoomReservation>().Query()
                .Where(r => r.UserId == requesterId && r.EndUtc > now
                    && (r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.Approved))
                .ToListAsync(cancellationToken);
            var approvedRooms = await unitOfWork.Repository<RoomReservation>().Query()
                .Where(r => r.SectionId == sectionId && r.Status == ReservationStatus.Approved
                    && r.StartUtc < endUtc && r.EndUtc > startUtc)
                .ToListAsync(cancellationToken);
            var approvedTables = await (
                from table in unitOfWork.Repository<StudyTable>().Query().Where(t => t.SectionId == sectionId)
                join booking in unitOfWork.Repository<TableReservation>().Query()
                    .Where(r => r.Status == ReservationStatus.Approved && r.StartUtc < endUtc && r.EndUtc > startUtc)
                    on table.Id equals booking.TableId
                select booking)
                .ToListAsync(cancellationToken);

            reservation.EnsureCanBeFiled(ownUpcoming, approvedRooms, approvedTables);

            return reservation;
        }

        // The reservation this user already filed under the key, or null. Throws when the key was used for something else.
        private async Task<RoomReservationDto?> FindByKeyAsync(
            string userId, string key, RoomReservationRequest request, DateTime startUtc, DateTime endUtc,
            CancellationToken cancellationToken)
        {
            var existing = await WithRelations(unitOfWork.Repository<RoomReservation>().Query())
                .FirstOrDefaultAsync(r => r.UserId == userId && r.IdempotencyKey == key, cancellationToken);

            if (existing is null)
            {
                return null;
            }

            if (!existing.IsSameRequestAs(request.SectionId, startUtc, endUtc, request.Note))
            {
                throw new ReservationException("This Idempotency-Key was already used for a different reservation request.");
            }

            return ToDto(existing);
        }

        private Task<RoomReservation?> FindTrackedAsync(Guid id, CancellationToken cancellationToken) =>
            WithRelations(unitOfWork.Repository<RoomReservation>().Query(asNoTracking: false))
                .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        private static IQueryable<RoomReservation> WithRelations(IQueryable<RoomReservation> reservations) =>
            reservations.Include(r => r.Section).Include(r => r.User);

        // JSON dates without an offset arrive as Unspecified; the API contract is that they are UTC.
        private static DateTime AsUtc(DateTime value) =>
            value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);

        private static DateTime ToWholeMinute(DateTime value) => value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMinute));

        // A date without Kind Utc is written to JSON without a "Z", which a browser then reads as local time, and
        // PostgreSQL refuses to store it. Everything here is UTC, so say so.
        private static DateTime? AsUtc(DateTime? value) => value is null ? null : AsUtc(value.Value);

        private static RoomBusySlotDto WithUtcKinds(RoomBusySlotDto slot) =>
            slot with { StartUtc = AsUtc(slot.StartUtc), EndUtc = AsUtc(slot.EndUtc) };

        private static RoomReservationDto ToDto(RoomReservation r) => new(
            r.Id, r.SectionId, r.Section.Name, r.UserId, r.User.UserName ?? r.UserId, AsUtc(r.StartUtc), AsUtc(r.EndUtc), r.Note,
            r.Status, AsUtc(r.RequestedAtUtc), AsUtc(r.DecidedAtUtc), r.DecidedByName, r.DecisionNote);
    }
}
