using System.ComponentModel.DataAnnotations;
using LibraryManagementSystem.Server.Data;

namespace LibraryManagementSystem.Server.Models
{
    public enum NotificationKind
    {
        // An open loan that falls due within the reminder window.
        DueSoon,

        // An open loan past its due date.
        Overdue,

        // An active subscription that runs out within the warning window.
        SubscriptionExpiring
    }

    // An in-app message to one user, about one loan (DueSoon, Overdue) or about their subscription (SubscriptionExpiring).
    // The reminder job writes at most one per loan, kind and day, and one warning per subscription and expiry date.
    public class Notification
    {
        public Guid Id { get; set; }

        [Required]
        [StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;

        // The loan a DueSoon or Overdue reminder is about; null for the other kinds.
        public Guid? BorrowingId { get; set; }

        public Borrowing? Borrowing { get; set; }

        // The subscription a SubscriptionExpiring warning is about; null for the other kinds.
        public Guid? SubscriptionId { get; set; }

        public Subscription? Subscription { get; set; }

        public NotificationKind Kind { get; set; }

        // What makes a reminder idempotent, together with BorrowingId (or SubscriptionId) and Kind. For a loan reminder it
        // is the UTC day the reminder was written for. For a subscription warning it is the day the subscription expires,
        // so the warning is written once, and a renewed subscription (a new expiry day) can be warned about again.
        public DateOnly Day { get; set; }

        [Required]
        [StringLength(500)]
        public string Message { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }

        // Null until the user has seen it.
        public DateTime? ReadAtUtc { get; set; }

        // The reminder a loan needs as of nowUtc, or null when it needs none: already returned, or not due within
        // dueSoonDays. Overdue uses the same rule as everywhere else (BorrowingRules). Loan.Book must be loaded.
        public static Notification? ForLoan(Borrowing loan, DateTime nowUtc, int dueSoonDays)
        {
            if (loan.IsReturned)
            {
                return null;
            }

            var title = loan.Book.Title;
            var day = DateOnly.FromDateTime(nowUtc);

            if (BorrowingRules.IsOverdue(loan, nowUtc))
            {
                var days = loan.OverdueDays(nowUtc);

                return Create(loan, NotificationKind.Overdue, day, nowUtc,
                    $"'{title}' was due on {loan.DueAtUtc:yyyy-MM-dd} and is {days} {Plural(days)} overdue. Please return it as soon as you can.");
            }

            if (loan.DueAtUtc <= nowUtc.AddDays(dueSoonDays))
            {
                var daysLeft = (int)Math.Ceiling((loan.DueAtUtc - nowUtc).TotalDays);
                var when = daysLeft <= 1 ? "within a day" : $"in {daysLeft} days";

                return Create(loan, NotificationKind.DueSoon, day, nowUtc,
                    $"'{title}' is due {when}, on {loan.DueAtUtc:yyyy-MM-dd}.");
            }

            return null;
        }

        // The warning an active subscription needs as of nowUtc, or null when it needs none: not active, already over, or
        // more than warnDays calendar days from expiring. The days left are the expiry date minus today's date, so a
        // subscription that expires later today has 0 left and a warning with "today".
        public static Notification? ForSubscription(Subscription subscription, DateTime nowUtc, int warnDays)
        {
            if (!subscription.IsActive(nowUtc))
            {
                return null;
            }

            var expiryDay = DateOnly.FromDateTime(subscription.ExpiresAtUtc);
            var daysLeft = expiryDay.DayNumber - DateOnly.FromDateTime(nowUtc).DayNumber;
            if (daysLeft > warnDays)
            {
                return null;
            }

            var when = daysLeft <= 0 ? "today" : daysLeft == 1 ? "tomorrow" : $"in {daysLeft} days";

            return new Notification
            {
                Id = Guid.NewGuid(),
                UserId = subscription.UserId,
                SubscriptionId = subscription.Id,
                Kind = NotificationKind.SubscriptionExpiring,
                Day = expiryDay,
                Message = $"Your subscription expires {when}, on {expiryDay:yyyy-MM-dd}. Ask a librarian to renew it to keep borrowing.",
                CreatedAtUtc = nowUtc
            };
        }

        public void MarkRead(DateTime nowUtc) => ReadAtUtc ??= nowUtc;

        private static Notification Create(Borrowing loan, NotificationKind kind, DateOnly day, DateTime nowUtc, string message) => new()
        {
            Id = Guid.NewGuid(),
            UserId = loan.UserId,
            BorrowingId = loan.Id,
            Kind = kind,
            Day = day,
            Message = message,
            CreatedAtUtc = nowUtc
        };

        private static string Plural(int days) => days == 1 ? "day" : "days";
    }
}
