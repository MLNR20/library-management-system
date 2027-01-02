using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Announcements;
using LibraryManagementSystem.Server.Services.Announcements.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Controllers
{
    // Every action needs a valid JWT (anonymous callers get 401) except GET latest.
    [ApiController]
    [Authorize]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/announcements")]
    public class AnnouncementsController(IAnnouncementService announcements) : ControllerBase
    {
        [HttpGet("page")]
        public async Task<ActionResult<PagedResult<AnnouncementDto>>> GetPage(
            [FromQuery] AnnouncementPageQuery query, CancellationToken cancellationToken) =>
            Ok(await announcements.GetPageAsync(query, cancellationToken));

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<AnnouncementDto>>> GetAll(CancellationToken cancellationToken) =>
            Ok(await announcements.GetAllAsync(cancellationToken));

        // Open to anyone (the landing page shows it): only library-wide announcements, newest three, read-only.
        [HttpGet("latest")]
        [AllowAnonymous]
        public async Task<ActionResult<IReadOnlyList<AnnouncementDto>>> GetLatest(CancellationToken cancellationToken) =>
            Ok(await announcements.GetLatestForEveryoneAsync(3, cancellationToken));

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<AnnouncementDto>> GetById(Guid id, CancellationToken cancellationToken)
        {
            var announcement = await announcements.GetByIdAsync(id, cancellationToken);

            return announcement is null ? NotFound() : Ok(announcement);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPost]
        public async Task<ActionResult<AnnouncementDto>> Create(AnnouncementRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var announcement = await announcements.CreateAsync(request, cancellationToken);

                return CreatedAtAction(nameof(GetById), new { id = announcement.Id }, announcement);
            }
            catch (KeyNotFoundException ex)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: ex.Message);
            }
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<AnnouncementDto>> Update(Guid id, AnnouncementRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var announcement = await announcements.UpdateAsync(id, request, cancellationToken);

                return announcement is null ? NotFound() : Ok(announcement);
            }
            catch (KeyNotFoundException ex)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: ex.Message);
            }
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
            await announcements.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
    }
}
