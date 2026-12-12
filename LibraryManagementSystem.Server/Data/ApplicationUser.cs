using LibraryManagementSystem.Server.Models;
using Microsoft.AspNetCore.Identity;

namespace LibraryManagementSystem.Server.Data
{
    public class ApplicationUser : IdentityUser
    {
        // The user's subscription, if they have one: at most one per account.
        public Subscription? Subscription { get; set; }

        // Gives a user who is about to be created a one-month subscription. Set before UserManager.CreateAsync, the
        // subscription is saved in the same step as the user, so neither can exist without the other.
        public void StartSubscription(DateTime nowUtc) => Subscription = Models.Subscription.Start(nowUtc);

        // Deactivated users keep their history but cannot borrow books.
        public bool IsActive { get; set; } = true;

        // Shown on the welcome card. Accounts made before names existed have both empty.
        public string FirstName { get; set; } = string.Empty;

        public string LastName { get; set; } = string.Empty;
    }
}
