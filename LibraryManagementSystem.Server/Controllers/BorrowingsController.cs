using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Borrowings;
using LibraryManagementSystem.Server.Dtos.Penalties;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Borrowings.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Controllers
{
    // Students and visitors borrow for themselves and ask to return; librarians and administrators see every loan and approve
    // returns. Administrators may also lend for anyone.
    // Whether the borrower may borrow at all (active, Student/Visitor role) is enforced by the Borrowing model.
    [ApiController]
    [Authorize]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/borrowings")]
    public class BorrowingsController(
        IBorrowingService borrowings, IBorrowingNotifier notifier, ILoanInsightsService insights) : ControllerBase
    {
        [HttpGet("page")]
        public async Task<ActionResult<PagedResult<BorrowingDto>>> GetPage(
            [FromQuery] LoanPageQuery query, CancellationToken cancellationToken) =>
            Ok(await borrowings.GetPageAsync(CurrentUserId(), IsStaff(), query, cancellationToken));

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<BorrowingDto>>> GetAll(
            [FromQuery] BorrowingFilter filter, [FromQuery] string? userId, CancellationToken cancellationToken) =>
            Ok(await borrowings.GetAsync(CurrentUserId(), IsStaff(), userId, filter, cancellationToken));

        // For the staff dashboard: how many books were lent on each recent day, in the caller's own calendar.
        [HttpGet("daily")]
        [Authorize(Roles = AppRoles.Staff)]
        public async Task<ActionResult<IReadOnlyList<DailyLoanCountDto>>> GetDaily(
            CancellationToken cancellationToken,
            [FromQuery, Range(1, 90)] int days = 30,
            [FromQuery, Range(-840, 840)] int utcOffsetMinutes = 0) =>
            Ok(await insights.GetDailyLoansAsync(DateTime.UtcNow, days, utcOffsetMinutes, cancellationToken));

        // Loans that are overdue or about to be, for the staff to follow up.
        [HttpGet("due")]
        [Authorize(Roles = AppRoles.Staff)]
        public async Task<ActionResult<DueLoansDto>> GetDue(CancellationToken cancellationToken) =>
            Ok(await insights.GetDueLoansAsync(DateTime.UtcNow, cancellationToken));

        // Only how many of each, for the cards and the sidebar.
        [HttpGet("due/counts")]
        [Authorize(Roles = AppRoles.Staff)]
        public async Task<ActionResult<DueCountsDto>> GetDueCounts(CancellationToken cancellationToken) =>
            Ok(await insights.GetDueCountsAsync(DateTime.UtcNow, cancellationToken));

        [HttpPost]
        public async Task<ActionResult<BorrowingDto>> Borrow(BorrowRequest request, CancellationToken cancellationToken)
        {
            if (!IsAdministrator() && !string.IsNullOrWhiteSpace(request.UserId) && request.UserId != CurrentUserId())
            {
                return Forbid();
            }

            try
            {
                var borrowing = await borrowings.BorrowAsync(CurrentUserId(), request, cancellationToken);
                await notifier.BorrowingChangedAsync(borrowing, cancellationToken);

                return Ok(borrowing);
            }
            catch (KeyNotFoundException ex)
            {
                return Problem(statusCode: StatusCodes.Status404NotFound, detail: ex.Message);
            }
            catch (OutstandingPenaltyException ex)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: ex.Message, type: OutstandingPenaltyException.ProblemType);
            }
            catch (BorrowingException ex)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: ex.Message);
            }
        }

        // The borrower says the book is back. It is not returned until a librarian approves (approve-return).
        [HttpPost("{id:guid}/return")]
        public Task<ActionResult<BorrowingDto>> RequestReturn(Guid id, CancellationToken cancellationToken) =>
            RunAsync(() => borrowings.RequestReturnAsync(id, CurrentUserId(), IsStaff(), cancellationToken));

        [HttpPost("{id:guid}/approve-return")]
        [Authorize(Roles = AppRoles.Staff)]
        public Task<ActionResult<BorrowingDto>> ApproveReturn(Guid id, CancellationToken cancellationToken) =>
            RunAsync(() => borrowings.ApproveReturnAsync(id, CurrentUserName(), cancellationToken));

        // A book marked lost or damaged came back in good condition: closes the loan as a return, with no fee.
        [HttpPost("{id:guid}/found")]
        [Authorize(Roles = AppRoles.Staff)]
        public Task<ActionResult<BorrowingDto>> ReturnFound(Guid id, CancellationToken cancellationToken) =>
            RunAsync(() => borrowings.ReturnFoundAsync(id, CurrentUserName(), cancellationToken));

        // The book was lost or damaged while on loan: closes the loan and issues a penalty fee to the borrower.
        [HttpPost("{id:guid}/charge")]
        [Authorize(Roles = AppRoles.Staff)]
        public Task<ActionResult<BorrowingDto>> Charge(Guid id, ChargeLoanRequest request, CancellationToken cancellationToken) =>
            RunAsync(() => borrowings.CloseForReimbursementAsync(id, request, cancellationToken));

        private async Task<ActionResult<BorrowingDto>> RunAsync(Func<Task<BorrowingDto?>> action)
        {
            try
            {
                var borrowing = await action();
                if (borrowing is null)
                {
                    return NotFound();
                }

                await notifier.BorrowingChangedAsync(borrowing);

                return Ok(borrowing);
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
            catch (BorrowingException ex)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: ex.Message);
            }
        }

        private bool IsAdministrator() => User.IsInRole(AppRoles.Administrator);

        private bool IsStaff() => IsAdministrator() || User.IsInRole(AppRoles.Librarian);

        private string CurrentUserName() =>
            User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("unique_name") ?? CurrentUserId();

        private string CurrentUserId() =>
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")
            ?? throw new InvalidOperationException("The token has no user id.");
    }
}
