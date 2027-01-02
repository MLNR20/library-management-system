using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.BookReservations;
using LibraryManagementSystem.Server.Dtos.Borrowings;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Audit.Interfaces;
using LibraryManagementSystem.Server.Services.BookReservations.Interfaces;
using LibraryManagementSystem.Server.Services.Penalties;
using LibraryManagementSystem.Server.Services.Subscriptions;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Services.Shared;

namespace LibraryManagementSystem.Server.Services.BookReservations
{
    public class BookReservationService(
        IUnitOfWork unitOfWork,
        UserManager<ApplicationUser> userManager,
        IAuditService audit,
        IOptions<BorrowingSettings> options) : IBookReservationService
    {
        private readonly BorrowingSettings settings = options.Value;

        public async Task<IReadOnlyList<BookReservationDto>> GetAsync(
            string requesterId, bool isStaff, BookReservationStatus? status, CancellationToken cancellationToken = default)
        {
            var reservations = WithRelations(unitOfWork.Repository<BookReservation>().Query());

            if (!isStaff)
            {
                reservations = reservations.Where(r => r.StudentId == requesterId);
            }

            if (status is not null)
            {
                reservations = reservations.Where(r => r.Status == status);
            }

            var page = await reservations.OrderByDescending(r => r.ReservedAtUtc).Take(500).ToListAsync(cancellationToken);

            return page.Select(r => BookReservationMapper.ToDto(r)).ToList();
        }

        public async Task<BookReservationDto> ReserveAsync(string requesterId, BookReservationRequest request, CancellationToken cancellationToken = default)
        {
            var user = await userManager.FindByIdAsync(requesterId)
                ?? throw new KeyNotFoundException($"User {requesterId} was not found.");
            var book = await unitOfWork.Books.Query(asNoTracking: false).FirstOrDefaultAsync(b => b.Id == request.BookId, cancellationToken)
                ?? throw new KeyNotFoundException($"Book {request.BookId} was not found.");

            var roles = await userManager.GetRolesAsync(user);
            var now = DateTime.UtcNow;

            // Before Reserve, which already moves the tracked book to Reserved in memory.
            if (SubscriptionValidator.Problem(await unitOfWork.FindAsync(requesterId, cancellationToken), now, "reserve a book") is { } problem)
            {
                throw new BookReservationException(problem);
            }

            await unitOfWork.EnsureNoneOutstandingAsync(requesterId, cancellationToken);
            var reservation = BookReservation.Reserve(book, user, roles, now);

            await unitOfWork.Repository<BookReservation>().AddAsync(reservation, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                AuditActions.BookReserved,
                target: $"{book.Title}: {user.UserName}",
                cancellationToken: cancellationToken);

            return BookReservationMapper.ToDto(reservation);
        }

        public async Task<BookReservationDto?> CancelAsync(Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default)
        {
            var reservation = await FindForUpdateAsync(id, cancellationToken);
            if (reservation is null)
            {
                return null;
            }

            EnsureOwnerOrStaff(reservation, requesterId, isStaff);
            reservation.Cancel();
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                AuditActions.BookReservationCancelled,
                target: $"{reservation.Book.Title}: {reservation.Student.UserName}",
                cancellationToken: cancellationToken);

            return BookReservationMapper.ToDto(reservation);
        }

        public async Task<(BookReservationDto Reservation, BorrowingDto Borrowing)?> CollectAsync(
            Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default)
        {
            var reservation = await FindForUpdateAsync(id, cancellationToken);
            if (reservation is null)
            {
                return null;
            }

            EnsureOwnerOrStaff(reservation, requesterId, isStaff);

            var now = DateTime.UtcNow;
            var roles = await userManager.GetRolesAsync(reservation.Student);
            await unitOfWork.EnsureNoneOutstandingAsync(reservation.StudentId, cancellationToken);
            var borrowing = reservation.Collect(roles, now, TimeSpan.FromDays(settings.LoanPeriodDays));

            await unitOfWork.Repository<Borrowing>().AddAsync(borrowing, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                AuditActions.BookCollected,
                target: $"{reservation.Book.Title}: {reservation.Student.UserName}",
                details: $"Due {borrowing.DueAtUtc:yyyy-MM-dd HH:mm} UTC",
                cancellationToken: cancellationToken);

            return (BookReservationMapper.ToDto(reservation), BorrowingMapper.ToDto(borrowing, now, settings.PenaltyPerDay));
        }

        private static void EnsureOwnerOrStaff(BookReservation reservation, string requesterId, bool isStaff)
        {
            if (!isStaff && reservation.StudentId != requesterId)
            {
                throw new UnauthorizedAccessException("You can only change your own reservations.");
            }
        }

        private Task<BookReservation?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
            WithRelations(unitOfWork.Repository<BookReservation>().Query(asNoTracking: false)).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        private static IQueryable<BookReservation> WithRelations(IQueryable<BookReservation> reservations) =>
            reservations.Include(r => r.Book).Include(r => r.Student).Include(r => r.Borrowing);

        public Task<PagedResult<BookReservationDto>> GetPageAsync(
            string requesterId, bool isStaff, BookReservationPageQuery query, CancellationToken cancellationToken = default)
        {
            var reservations = WithRelations(unitOfWork.Repository<BookReservation>().Query());

            if (!isStaff)
            {
                reservations = reservations.Where(r => r.StudentId == requesterId);
            }

            if (query.History)
            {
                reservations = reservations.Where(r =>
                    r.Status == BookReservationStatus.Returned
                    || r.Status == BookReservationStatus.Cancelled
                    || r.Status == BookReservationStatus.ForReimbursement);
            }

            if (query.Status is { } status)
            {
                reservations = reservations.Where(r => r.Status == status);
            }

            if (query.Term is { } term)
            {
                var statuses = Enum.GetValues<BookReservationStatus>().Where(s => StatusLabel(s).Contains(term)).ToList();

                reservations = reservations.Where(r => r.Book.Title.ToLower().Contains(term) || statuses.Contains(r.Status));
            }

            var sorts = new ColumnSorts<BookReservation>(rows => rows.OrderByDescending(r => r.ReservedAtUtc))
                .Add("bookTitle", r => r.Book.Title)
                .Add("reservedAtUtc", r => r.ReservedAtUtc)
                .Add("status", r => r.Status);

            return reservations.ToPageAsync(query, sorts, r => r.Id, r => BookReservationMapper.ToDto(r), cancellationToken);
        }

        // As the client words them (bookReservationStatusLabels), lower-cased.
        private static string StatusLabel(BookReservationStatus status) => status switch
        {
            BookReservationStatus.Reserved => "reserved for you",
            BookReservationStatus.Borrowed => "on loan",
            BookReservationStatus.ReturnRequested => "waiting for the librarian",
            BookReservationStatus.ForReimbursement => "for payment / reimbursement",
            _ => status.ToString().ToLowerInvariant()
        };
    }
}
