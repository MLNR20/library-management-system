using Asp.Versioning;
using LibraryManagementSystem.Server.Dtos.Books;
using LibraryManagementSystem.Server.Services.Books.Interfaces;
using LibraryManagementSystem.Server.Services.Exports;
using LibraryManagementSystem.Server.Services.Exports.Interfaces;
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
    [Route("api/v{version:apiVersion}/books")]
    public class BooksController(IBookService books, IBookExporterFactory exporterFactory) : ControllerBase
    {
        [HttpGet("page")]
        public async Task<ActionResult<PagedResult<BookDto>>> GetPage(
            [FromQuery] BookPageQuery query, CancellationToken cancellationToken) =>
            Ok(await books.GetPageAsync(query, cancellationToken));

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<BookDto>>> GetAll(CancellationToken cancellationToken) =>
            Ok(await books.GetAllAsync(cancellationToken));

        // GET api/v1/books/export?format=csv|pdf downloads the whole catalogue in the chosen format.
        [HttpGet("export")]
        public async Task<IActionResult> Export([FromQuery] ExportFormat format, CancellationToken cancellationToken)
        {
            IBookExporter exporter;
            try
            {
                exporter = exporterFactory.Create(format);
            }
            catch (NotSupportedException ex)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: ex.Message);
            }

            var catalogue = await books.GetAllAsync(cancellationToken);

            return File(exporter.Export(catalogue), exporter.ContentType, $"books-{DateTime.UtcNow:yyyyMMdd}.{exporter.FileExtension}");
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<BookDto>> GetById(Guid id, CancellationToken cancellationToken)
        {
            var book = await books.GetByIdAsync(id, cancellationToken);

            return book is null ? NotFound() : Ok(book);
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPost]
        public async Task<ActionResult<BookDto>> Create(BookRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var book = await books.CreateAsync(request, cancellationToken);

                return CreatedAtAction(nameof(GetById), new { id = book.Id }, book);
            }
            catch (KeyNotFoundException ex)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: ex.Message);
            }
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<BookDto>> Update(Guid id, BookRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var book = await books.UpdateAsync(id, request, cancellationToken);

                return book is null ? NotFound() : Ok(book);
            }
            catch (KeyNotFoundException ex)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, detail: ex.Message);
            }
        }

        [Authorize(Roles = AppRoles.Staff)]
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
            await books.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
    }
}
