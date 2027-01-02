using LibraryManagementSystem.Server.Dtos.Languages;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.Languages.Interfaces
{
    public interface ILanguageService
    {
        Task<IReadOnlyList<LanguageDto>> GetAllAsync(CancellationToken cancellationToken = default);

        Task<LanguageDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        Task<LanguageDto> CreateAsync(LanguageRequest request, CancellationToken cancellationToken = default);

        // Returns null when the language does not exist.
        Task<LanguageDto?> UpdateAsync(Guid id, LanguageRequest request, CancellationToken cancellationToken = default);

        // Returns false when the language does not exist.
        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<LanguageDto>> GetPageAsync(PageQuery query, CancellationToken cancellationToken = default);
    }
}
