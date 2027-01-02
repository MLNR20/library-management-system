using LibraryManagementSystem.Server.Dtos.News;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.News.Interfaces
{
    public interface INewsService
    {
        /// <summary>Newest first; <paramref name="take"/> limits how many (all when null).</summary>
        Task<IReadOnlyList<NewsPostDto>> GetAllAsync(int? take = null, CancellationToken cancellationToken = default);

        Task<NewsPostDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <exception cref="KeyNotFoundException">The named cover image was never uploaded.</exception>
        Task<NewsPostDto> CreateAsync(NewsPostRequest request, CancellationToken cancellationToken = default);

        Task<NewsPostDto?> UpdateAsync(Guid id, NewsPostRequest request, CancellationToken cancellationToken = default);

        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<NewsPostDto>> GetPageAsync(PageQuery query, CancellationToken cancellationToken = default);
    }
}
