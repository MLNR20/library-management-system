using LibraryManagementSystem.Server.Dtos.Penalties;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.Penalties.Interfaces
{
    public interface IPenaltyFeeService
    {
        // Staff see every fee; everyone else sees their own.
        Task<IReadOnlyList<PenaltyFeeDto>> GetAsync(string requesterId, bool isStaff, CancellationToken cancellationToken = default);

        // Everyone who can borrow, for choosing whom a fee is against.
        Task<IReadOnlyList<FeeBorrowerDto>> GetBorrowersAsync(CancellationToken cancellationToken = default);

        // Throws KeyNotFoundException for an unknown user or book, BorrowingException for a user who cannot borrow.
        Task<PenaltyFeeDto> CreateAsync(CreatePenaltyFeeRequest request, CancellationToken cancellationToken = default);

        // Null when there is no such fee.
        Task<PenaltyFeeDto?> UpdateAsync(Guid id, UpdatePenaltyFeeRequest request, CancellationToken cancellationToken = default);

        // False when there is no such fee.
        Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        // Marks the fee cleared by this member of staff. Null when there is no such fee.
        Task<PenaltyFeeDto?> ResolveAsync(Guid id, string staffId, string? remarks, CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<PenaltyFeeDto>> GetPageAsync(string requesterId, bool isStaff, PenaltyFeePageQuery query, CancellationToken cancellationToken = default);
    }
}
