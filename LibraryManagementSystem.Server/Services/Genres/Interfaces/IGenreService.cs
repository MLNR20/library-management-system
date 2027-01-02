using LibraryManagementSystem.Server.Dtos.Genres;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.Genres.Interfaces
{
    public interface IGenreService
    {
        Task<IReadOnlyList<GenreDto>> GetAllAsync(CancellationToken cancellationToken = default);

        Task<GenreDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        Task<GenreDto> CreateAsync(GenreRequest request, CancellationToken cancellationToken = default);

        // Returns null when the genre does not exist.
        Task<GenreDto?> UpdateAsync(Guid id, GenreRequest request, CancellationToken cancellationToken = default);

        // Returns false when the genre does not exist; throws InvalidOperationException while books still use it.
        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<GenreDto>> GetPageAsync(PageQuery query, CancellationToken cancellationToken = default);
    }
}
