using LibraryManagementSystem.Server.Dtos.News;

namespace LibraryManagementSystem.Server.Services.News.Interfaces
{
    public interface IFaqService
    {
        /// <summary>In display order: lowest position first, then oldest.</summary>
        Task<IReadOnlyList<FaqDto>> GetAllAsync(CancellationToken cancellationToken = default);

        Task<FaqDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        Task<FaqDto> CreateAsync(FaqRequest request, CancellationToken cancellationToken = default);

        Task<FaqDto?> UpdateAsync(Guid id, FaqRequest request, CancellationToken cancellationToken = default);

        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    }
}
