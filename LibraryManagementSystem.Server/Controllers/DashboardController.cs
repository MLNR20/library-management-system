using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Dashboard;
using LibraryManagementSystem.Server.Services.Dashboard.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagementSystem.Server.Controllers
{
    // Summaries for librarians and administrators only.
    [ApiController]
    [Authorize(Roles = AppRoles.Staff)]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/dashboard")]
    public class DashboardController(IDashboardService dashboard) : ControllerBase
    {
        private static readonly TimeSpan MaxBookingWindow = TimeSpan.FromDays(7);

        // The caller sends the start and end of its own day.
        [HttpGet("bookings")]
        public async Task<ActionResult<IReadOnlyList<BookingDto>>> GetBookings(
            [FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to, CancellationToken cancellationToken)
        {
            if (to <= from || to - from > MaxBookingWindow)
            {
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    detail: $"'to' must be after 'from', and at most {MaxBookingWindow.TotalDays:0} days later.");
            }

            return Ok(await dashboard.GetBookingsAsync(from.UtcDateTime, to.UtcDateTime, cancellationToken));
        }

        [HttpGet("expiring-subscriptions")]
        public async Task<ActionResult<IReadOnlyList<ExpiringSubscriptionDto>>> GetExpiringSubscriptions(
            CancellationToken cancellationToken, [FromQuery, Range(1, 60)] int days = 7) =>
            Ok(await dashboard.GetExpiringSubscriptionsAsync(DateTime.UtcNow, days, cancellationToken));

        [HttpGet("books")]
        public async Task<ActionResult<BookRankingsDto>> GetBookRankings(CancellationToken cancellationToken) =>
            Ok(await dashboard.GetBookRankingsAsync(top: 10, cancellationToken));
    }
}
