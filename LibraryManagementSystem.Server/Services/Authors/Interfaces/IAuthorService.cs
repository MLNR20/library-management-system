using LibraryManagementSystem.Server.Dtos.Authors;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.Authors.Interfaces
{
    public interface IAuthorService
    {
        Task<IReadOnlyList<AuthorDto>> GetAllAsync(CancellationToken cancellationToken = default);

        Task<AuthorDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        Task<AuthorDto> CreateAsync(AuthorRequest request, CancellationToken cancellationToken = default);

        // Returns null when the author does not exist.
        Task<AuthorDto?> UpdateAsync(Guid id, AuthorRequest request, CancellationToken cancellationToken = default);

        // Returns false when the author does not exist.
        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<AuthorDto>> GetPageAsync(PageQuery query, CancellationToken cancellationToken = default);
    }
}
