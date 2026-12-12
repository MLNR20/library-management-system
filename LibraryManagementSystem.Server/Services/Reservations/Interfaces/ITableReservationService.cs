using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Services.Reservations.Interfaces
{
    public interface ITableReservationService
    {
        // Newest first, at most 200. Staff see everyone's, optionally narrowed to one status; everyone else only their own.
        Task<IReadOnlyList<TableReservationDto>> GetAsync(string requesterId, bool isStaff, ReservationStatus? status, CancellationToken cancellationToken = default);

        // Pending and approved reservations that overlap [fromUtc, toUtc), earliest first, without who made them.
        Task<IReadOnlyList<TableBusySlotDto>> GetBusySlotsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

        // Files a pending request. Throws KeyNotFoundException (table or user missing) and ReservationException (rule broken).
        // With an idempotencyKey a repeat of the same request by the same user returns the reservation it already filed
        // instead of a second one; the same key for a different table or time is a ReservationException.
        Task<TableReservationDto> RequestAsync(
            string requesterId, TableReservationRequest request, string? idempotencyKey = null, CancellationToken cancellationToken = default);

        // The next three return null when the reservation does not exist and throw ReservationException when the rules forbid it.
        Task<TableReservationDto?> ApproveAsync(Guid id, string deciderName, CancellationToken cancellationToken = default);

        Task<TableReservationDto?> RejectAsync(Guid id, string deciderName, string? reason, CancellationToken cancellationToken = default);

        // Throws UnauthorizedAccessException when a non-staff user cancels someone else's reservation.
        Task<TableReservationDto?> CancelAsync(Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default);
    }
}
