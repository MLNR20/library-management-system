using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Services.Subscriptions
{
    // One place that decides whether a user may submit a reservation request: only while they hold an active subscription.
    // The book, room and table reservation services all ask it before they file anything, and each turns the answer into
    // its own kind of refusal, so the rule and its wording cannot drift apart.
    public static class SubscriptionValidator
    {
        // Why this subscription does not allow a request, or null when it does. `action` finishes the sentence
        // "...before you ___", for example "reserve a book".
        public static string? Problem(Subscription? subscription, DateTime nowUtc, string action)
        {
            if (subscription is null)
            {
                return $"You do not have a subscription. Ask a librarian to set one up before you {action}.";
            }

            if (subscription.Status == SubscriptionStatus.Cancelled)
            {
                return $"Your subscription was cancelled. Ask a librarian to renew it before you {action}.";
            }

            // Expired by status, or by date when nothing has updated the status yet.
            if (!subscription.IsActive(nowUtc))
            {
                return $"Your subscription expired on {subscription.ExpiresAtUtc:yyyy-MM-dd}. Ask a librarian to renew it before you {action}.";
            }

            return null;
        }

        public static bool IsActive(Subscription? subscription, DateTime nowUtc) => Problem(subscription, nowUtc, string.Empty) is null;

        // The user's subscription, or null when they have none. Read-only.
        public static Task<Subscription?> FindAsync(this IUnitOfWork unitOfWork, string userId, CancellationToken cancellationToken = default) =>
            unitOfWork.Repository<Subscription>().Query().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
    }
}
