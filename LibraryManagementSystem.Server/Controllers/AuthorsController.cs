using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Authors;
using LibraryManagementSystem.Server.Services.Authors.Interfaces;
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
    [Route("api/v{version:apiVersion}/authors")]
    public class AuthorsController(IAuthorService authors) : ControllerBase
    {
        [HttpGet("page")]
        public async Task<ActionResult<PagedResult<AuthorDto>>> GetPage(
            [FromQuery] PageQuery query, CancellationToken cancellationToken) =>
            Ok(await authors.GetPageAsync(query, cancellationToken));

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<AuthorDto>>> GetAll(CancellationToken cancellationToken) =>
            Ok(await authors.GetAllAsync(cancellationToken));

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<AuthorDto>> GetById(Guid id, CancellationToken cancellationToken)
        {
            var author = await authors.GetByIdAsync(id, cancellationToken);

            return author is null ? NotFound() : Ok(author);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPost]
        public async Task<ActionResult<AuthorDto>> Create(AuthorRequest request, CancellationToken cancellationToken)
        {
            var author = await authors.CreateAsync(request, cancellationToken);

            return CreatedAtAction(nameof(GetById), new { id = author.Id }, author);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<AuthorDto>> Update(Guid id, AuthorRequest request, CancellationToken cancellationToken)
        {
            var author = await authors.UpdateAsync(id, request, cancellationToken);

            return author is null ? NotFound() : Ok(author);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
            await authors.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
    }
}
