using LibraryManagementSystem.Server.Dtos.Borrowings;
using LibraryManagementSystem.Server.Dtos.Penalties;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.Borrowings.Interfaces
{
    public interface IBorrowingService
    {
        // Newest first, at most 500. Administrators (allUsers) see everyone's loans, optionally narrowed to one userId;
        // everyone else only ever gets their own and userId is ignored.
        Task<IReadOnlyList<BorrowingDto>> GetAsync(
            string requesterId, bool allUsers, string? userId, BorrowingFilter filter, CancellationToken cancellationToken = default);

        // Lends the book to request.UserId, or to the requester when that is empty. Throws KeyNotFoundException when the
        // book or user does not exist, and BorrowingException when the user is not an active Student/Visitor or the
        // book is not active (available).
        Task<BorrowingDto> BorrowAsync(string requesterId, BorrowRequest request, CancellationToken cancellationToken = default);

        // The borrower (or staff for them) says the book is back; the book becomes ReturnPending and a librarian must approve.
        // Returns null when the loan does not exist. Throws UnauthorizedAccessException when a non-staff user asks for
        // someone else's loan, and BorrowingException when it was already returned or already requested.
        Task<BorrowingDto?> RequestReturnAsync(Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default);

        // A librarian approves the return: the loan closes, the penalty freezes (as of the request, so waiting for the
        // librarian costs the borrower nothing) and the book is available again. Staff may also take a book back that
        // was never requested. Returns null when the loan does not exist; BorrowingException when already returned.
        Task<BorrowingDto?> ApproveReturnAsync(Guid id, string approverName, CancellationToken cancellationToken = default);

        // Recalculates the penalty of every open overdue loan and returns the ones whose amount changed.
        // Records that a book marked lost or damaged came back in good condition. Null when there is no such loan.
        Task<BorrowingDto?> ReturnFoundAsync(Guid id, string approverName, CancellationToken cancellationToken = default);

        // Closes a loan of a lost or damaged book and issues the borrower a penalty fee. Null when there is no such loan.
        Task<BorrowingDto?> CloseForReimbursementAsync(Guid id, ChargeLoanRequest request, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<BorrowingDto>> RefreshPenaltiesAsync(CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<BorrowingDto>> GetPageAsync(string requesterId, bool allUsers, LoanPageQuery query, CancellationToken cancellationToken = default);
    }
}
