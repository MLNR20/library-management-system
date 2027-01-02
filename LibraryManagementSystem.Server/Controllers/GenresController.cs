using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Genres;
using LibraryManagementSystem.Server.Services.Genres.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Controllers
{
    // Every action needs a valid JWT; anonymous callers get 401.
    [ApiController]
    [Authorize]
    [ApiVersion(1.0)]
    [Route("api/v{version:apiVersion}/genres")]
    public class GenresController(IGenreService genres, IGenrePopularityService popularity) : ControllerBase
    {
        [HttpGet("page")]
        public async Task<ActionResult<PagedResult<GenreDto>>> GetPage(
            [FromQuery] PageQuery query, CancellationToken cancellationToken) =>
            Ok(await genres.GetPageAsync(query, cancellationToken));

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<GenreDto>>> GetAll(CancellationToken cancellationToken) =>
            Ok(await genres.GetAllAsync(cancellationToken));

        // For the staff dashboard: genres ranked by how often their books are borrowed.
        [Authorize(Roles = AppRoles.Staff)]
        [HttpGet("popularity")]
        public async Task<ActionResult<IReadOnlyList<GenrePopularityDto>>> GetPopularity(
            CancellationToken cancellationToken, [FromQuery, Range(1, 3650)] int? days = null) =>
            Ok(await popularity.GetAsync(days is { } recent ? DateTime.UtcNow.AddDays(-recent) : null, cancellationToken));

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<GenreDto>> GetById(Guid id, CancellationToken cancellationToken)
        {
            var genre = await genres.GetByIdAsync(id, cancellationToken);

            return genre is null ? NotFound() : Ok(genre);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPost]
        public async Task<ActionResult<GenreDto>> Create(GenreRequest request, CancellationToken cancellationToken)
        {
            var genre = await genres.CreateAsync(request, cancellationToken);

            return CreatedAtAction(nameof(GetById), new { id = genre.Id }, genre);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<GenreDto>> Update(Guid id, GenreRequest request, CancellationToken cancellationToken)
        {
            var genre = await genres.UpdateAsync(id, request, cancellationToken);

            return genre is null ? NotFound() : Ok(genre);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
        {
            try
            {
                return await genres.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
            }
            catch (InvalidOperationException ex)
            {
                // The genre is still referenced by books.
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: ex.Message);
            }
        }
    }
}
