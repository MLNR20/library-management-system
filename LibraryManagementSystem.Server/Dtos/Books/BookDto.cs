using LibraryManagementSystem.Server.Dtos.Authors;
using LibraryManagementSystem.Server.Dtos.Languages;
using LibraryManagementSystem.Server.Dtos.Rows;
using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Dtos.Books
{
    public record BookDto(
        Guid Id,
        string Title,
        string Isbn,
        string? Edition,
        int Pages,
        BookStatus Status,
        DateOnly DateAcquired,
        Guid GenreId,
        string GenreName,
        IReadOnlyList<AuthorDto> Authors,
        IReadOnlyList<LanguageDto> Languages,
        IReadOnlyList<RowDto> Rows,
        // Changes with every save of the book; send it back with an update so a stale one is refused.
        uint Version,
        // Where the uploaded cover is served from; null when the book has none.
        string? CoverUrl);
}
