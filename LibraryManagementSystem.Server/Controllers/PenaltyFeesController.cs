using System.Security.Claims;
using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Penalties;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Penalties.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Controllers
{
    // Borrowers see their own fees and nothing else; librarians and administrators see every fee and create, edit, delete
    // and clear them. Closing a lost or damaged loan also issues one (POST api/v1/borrowings/{id}/charge).
    [ApiController]
    [Authorize]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/penalty-fees")]
    public class PenaltyFeesController(IPenaltyFeeService fees) : ControllerBase
    {
        // mine=true narrows staff to their own fees too, for the readers' view.
        [HttpGet("page")]
        public async Task<ActionResult<PagedResult<PenaltyFeeDto>>> GetPage(
            [FromQuery] PenaltyFeePageQuery query, CancellationToken cancellationToken) =>
            Ok(await fees.GetPageAsync(CurrentUserId(), IsStaff() && !query.Mine, query, cancellationToken));

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<PenaltyFeeDto>>> GetAll(
            CancellationToken cancellationToken, [FromQuery] bool mine = false) =>
            Ok(await fees.GetAsync(CurrentUserId(), IsStaff() && !mine, cancellationToken));

        [HttpGet("borrowers")]
        [Authorize(Roles = AppRoles.Staff)]
        public async Task<ActionResult<IReadOnlyList<FeeBorrowerDto>>> GetBorrowers(CancellationToken cancellationToken) =>
            Ok(await fees.GetBorrowersAsync(cancellationToken));

        [HttpPost]
        [Authorize(Roles = AppRoles.Staff)]
        public async Task<ActionResult<PenaltyFeeDto>> Create(CreatePenaltyFeeRequest request, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await fees.CreateAsync(request, cancellationToken));
            }
            catch (KeyNotFoundException ex)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: ex.Message);
            }
            catch (BorrowingException ex)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: ex.Message);
            }
        }

        [HttpPut("{id:guid}")]
        [Authorize(Roles = AppRoles.Staff)]
        public async Task<ActionResult<PenaltyFeeDto>> Update(
            Guid id, UpdatePenaltyFeeRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var fee = await fees.UpdateAsync(id, request, cancellationToken);

                return fee is null ? NotFound() : Ok(fee);
            }
            catch (BorrowingException ex)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: ex.Message);
            }
        }

        [HttpDelete("{id:guid}")]
        [Authorize(Roles = AppRoles.Staff)]
        public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
        {
            try
            {
                return await fees.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
            }
            catch (BorrowingException ex)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: ex.Message);
            }
        }

        [HttpPost("{id:guid}/resolve")]
        [Authorize(Roles = AppRoles.Staff)]
        public async Task<ActionResult<PenaltyFeeDto>> Resolve(
            Guid id, ResolvePenaltyFeeRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var fee = await fees.ResolveAsync(id, CurrentUserId(), request.Remarks, cancellationToken);

                return fee is null ? NotFound() : Ok(fee);
            }
            catch (BorrowingException ex)
            {
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: ex.Message);
            }
        }

        private bool IsStaff() => User.IsInRole(AppRoles.Administrator) || User.IsInRole(AppRoles.Librarian);

        private string CurrentUserId() =>
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")
            ?? throw new InvalidOperationException("The token has no user id.");
    }
}
