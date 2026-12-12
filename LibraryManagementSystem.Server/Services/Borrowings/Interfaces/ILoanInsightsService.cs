using LibraryManagementSystem.Server.Dtos.Borrowings;

namespace LibraryManagementSystem.Server.Services.Borrowings.Interfaces
{
    // Read-only views of the loans, for the staff dashboard and the due-loans page.
    public interface ILoanInsightsService
    {
        // Loans opened on each of the last `days` days, oldest first, today included; a day with none is there with zero.
        // Days are the caller's own: utcOffsetMinutes is how far their clock is ahead of UTC.
        Task<IReadOnlyList<DailyLoanCountDto>> GetDailyLoansAsync(
            DateTime nowUtc, int days, int utcOffsetMinutes, CancellationToken cancellationToken = default);

        // Open loans already late, and those falling due within the reminder window, earliest due date first. A loan whose
        // return has been requested is in neither: the borrower has brought the book back.
        Task<DueLoansDto> GetDueLoansAsync(DateTime nowUtc, CancellationToken cancellationToken = default);

        // The sizes of those two lists, counted without reading the loans.
        Task<DueCountsDto> GetDueCountsAsync(DateTime nowUtc, CancellationToken cancellationToken = default);
    }
}
