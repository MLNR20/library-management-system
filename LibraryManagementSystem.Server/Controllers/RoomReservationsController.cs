using System.Security.Claims;
using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Reservations.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagementSystem.Server.Controllers
{
    // Students and visitors ask for a whole reading room and see their own requests; librarians and administrators see every
    // request and decide them. What a request may be for (a reading room, a future slot, no clash on approval) is enforced
    // by RoomReservation.
    [ApiController]
    [Authorize]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/room-reservations")]
    public class RoomReservationsController(IRoomReservationService reservations) : ControllerBase
    {
        private const string IdempotencyKeyHeader = "Idempotency-Key";

        private static readonly TimeSpan MaxAvailabilityWindow = TimeSpan.FromDays(7);

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<RoomReservationDto>>> GetAll(
            [FromQuery] ReservationStatus? status, CancellationToken cancellationToken) =>
            Ok(await reservations.GetAsync(CurrentUserId(), IsStaff(), status, cancellationToken));

        // When the reading rooms are taken in a window of at most a week. Open to every signed-in user and free of names.
        [HttpGet("availability")]
        public async Task<ActionResult<IReadOnlyList<RoomBusySlotDto>>> GetAvailability(
            [FromQuery] DateTime from, [FromQuery] DateTime to, CancellationToken cancellationToken)
        {
            if (to <= from)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: "'to' must be after 'from'.");
            }

            if (to - from > MaxAvailabilityWindow)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: $"Ask for at most {MaxAvailabilityWindow.TotalDays:0} days at a time.");
            }

            return Ok(await reservations.GetBusySlotsAsync(from, to, cancellationToken));
        }

        // Send an Idempotency-Key header (any unique string up to 64 characters, e.g. a GUID) to make retries safe: repeating
        // the request returns the reservation already filed instead of creating another.
        [HttpPost]
        public async Task<ActionResult<RoomReservationDto>> Create(
            RoomReservationRequest request,
            [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
            CancellationToken cancellationToken)
        {
            if (idempotencyKey?.Trim().Length > ReservationBase.IdempotencyKeyMaxLength)
            {
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    detail: $"{IdempotencyKeyHeader} can be at most {ReservationBase.IdempotencyKeyMaxLength} characters.");
            }

            return await RunAsync(async () => await reservations.RequestAsync(CurrentUserId(), request, idempotencyKey, cancellationToken));
        }

        [HttpPost("{id:guid}/approve")]
        [Authorize(Roles = AppRoles.Staff)]
        public Task<ActionResult<RoomReservationDto>> Approve(Guid id, CancellationToken cancellationToken) =>
            RunAsync(() => reservations.ApproveAsync(id, CurrentUserName(), cancellationToken));

        [HttpPost("{id:guid}/reject")]
        [Authorize(Roles = AppRoles.Staff)]
        public Task<ActionResult<RoomReservationDto>> Reject(Guid id, RejectReservationRequest request, CancellationToken cancellationToken) =>
            RunAsync(() => reservations.RejectAsync(id, CurrentUserName(), request.Reason, cancellationToken));

        [HttpPost("{id:guid}/cancel")]
        public Task<ActionResult<RoomReservationDto>> Cancel(Guid id, CancellationToken cancellationToken) =>
            RunAsync(() => reservations.CancelAsync(id, CurrentUserId(), IsStaff(), cancellationToken));

        // Maps the service's failures to HTTP: missing -> 404, bad request -> 400, may not reserve or someone else's -> 403,
        // anything else a rule forbids -> 409.
        private async Task<ActionResult<RoomReservationDto>> RunAsync(Func<Task<RoomReservationDto?>> action)
        {
            try
            {
                var reservation = await action();

                return reservation is null ? NotFound() : Ok(reservation);
            }
            catch (KeyNotFoundException ex)
            {
                return Problem(statusCode: StatusCodes.Status404NotFound, detail: ex.Message);
            }
            catch (ReservationException ex)
            {
                return Problem(statusCode: StatusFor(ex.Error), detail: ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
        }

        private static int StatusFor(ReservationError error) => error switch
        {
            ReservationError.Invalid => StatusCodes.Status400BadRequest,
            ReservationError.NotAllowed => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status409Conflict
        };

        private bool IsStaff() => User.IsInRole(AppRoles.Administrator) || User.IsInRole(AppRoles.Librarian);

        private string CurrentUserName() =>
            User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("unique_name") ?? CurrentUserId();

        private string CurrentUserId() =>
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")
            ?? throw new InvalidOperationException("The token has no user id.");
    }
}
