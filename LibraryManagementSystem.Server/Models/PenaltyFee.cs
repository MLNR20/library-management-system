using System.ComponentModel.DataAnnotations;
using LibraryManagementSystem.Server.Data;

namespace LibraryManagementSystem.Server.Models
{
    public enum PenaltyFeeStatus
    {
        // Still owed: the borrower cannot reserve or borrow.
        Unpaid,

        // A librarian recorded that it was paid or the book replaced.
        Cleared
    }

    // What a borrower owes for a book. Closing a lost or damaged loan issues one (at most one per loan); staff can also
    // enter one by hand, with no loan behind it.
    public class PenaltyFee : BaseEntity
    {
        public const int RemarksMaxLength = 500;

        public const decimal MaxAmount = 1_000_000m;

        // The borrower, named as on Borrowing. Students and visitors, not employees.
        [Required]
        [StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;

        public Guid BookId { get; set; }

        public Book Book { get; set; } = null!;

        // Null for a fee entered by hand.
        public Guid? BorrowingId { get; set; }

        public Borrowing? Borrowing { get; set; }

        public decimal PenaltyAmount { get; set; }

        public PenaltyFeeStatus Status { get; set; } = PenaltyFeeStatus.Unpaid;

        public DateTime DateIssuedUtc { get; set; }

        // The librarian or administrator who cleared it.
        [StringLength(450)]
        public string? ClearedById { get; set; }

        public ApplicationUser? ClearedBy { get; set; }

        public DateTime? ClearedDateUtc { get; set; }

        [StringLength(RemarksMaxLength)]
        public string? Remarks { get; set; }

        // Optimistic concurrency token, like Book.RowVersion: two librarians cannot both clear it.
        [Timestamp]
        public uint RowVersion { get; set; }

        // Blank remarks leave the ones written when the fee was issued.
        // A cleared fee is a record of a settlement, so it can no longer be edited or deleted.
        public void EnsureNotCleared()
        {
            if (Status == PenaltyFeeStatus.Cleared)
            {
                throw new BorrowingException("This penalty fee has been cleared and can no longer be changed.");
            }
        }

        public void Clear(string clearedById, DateTime nowUtc, string? remarks)
        {
            if (Status == PenaltyFeeStatus.Cleared)
            {
                throw new BorrowingException("This penalty fee has already been cleared.");
            }

            Status = PenaltyFeeStatus.Cleared;
            ClearedById = clearedById;
            ClearedDateUtc = nowUtc;

            if (!string.IsNullOrWhiteSpace(remarks))
            {
                Remarks = remarks.Trim();
            }
        }
    }

    // The borrower owes a fee, so no new loan or hold. Controllers answer it with a problem type the client recognises.
    public class OutstandingPenaltyException()
        : BorrowingException("There are unpaid penalty fees on this account. Clear them all before reserving or borrowing a book.")
    {
        public const string ProblemType = "urn:lms:outstanding-penalty-fees";
    }
}
