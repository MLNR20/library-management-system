using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Subscriptions;

namespace LibraryManagementSystem.Server.Tests.Models
{
    public class SubscriptionTests
    {
        private static readonly DateTime Now = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);

        private static Subscription Expiring(DateTime expiresAt, SubscriptionStatus status = SubscriptionStatus.Active) =>
            new() { Id = Guid.NewGuid(), UserId = "student-1", ExpiresAtUtc = expiresAt, Status = status };

        // ---- The model ----

        [Fact]
        public void A_new_subscription_is_active_and_expires_in_a_month_by_default()
        {
            var before = DateTime.UtcNow;
            var subscription = new Subscription();
            var after = DateTime.UtcNow;

            Assert.Equal(SubscriptionStatus.Active, subscription.Status);
            Assert.InRange(subscription.ExpiresAtUtc, before.AddMonths(1), after.AddMonths(1));
        }

        [Fact]
        public void Start_runs_for_one_calendar_month_from_the_given_moment()
        {
            var subscription = Subscription.Start(Now);

            Assert.Equal(new DateTime(2027, 1, 2, 9, 0, 0, DateTimeKind.Utc), subscription.ExpiresAtUtc);
            Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        }

        [Fact]
        public void A_month_from_the_end_of_a_long_month_is_the_end_of_the_next_one()
        {
            Assert.Equal(new DateTime(2027, 2, 28, 0, 0, 0, DateTimeKind.Utc), Subscription.DefaultExpiry(new DateTime(2027, 1, 31, 0, 0, 0, DateTimeKind.Utc)));
        }

        [Fact]
        public void A_user_given_a_subscription_holds_it_both_ways()
        {
            var user = new ApplicationUser { Id = "student-1" };

            user.StartSubscription(Now);

            Assert.NotNull(user.Subscription);
            Assert.Equal(new DateTime(2027, 1, 2, 9, 0, 0, DateTimeKind.Utc), user.Subscription.ExpiresAtUtc);
        }

        [Theory]
        [InlineData(SubscriptionStatus.Active, 1, true)]
        [InlineData(SubscriptionStatus.Active, 0, false)]
        [InlineData(SubscriptionStatus.Active, -1, false)]
        [InlineData(SubscriptionStatus.Expired, 10, false)]
        [InlineData(SubscriptionStatus.Cancelled, 10, false)]
        public void Only_an_active_subscription_whose_date_is_ahead_counts(SubscriptionStatus status, int daysAhead, bool active)
        {
            Assert.Equal(active, Expiring(Now.AddDays(daysAhead), status).IsActive(Now));
        }

        // ---- The warning ----

        [Theory]
        [InlineData(30)]
        [InlineData(7)]
        [InlineData(1)]
        public void A_subscription_within_thirty_days_of_expiring_gets_a_warning(int daysLeft)
        {
            var subscription = Expiring(Now.AddDays(daysLeft));

            var warning = Notification.ForSubscription(subscription, Now, warnDays: 30);

            Assert.NotNull(warning);
            Assert.Equal(NotificationKind.SubscriptionExpiring, warning.Kind);
            Assert.Equal("student-1", warning.UserId);
            Assert.Equal(subscription.Id, warning.SubscriptionId);
            Assert.Null(warning.BorrowingId);
            Assert.Equal(DateOnly.FromDateTime(subscription.ExpiresAtUtc), warning.Day);
            Assert.Contains(daysLeft == 1 ? "expires tomorrow" : $"expires in {daysLeft} days", warning.Message);
            Assert.Null(warning.ReadAtUtc);
        }

        [Fact]
        public void No_warning_comes_more_than_thirty_days_ahead()
        {
            Assert.Null(Notification.ForSubscription(Expiring(Now.AddDays(31)), Now, warnDays: 30));
        }

        // The days left are the expiry date minus today's date, so what counts is the calendar, not the hours between.
        [Fact]
        public void The_days_left_are_the_expiry_date_minus_todays_date()
        {
            var lateEvening = new DateTime(2026, 12, 2, 23, 0, 0, DateTimeKind.Utc);

            // 29 hours' worth of days away, but 31 calendar days: outside the window.
            Assert.Null(Notification.ForSubscription(Expiring(new DateTime(2027, 1, 2, 0, 30, 0, DateTimeKind.Utc)), lateEvening, warnDays: 30));

            // Almost 31 days away, but 30 calendar days: inside it.
            var warning = Notification.ForSubscription(Expiring(new DateTime(2027, 1, 1, 23, 59, 0, DateTimeKind.Utc)), lateEvening, warnDays: 30);
            Assert.NotNull(warning);
            Assert.Contains("expires in 30 days", warning.Message);
        }

        [Fact]
        public void A_subscription_that_ends_later_today_is_warned_about_today()
        {
            var warning = Notification.ForSubscription(Expiring(Now.AddHours(5)), Now, warnDays: 30);

            Assert.NotNull(warning);
            Assert.Contains("expires today", warning.Message);
        }

        [Theory]
        [InlineData(SubscriptionStatus.Expired, 5)]
        [InlineData(SubscriptionStatus.Cancelled, 5)]
        [InlineData(SubscriptionStatus.Active, -1)]
        public void Nothing_is_warned_about_that_is_already_over(SubscriptionStatus status, int daysAhead)
        {
            Assert.Null(Notification.ForSubscription(Expiring(Now.AddDays(daysAhead), status), Now, warnDays: 30));
        }

        [Fact]
        public void A_narrower_window_warns_later()
        {
            var subscription = Expiring(Now.AddDays(20));

            Assert.Null(Notification.ForSubscription(subscription, Now, warnDays: 7));
            Assert.NotNull(Notification.ForSubscription(subscription, Now.AddDays(13), warnDays: 7));
        }

        // ---- The check that stops a request ----

        [Fact]
        public void An_active_subscription_lets_a_request_through()
        {
            Assert.Null(SubscriptionValidator.Problem(Expiring(Now.AddDays(5)), Now, "reserve a book"));
            Assert.True(SubscriptionValidator.IsActive(Expiring(Now.AddDays(5)), Now));
        }

        [Fact]
        public void No_subscription_stops_a_request()
        {
            var problem = SubscriptionValidator.Problem(null, Now, "reserve a book");

            Assert.Contains("do not have a subscription", problem);
            Assert.EndsWith("before you reserve a book.", problem);
            Assert.False(SubscriptionValidator.IsActive(null, Now));
        }

        [Fact]
        public void A_cancelled_subscription_stops_a_request()
        {
            Assert.Contains("was cancelled", SubscriptionValidator.Problem(Expiring(Now.AddDays(5), SubscriptionStatus.Cancelled), Now, "reserve a table"));
        }

        [Theory]
        [InlineData(SubscriptionStatus.Expired, 5)]
        [InlineData(SubscriptionStatus.Active, 0)]
        [InlineData(SubscriptionStatus.Active, -3)]
        public void An_expired_subscription_stops_a_request_and_says_when(SubscriptionStatus status, int daysAhead)
        {
            var subscription = Expiring(Now.AddDays(daysAhead), status);

            var problem = SubscriptionValidator.Problem(subscription, Now, "reserve a reading room");

            Assert.Contains("expired on " + subscription.ExpiresAtUtc.ToString("yyyy-MM-dd"), problem);
            Assert.EndsWith("before you reserve a reading room.", problem);
        }
    }
}
