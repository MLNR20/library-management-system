using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Services.Reservations.Interfaces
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
}
