using LibraryManagementSystem.Server.Dtos.Dashboard;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Dashboard.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Services.Dashboard
{
    public class DashboardService(IUnitOfWork unitOfWork) : IDashboardService
    {
        public async Task<IReadOnlyList<BookingDto>> GetBookingsAsync(
            DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
        {
            var tables = await unitOfWork.Repository<TableReservation>().Query()
                .Include(r => r.Table)
                .Include(r => r.User)
                .Where(r => r.Status == ReservationStatus.Approved && r.StartUtc < toUtc && r.EndUtc > fromUtc)
                .ToListAsync(cancellationToken);
            var rooms = await unitOfWork.Repository<RoomReservation>().Query()
                .Include(r => r.Section)
                .Include(r => r.User)
                .Where(r => r.Status == ReservationStatus.Approved && r.StartUtc < toUtc && r.EndUtc > fromUtc)
                .ToListAsync(cancellationToken);

            return tables
                .Select(r => new BookingDto(r.Id, BookingKind.Table, r.Table.Name, r.User.UserName ?? r.UserId, r.StartUtc, r.EndUtc))
                .Concat(rooms.Select(r =>
                    new BookingDto(r.Id, BookingKind.Room, r.Section.Name, r.User.UserName ?? r.UserId, r.StartUtc, r.EndUtc)))
                .OrderBy(booking => booking.StartUtc)
                .ThenBy(booking => booking.Name)
                .ToList();
        }

        public async Task<IReadOnlyList<ExpiringSubscriptionDto>> GetExpiringSubscriptionsAsync(
            DateTime nowUtc, int days, CancellationToken cancellationToken = default)
        {
            var horizon = nowUtc.AddDays(days);
            var expiring = await unitOfWork.Repository<Subscription>().Query()
                .Include(s => s.User)
                .Where(s => s.Status == SubscriptionStatus.Active && s.ExpiresAtUtc > nowUtc && s.ExpiresAtUtc <= horizon)
                .OrderBy(s => s.ExpiresAtUtc)
                .ToListAsync(cancellationToken);

            return expiring
                .Select(s => new ExpiringSubscriptionDto(
                    s.Id,
                    s.User.UserName ?? s.UserId,
                    $"{s.User.FirstName} {s.User.LastName}".Trim(),
                    s.User.Email ?? string.Empty,
                    s.ExpiresAtUtc))
                .ToList();
        }

        public async Task<BookRankingsDto> GetBookRankingsAsync(int top, CancellationToken cancellationToken = default)
        {
            var loans = unitOfWork.Repository<Borrowing>().Query();

            var mostBorrowed = await loans
                .GroupBy(loan => new { loan.BookId, loan.Book.Title })
                .Select(group => new { group.Key.BookId, group.Key.Title, Count = group.Count() })
                .OrderByDescending(book => book.Count)
                .ThenBy(book => book.Title)
                .Take(top)
                .ToListAsync(cancellationToken);

            var idle = unitOfWork.Books.Query().Where(book => !loans.Any(loan => loan.BookId == book.Id));
            var idleCount = await idle.CountAsync(cancellationToken);
            var longestHeld = await idle
                .OrderBy(book => book.DateAcquired)
                .ThenBy(book => book.Title)
                .Take(top)
                .Select(book => new IdleBookDto(book.Id, book.Title, book.DateAcquired))
                .ToListAsync(cancellationToken);

            return new BookRankingsDto(
                mostBorrowed.Select(b => new BookBorrowCountDto(b.BookId, b.Title, b.Count)).ToList(), idleCount, longestHeld);
        }
    }
}
