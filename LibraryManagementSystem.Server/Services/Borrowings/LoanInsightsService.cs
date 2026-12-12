using LibraryManagementSystem.Server.Dtos.Borrowings;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Borrowings.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Services.Borrowings
{
    public class LoanInsightsService(
        IUnitOfWork unitOfWork,
        IOptions<BorrowingSettings> borrowingOptions,
        IOptions<ReminderSettings> reminderOptions) : ILoanInsightsService
    {
        public async Task<IReadOnlyList<DailyLoanCountDto>> GetDailyLoansAsync(
            DateTime nowUtc, int days, int utcOffsetMinutes, CancellationToken cancellationToken = default)
        {
            var offset = TimeSpan.FromMinutes(utcOffsetMinutes);
            var firstDay = (nowUtc + offset).Date.AddDays(1 - days);
            var startUtc = firstDay - offset;

            // Only the timestamps are read; which day each falls on depends on the caller's offset.
            var borrowed = await unitOfWork.Repository<Borrowing>().Query()
                .Where(loan => loan.BorrowedAtUtc >= startUtc && loan.BorrowedAtUtc <= nowUtc)
                .Select(loan => loan.BorrowedAtUtc)
                .ToListAsync(cancellationToken);

            var perDay = borrowed
                .GroupBy(at => DateOnly.FromDateTime(at + offset))
                .ToDictionary(day => day.Key, day => day.Count());

            return Enumerable.Range(0, days)
                .Select(index => DateOnly.FromDateTime(firstDay.AddDays(index)))
                .Select(day => new DailyLoanCountDto(day, perDay.GetValueOrDefault(day)))
                .ToList();
        }

        public async Task<DueLoansDto> GetDueLoansAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            var dueSoonDays = reminderOptions.Value.DueSoonDays;
            var horizon = nowUtc.AddDays(dueSoonDays);

            var loans = await StillOut()
                .Include(b => b.Book)
                .Include(b => b.User)
                .Where(b => b.DueAtUtc <= horizon)
                .OrderBy(b => b.DueAtUtc)
                .ToListAsync(cancellationToken);

            var penaltyPerDay = borrowingOptions.Value.PenaltyPerDay;
            // Split by the same rule that marks a loan overdue everywhere else (BorrowingRules).
            var byLateness = loans.ToLookup(
                loan => loan.IsOverdue(nowUtc),
                loan => BorrowingMapper.ToDto(loan, nowUtc, penaltyPerDay));

            return new DueLoansDto(dueSoonDays, byLateness[true].ToList(), byLateness[false].ToList());
        }

        public async Task<DueCountsDto> GetDueCountsAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            var dueSoonDays = reminderOptions.Value.DueSoonDays;
            var horizon = nowUtc.AddDays(dueSoonDays);

            var overdue = await StillOut().Where(BorrowingRules.OpenOverdue(nowUtc)).CountAsync(cancellationToken);
            var dueSoon = await StillOut()
                .Where(b => b.DueAtUtc >= nowUtc && b.DueAtUtc <= horizon)
                .CountAsync(cancellationToken);

            return new DueCountsDto(dueSoonDays, overdue, dueSoon);
        }

        // Loans whose book the borrower still has: not returned, and not waiting for a return to be approved.
        private IQueryable<Borrowing> StillOut() =>
            unitOfWork.Repository<Borrowing>().Query().Where(b => b.ReturnedAtUtc == null && b.ReturnRequestedAtUtc == null);
    }
}
