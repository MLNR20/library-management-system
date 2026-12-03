namespace LibraryManagementSystem.Server.Dtos.Genres
{
    // How often a genre's books have been lent: every loan counts, whether the book is back or not.
    public record GenrePopularityDto(Guid GenreId, string GenreName, int BorrowCount);
}
