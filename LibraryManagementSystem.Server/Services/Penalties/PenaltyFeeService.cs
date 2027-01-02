using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Penalties;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Audit.Interfaces;
using LibraryManagementSystem.Server.Services.Penalties.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Services.Shared;

namespace LibraryManagementSystem.Server.Services.Penalties
{
    public class PenaltyFeeService(
        IUnitOfWork unitOfWork, UserManager<ApplicationUser> users, IAuditService audit) : IPenaltyFeeService
    {
        public async Task<IReadOnlyList<PenaltyFeeDto>> GetAsync(
            string requesterId, bool isStaff, CancellationToken cancellationToken = default)
        {
            var fees = WithRelations(unitOfWork.Repository<PenaltyFee>().Query());
            if (!isStaff)
            {
                fees = fees.Where(f => f.UserId == requesterId);
            }

            // Unpaid first, and not capped: a fee that drops off the list could never be cleared.
            var all = await fees
                .OrderBy(f => f.Status == PenaltyFeeStatus.Cleared)
                .ThenByDescending(f => f.DateIssuedUtc)
                .ToListAsync(cancellationToken);

            return all.Select(ToDto).ToList();
        }

        public async Task<IReadOnlyList<FeeBorrowerDto>> GetBorrowersAsync(CancellationToken cancellationToken = default)
        {
            var borrowers = new Dictionary<string, ApplicationUser>();
            foreach (var role in AppRoles.Borrowers)
            {
                foreach (var user in await users.GetUsersInRoleAsync(role))
                {
                    borrowers[user.Id] = user;
                }
            }

            return borrowers.Values
                .OrderBy(u => u.UserName)
                .Select(u => new FeeBorrowerDto(u.Id, u.UserName ?? u.Id, $"{u.FirstName} {u.LastName}".Trim()))
                .ToList();
        }

        public async Task<PenaltyFeeDto> CreateAsync(CreatePenaltyFeeRequest request, CancellationToken cancellationToken = default)
        {
            var user = await users.FindByIdAsync(request.UserId)
                ?? throw new KeyNotFoundException($"User {request.UserId} was not found.");
            var roles = await users.GetRolesAsync(user);
            if (!roles.Any(role => AppRoles.Borrowers.Contains(role, StringComparer.OrdinalIgnoreCase)))
            {
                throw new BorrowingException($"Only a {AppRoles.Student} or {AppRoles.Visitor} can be charged a penalty fee.");
            }

            if (!await unitOfWork.Books.AnyAsync(b => b.Id == request.BookId, cancellationToken))
            {
                throw new KeyNotFoundException($"Book {request.BookId} was not found.");
            }

            var fee = new PenaltyFee
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                BookId = request.BookId,
                PenaltyAmount = request.Amount,
                DateIssuedUtc = DateTime.UtcNow,
                Remarks = Trimmed(request.Remarks)
            };
            await unitOfWork.Repository<PenaltyFee>().AddAsync(fee, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            var saved = await ReadAsync(fee.Id, cancellationToken);
            await AuditAsync(AuditActions.PenaltyFeeIssued, saved, cancellationToken);

            return ToDto(saved);
        }

        public async Task<PenaltyFeeDto?> UpdateAsync(
            Guid id, UpdatePenaltyFeeRequest request, CancellationToken cancellationToken = default)
        {
            var fee = await unitOfWork.Repository<PenaltyFee>().Query(asNoTracking: false)
                .FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
            if (fee is null)
            {
                return null;
            }

            fee.EnsureNotCleared();
            fee.PenaltyAmount = request.Amount;
            fee.Remarks = Trimmed(request.Remarks);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            var saved = await ReadAsync(id, cancellationToken);
            await AuditAsync(AuditActions.PenaltyFeeUpdated, saved, cancellationToken);

            return ToDto(saved);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var fee = await WithRelations(unitOfWork.Repository<PenaltyFee>().Query())
                .FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
            if (fee is null)
            {
                return false;
            }

            // Removed by a second, bare read, so the related user and book are not attached to the context with it.
            var tracked = await unitOfWork.Repository<PenaltyFee>().Query(asNoTracking: false)
                .FirstAsync(f => f.Id == id, cancellationToken);
            tracked.EnsureNotCleared();
            unitOfWork.Repository<PenaltyFee>().Remove(tracked);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await AuditAsync(AuditActions.PenaltyFeeDeleted, fee, cancellationToken);

            return true;
        }

        public async Task<PenaltyFeeDto?> ResolveAsync(
            Guid id, string staffId, string? remarks, CancellationToken cancellationToken = default)
        {
            PenaltyFee? fee = null;

            await unitOfWork.ExecuteSerializableAsync(async token =>
            {
                fee = await WithRelations(unitOfWork.Repository<PenaltyFee>().Query(asNoTracking: false))
                    .FirstOrDefaultAsync(f => f.Id == id, token);
                if (fee is null)
                {
                    return;
                }

                fee.Clear(staffId, DateTime.UtcNow, remarks);
                await unitOfWork.SaveChangesAsync(token);
            }, cancellationToken);

            if (fee is null)
            {
                return null;
            }

            await AuditAsync(AuditActions.PenaltyFeeCleared, fee, cancellationToken);

            // Read again so the answer carries the name of whoever cleared it.
            var saved = await ReadAsync(id, cancellationToken);

            return ToDto(saved);
        }

        private Task<PenaltyFee> ReadAsync(Guid id, CancellationToken cancellationToken) =>
            WithRelations(unitOfWork.Repository<PenaltyFee>().Query()).FirstAsync(f => f.Id == id, cancellationToken);

        private Task AuditAsync(string action, PenaltyFee fee, CancellationToken cancellationToken) => audit.WriteAsync(
            action,
            target: $"{fee.Book.Title}: {fee.User.UserName}",
            details: $"{fee.PenaltyAmount:0.00}",
            cancellationToken: cancellationToken);

        private static string? Trimmed(string? remarks) => string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();

        private static IQueryable<PenaltyFee> WithRelations(IQueryable<PenaltyFee> fees) =>
            fees.Include(f => f.Book).Include(f => f.User).Include(f => f.ClearedBy);

        private static PenaltyFeeDto ToDto(PenaltyFee fee) => new(
            fee.Id, fee.UserId, fee.User.UserName ?? fee.UserId, fee.BookId, fee.Book.Title, fee.PenaltyAmount, fee.Status,
            fee.DateIssuedUtc, fee.ClearedBy?.UserName, fee.ClearedDateUtc, fee.Remarks);

        public Task<PagedResult<PenaltyFeeDto>> GetPageAsync(
            string requesterId, bool isStaff, PenaltyFeePageQuery query, CancellationToken cancellationToken = default)
        {
            var fees = WithRelations(unitOfWork.Repository<PenaltyFee>().Query());
            if (!isStaff)
            {
                fees = fees.Where(f => f.UserId == requesterId);
            }

            if (query.Status is { } status)
            {
                fees = fees.Where(f => f.Status == status);
            }

            if (query.Term is { } term)
            {
                var statuses = Enum.GetValues<PenaltyFeeStatus>().Where(s => s.ToString().ToLowerInvariant().Contains(term)).ToList();

                fees = fees.Where(f =>
                    f.Book.Title.ToLower().Contains(term)
                    || f.User.UserName!.ToLower().Contains(term)
                    || (f.Remarks != null && f.Remarks.ToLower().Contains(term))
                    || statuses.Contains(f.Status));
            }

            // Unpaid first, as in the full list.
            var sorts = new ColumnSorts<PenaltyFee>(rows => rows
                    .OrderBy(f => f.Status == PenaltyFeeStatus.Cleared)
                    .ThenByDescending(f => f.DateIssuedUtc))
                .Add("userName", f => f.User.UserName)
                .Add("bookTitle", f => f.Book.Title)
                .Add("penaltyAmount", f => f.PenaltyAmount)
                .Add("status", f => f.Status == PenaltyFeeStatus.Unpaid)
                .Add("dateIssuedUtc", f => f.DateIssuedUtc)
                .Add("clearedDateUtc", f => f.ClearedDateUtc)
                .Add("remarks", f => f.Remarks ?? "");

            return fees.ToPageAsync(query, sorts, f => f.Id, ToDto, cancellationToken);
        }
    }
}
