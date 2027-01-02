using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Borrowings;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Audit.Interfaces;
using LibraryManagementSystem.Server.Services.Borrowings.Interfaces;
using LibraryManagementSystem.Server.Services.Penalties;
using LibraryManagementSystem.Server.Dtos.Penalties;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Services.Shared;

namespace LibraryManagementSystem.Server.Services.Borrowings
{
    public class BorrowingService(
        IUnitOfWork unitOfWork,
        UserManager<ApplicationUser> userManager,
        IAuditService audit,
        IOptions<BorrowingSettings> options) : IBorrowingService
    {
        private readonly BorrowingSettings settings = options.Value;

        public async Task<IReadOnlyList<BorrowingDto>> GetAsync(
            string requesterId, bool allUsers, string? userId, BorrowingFilter filter, CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var loans = WithRelations(unitOfWork.Repository<Borrowing>().Query());

            if (!allUsers)
            {
                loans = loans.Where(b => b.UserId == requesterId);
            }
            else if (!string.IsNullOrWhiteSpace(userId))
            {
                loans = loans.Where(b => b.UserId == userId);
            }

            loans = filter switch
            {
                BorrowingFilter.Active => loans.Where(b => b.ReturnedAtUtc == null),
                BorrowingFilter.Overdue => loans.Where(BorrowingRules.Overdue(now)),
                BorrowingFilter.Returned => loans.Where(b => b.ReturnedAtUtc != null),
                _ => loans
            };

            var page = await loans.OrderByDescending(b => b.BorrowedAtUtc).Take(500).ToListAsync(cancellationToken);

            return page.Select(b => BorrowingMapper.ToDto(b, now, settings.PenaltyPerDay)).ToList();
        }

        public async Task<BorrowingDto> BorrowAsync(string requesterId, BorrowRequest request, CancellationToken cancellationToken = default)
        {
            var borrowerId = string.IsNullOrWhiteSpace(request.UserId) ? requesterId : request.UserId;
            var user = await userManager.FindByIdAsync(borrowerId)
                ?? throw new KeyNotFoundException($"User {borrowerId} was not found.");
            var book = await unitOfWork.Books.Query(asNoTracking: false).FirstOrDefaultAsync(b => b.Id == request.BookId, cancellationToken)
                ?? throw new KeyNotFoundException($"Book {request.BookId} was not found.");

            var now = DateTime.UtcNow;
            var roles = await userManager.GetRolesAsync(user);
            await unitOfWork.EnsureNoneOutstandingAsync(borrowerId, cancellationToken);
            var borrowing = Borrowing.Start(book, user, roles, now, TimeSpan.FromDays(settings.LoanPeriodDays));

            await unitOfWork.Repository<Borrowing>().AddAsync(borrowing, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                AuditActions.BookBorrowed,
                target: $"{book.Title}: {user.UserName}",
                details: $"Due {borrowing.DueAtUtc:yyyy-MM-dd HH:mm} UTC",
                cancellationToken: cancellationToken);

            return BorrowingMapper.ToDto(borrowing, now, settings.PenaltyPerDay);
        }

        public async Task<BorrowingDto?> RequestReturnAsync(Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default)
        {
            var borrowing = await FindForUpdateAsync(id, cancellationToken);
            if (borrowing is null)
            {
                return null;
            }

            if (!isStaff && borrowing.UserId != requesterId)
            {
                throw new UnauthorizedAccessException("You can only return your own loans.");
            }

            var now = DateTime.UtcNow;
            borrowing.RequestReturn(now);
            (await ReservationOfAsync(id, cancellationToken))?.MarkReturnRequested(now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.WriteAsync(
                AuditActions.BookReturnRequested,
                target: $"{borrowing.Book.Title}: {borrowing.User.UserName}",
                cancellationToken: cancellationToken);

            return BorrowingMapper.ToDto(borrowing, now, settings.PenaltyPerDay);
        }

        public Task<BorrowingDto?> ApproveReturnAsync(Guid id, string approverName, CancellationToken cancellationToken = default) =>
            CloseAsReturnedAsync(
                id, approverName, AuditActions.BookReturned,
                (borrowing, now) => borrowing.Return(borrowing.ReturnRequestedAtUtc ?? now, settings.PenaltyPerDay),
                cancellationToken);

        public Task<BorrowingDto?> ReturnFoundAsync(Guid id, string approverName, CancellationToken cancellationToken = default) =>
            CloseAsReturnedAsync(
                id, approverName, AuditActions.BookFound,
                (borrowing, now) => borrowing.ReturnFound(now, settings.PenaltyPerDay),
                cancellationToken);

        private async Task<BorrowingDto?> CloseAsReturnedAsync(
            Guid id, string approverName, string auditAction, Action<Borrowing, DateTime> close,
            CancellationToken cancellationToken)
        {
            Borrowing? borrowing = null;
            var now = DateTime.UtcNow;

            // The penalty monitor writes the same loan. Both sides run as one serializable step, so whichever saves second
            // is run again on what the first wrote, and the penalty frozen here stays.
            await unitOfWork.ExecuteSerializableAsync(async token =>
            {
                borrowing = await FindForUpdateAsync(id, token);
                if (borrowing is null)
                {
                    return;
                }

                close(borrowing, now);
                (await ReservationOfAsync(id, token))?.MarkReturned(approverName, now);
                await unitOfWork.SaveChangesAsync(token);
            }, cancellationToken);

            if (borrowing is null)
            {
                return null;
            }

            await audit.WriteAsync(
                auditAction,
                target: $"{borrowing.Book.Title}: {borrowing.User.UserName}",
                details: borrowing.PenaltyAmount > 0 ? $"Penalty {borrowing.PenaltyAmount:0.00}" : null,
                cancellationToken: cancellationToken);

            return BorrowingMapper.ToDto(borrowing, now, settings.PenaltyPerDay);
        }

        public async Task<BorrowingDto?> CloseForReimbursementAsync(
            Guid id, ChargeLoanRequest request, CancellationToken cancellationToken = default)
        {
            Borrowing? borrowing = null;
            PenaltyFee? fee = null;
            var now = DateTime.UtcNow;

            // Serializable, like ApproveReturnAsync: the penalty monitor writes the same loan.
            await unitOfWork.ExecuteSerializableAsync(async token =>
            {
                borrowing = await FindForUpdateAsync(id, token);
                if (borrowing is null)
                {
                    return;
                }

                borrowing.CloseForReimbursement(now, settings.PenaltyPerDay);
                (await ReservationOfAsync(id, token))?.MarkForReimbursement();

                fee = new PenaltyFee
                {
                    UserId = borrowing.UserId,
                    BookId = borrowing.BookId,
                    BorrowingId = borrowing.Id,
                    PenaltyAmount = request.Amount + borrowing.PenaltyAmount,
                    DateIssuedUtc = now,
                    Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim()
                };
                await unitOfWork.Repository<PenaltyFee>().AddAsync(fee, token);
                await unitOfWork.SaveChangesAsync(token);
            }, cancellationToken);

            if (borrowing is null)
            {
                return null;
            }

            await audit.WriteAsync(
                AuditActions.PenaltyFeeIssued,
                target: $"{borrowing.Book.Title}: {borrowing.User.UserName}",
                details: $"{borrowing.Book.Status}, fee {fee!.PenaltyAmount:0.00}",
                cancellationToken: cancellationToken);

            return BorrowingMapper.ToDto(borrowing, now, settings.PenaltyPerDay);
        }

        public async Task<IReadOnlyList<BorrowingDto>> RefreshPenaltiesAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var changed = new List<Borrowing>();

            // Serializable, like ApproveReturnAsync: a loan returned since it was read must not get a newer penalty.
            await unitOfWork.ExecuteSerializableAsync(async token =>
            {
                changed.Clear();
                var overdue = await WithRelations(unitOfWork.Repository<Borrowing>().Query(asNoTracking: false))
                    .Where(BorrowingRules.OpenOverdue(now))
                    .ToListAsync(token);

                foreach (var borrowing in overdue)
                {
                    var penalty = borrowing.CalculatePenalty(now, settings.PenaltyPerDay);
                    if (penalty != borrowing.PenaltyAmount)
                    {
                        borrowing.PenaltyAmount = penalty;
                        changed.Add(borrowing);
                    }
                }

                if (changed.Count > 0)
                {
                    await unitOfWork.SaveChangesAsync(token);
                }
            }, cancellationToken);

            return changed.Select(b => BorrowingMapper.ToDto(b, now, settings.PenaltyPerDay)).ToList();
        }

        private Task<Borrowing?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
            WithRelations(unitOfWork.Repository<Borrowing>().Query(asNoTracking: false)).FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

        // The reservation this loan came from, if it came from one.
        private Task<BookReservation?> ReservationOfAsync(Guid borrowingId, CancellationToken cancellationToken) =>
            unitOfWork.Repository<BookReservation>().Query(asNoTracking: false).FirstOrDefaultAsync(r => r.BorrowingId == borrowingId, cancellationToken);

        private static IQueryable<Borrowing> WithRelations(IQueryable<Borrowing> loans) =>
            loans.Include(b => b.Book).Include(b => b.User);

        public Task<PagedResult<BorrowingDto>> GetPageAsync(
            string requesterId, bool allUsers, LoanPageQuery query, CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var loans = WithRelations(unitOfWork.Repository<Borrowing>().Query());

            if (!allUsers)
            {
                loans = loans.Where(b => b.UserId == requesterId);
            }

            if (query.Returned is { } returned)
            {
                // A loan closed with a fee is listed with the fees, not as a return.
                loans = returned
                    ? loans.Where(b => b.ReturnedAtUtc != null && !b.ClosedForReimbursement)
                    : loans.Where(b => b.ReturnedAtUtc == null);
            }

            if (query.Late is { } late)
            {
                loans = late ? loans.Where(BorrowingRules.Overdue(now)) : loans.Where(b => (b.ReturnedAtUtc ?? now) <= b.DueAtUtc);
            }

            if (query.Term is { } term)
            {
                loans = loans.Where(b => b.Book.Title.ToLower().Contains(term));
            }

            var sorts = new ColumnSorts<Borrowing>(rows => rows.OrderByDescending(b => b.BorrowedAtUtc))
                .Add("bookTitle", b => b.Book.Title)
                .Add("borrowedAtUtc", b => b.BorrowedAtUtc)
                .Add("dueAtUtc", b => b.DueAtUtc)
                .Add("returnedAtUtc", b => b.ReturnedAtUtc)
                // How long past due; nothing for a loan that is on time.
                .Add("overdueDays", b => (b.ReturnedAtUtc ?? now) > b.DueAtUtc ? (b.ReturnedAtUtc ?? now) - b.DueAtUtc : TimeSpan.Zero);

            // A returned loan's penalty is stored; an open one grows with the time it is late.
            if (query.Returned == true)
            {
                sorts.Add("penaltyAmount", b => b.PenaltyAmount);
            }
            else
            {
                sorts.Add("penaltyAmount", b => (b.ReturnedAtUtc ?? now) > b.DueAtUtc ? (b.ReturnedAtUtc ?? now) - b.DueAtUtc : TimeSpan.Zero);
            }

            return loans.ToPageAsync(
                query, sorts, b => b.Id, b => BorrowingMapper.ToDto(b, now, settings.PenaltyPerDay), cancellationToken);
        }
    }
}
