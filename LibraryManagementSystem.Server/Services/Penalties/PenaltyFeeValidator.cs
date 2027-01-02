using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;

namespace LibraryManagementSystem.Server.Services.Penalties
{
    // The one rule that freezes an account's lending: no new hold or loan while any fee is uncleared.
    public static class PenaltyFeeValidator
    {
        public static async Task EnsureNoneOutstandingAsync(
            this IUnitOfWork unitOfWork, string userId, CancellationToken cancellationToken = default)
        {
            if (await unitOfWork.Repository<PenaltyFee>()
                .AnyAsync(f => f.UserId == userId && f.Status != PenaltyFeeStatus.Cleared, cancellationToken))
            {
                throw new OutstandingPenaltyException();
            }
        }
    }
}
