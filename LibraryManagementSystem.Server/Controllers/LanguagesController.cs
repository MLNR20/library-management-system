using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Languages;
using LibraryManagementSystem.Server.Services.Languages.Interfaces;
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
    [Route("api/v{version:apiVersion}/languages")]
    public class LanguagesController(ILanguageService languages) : ControllerBase
    {
        [HttpGet("page")]
        public async Task<ActionResult<PagedResult<LanguageDto>>> GetPage(
            [FromQuery] PageQuery query, CancellationToken cancellationToken) =>
            Ok(await languages.GetPageAsync(query, cancellationToken));

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<LanguageDto>>> GetAll(CancellationToken cancellationToken) =>
            Ok(await languages.GetAllAsync(cancellationToken));

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<LanguageDto>> GetById(Guid id, CancellationToken cancellationToken)
        {
            var language = await languages.GetByIdAsync(id, cancellationToken);

            return language is null ? NotFound() : Ok(language);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPost]
        public async Task<ActionResult<LanguageDto>> Create(LanguageRequest request, CancellationToken cancellationToken)
        {
            var language = await languages.CreateAsync(request, cancellationToken);

            return CreatedAtAction(nameof(GetById), new { id = language.Id }, language);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<LanguageDto>> Update(Guid id, LanguageRequest request, CancellationToken cancellationToken)
        {
            var language = await languages.UpdateAsync(id, request, cancellationToken);

            return language is null ? NotFound() : Ok(language);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
            await languages.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
    }
}
