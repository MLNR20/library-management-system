using LibraryManagementSystem.Server.Dtos.Genres;

namespace LibraryManagementSystem.Server.Services.Genres.Interfaces
{
    public interface IGenrePopularityService
    {
        // The most borrowed genre first; ties in name order. A genre nobody has borrowed from is left out.
        // With sinceUtc only loans opened since then count; without it, every loan.
        Task<IReadOnlyList<GenrePopularityDto>> GetAsync(DateTime? sinceUtc = null, CancellationToken cancellationToken = default);
    }
}
