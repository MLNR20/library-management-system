using LibraryManagementSystem.Server.Dtos.Genres;

namespace LibraryManagementSystem.Server.Services.Genres.Interfaces
{
    public interface IGenrePopularityService
    {
        // The most borrowed genre first; ties in name order. A genre nobody has borrowed from is left out.
        Task<IReadOnlyList<GenrePopularityDto>> GetAsync(CancellationToken cancellationToken = default);
    }
}
