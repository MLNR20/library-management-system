using System.ComponentModel.DataAnnotations;
using LibraryManagementSystem.Server.Data;

namespace LibraryManagementSystem.Server.Models
{
    public enum SubscriptionStatus
    {
        // Paid up: counts while the expiry date is still ahead.
        Active,

        // The expiry date passed without a renewal.
        Expired,

        // Ended early, by the member or by staff.
        Cancelled
    }

    // A user's library subscription. A user account has at most one, and a subscription belongs to exactly one account
    // (one-to-one: the UserId column is unique). Renewing means moving ExpiresAtUtc on and setting the status back to Active.
    public class Subscription : BaseEntity
    {
        [Required]
        [StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;

        // When the subscription runs out. A new one runs for a month.
        public DateTime ExpiresAtUtc { get; set; } = DefaultExpiry(DateTime.UtcNow);

        public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;

        // One calendar month from the moment it starts (31 January becomes the last day of February).
        public static DateTime DefaultExpiry(DateTime startUtc) => startUtc.AddMonths(1);

        // A new, active subscription for a user who has just joined. Its UserId is filled in when it is saved together
        // with the user (see ApplicationUser.StartSubscription).
        public static Subscription Start(DateTime nowUtc) => new() { ExpiresAtUtc = DefaultExpiry(nowUtc), Status = SubscriptionStatus.Active };

        // The status alone goes stale when the date passes with nobody updating it, so a check reads both.
        public bool IsActive(DateTime nowUtc) => Status == SubscriptionStatus.Active && ExpiresAtUtc > nowUtc;
    }
}
