using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Dtos.Books
{
    public record BookRequest(
        string Title,
        string Isbn,
        string? Edition,
        int Pages,
        BookStatus Status,
        DateOnly DateAcquired,
        Guid GenreId,
        IReadOnlyList<Guid> AuthorIds,
        IReadOnlyList<Guid> LanguageIds,
        IReadOnlyList<Guid> RowIds,
        // For an update: the Version of the book as it was read. The update is refused if the book has been saved since.
        // Left out, the update is applied whatever the book looks like now.
        uint? Version = null,
        // The name returned by the cover upload; null means no uploaded cover.
        string? CoverFileName = null);
}
