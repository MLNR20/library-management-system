using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.Reservations.Interfaces
{
    public interface IStudyTableService
    {
        // Staff see every table; everyone else only the ones in service.
        Task<IReadOnlyList<StudyTableDto>> GetAllAsync(bool includeInactive, CancellationToken cancellationToken = default);

        // Create and update throw KeyNotFoundException when request.SectionId does not exist and StudyTableException when
        // that section is not a reading room. Update also throws it when moving the table would double book it.
        Task<StudyTableDto> CreateAsync(StudyTableRequest request, CancellationToken cancellationToken = default);

        Task<StudyTableDto?> UpdateAsync(Guid id, StudyTableRequest request, CancellationToken cancellationToken = default);

        // Throws InvalidOperationException while the table has reservations (take it out of service instead).
        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<StudyTableDto>> GetPageAsync(TablePageQuery query, bool includeInactive, CancellationToken cancellationToken = default);
    }
}
