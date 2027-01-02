using LibraryManagementSystem.Server.Dtos.Announcements;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.Announcements.Interfaces
{
    public interface IAnnouncementService
    {
        // Newest first.
        Task<IReadOnlyList<AnnouncementDto>> GetAllAsync(CancellationToken cancellationToken = default);

        // The newest announcements meant for the whole library (no floor), at most `count`. Shown to visitors who are not signed in.
        Task<IReadOnlyList<AnnouncementDto>> GetLatestForEveryoneAsync(int count, CancellationToken cancellationToken = default);

        Task<AnnouncementDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        // Throws KeyNotFoundException when a floor is given and does not exist.
        Task<AnnouncementDto> CreateAsync(AnnouncementRequest request, CancellationToken cancellationToken = default);

        // Returns null when the announcement does not exist; throws KeyNotFoundException like CreateAsync.
        Task<AnnouncementDto?> UpdateAsync(Guid id, AnnouncementRequest request, CancellationToken cancellationToken = default);

        // Returns false when the announcement does not exist.
        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<AnnouncementDto>> GetPageAsync(AnnouncementPageQuery query, CancellationToken cancellationToken = default);
    }
}
