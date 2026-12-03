using LibraryManagementSystem.Server.Dtos.Dashboard;

namespace LibraryManagementSystem.Server.Services.Dashboard.Interfaces
{
    // Read-only summaries for the staff dashboard.
    public interface IDashboardService
    {
        // Approved table and room reservations that overlap the window, earliest start first.
        Task<IReadOnlyList<BookingDto>> GetBookingsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

        // Active subscriptions that run out within the next `days` days, soonest first.
        Task<IReadOnlyList<ExpiringSubscriptionDto>> GetExpiringSubscriptionsAsync(
            DateTime nowUtc, int days, CancellationToken cancellationToken = default);

        // The books lent most often, and those never lent, oldest acquisition first.
        Task<BookRankingsDto> GetBookRankingsAsync(int top, CancellationToken cancellationToken = default);
    }
}
