using System.Security.Claims;
using LibraryManagementSystem.Server.Controllers;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Dtos.BookReservations;
using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using LibraryManagementSystem.Server.Services.BookReservations;
using LibraryManagementSystem.Server.Services.Notifications;
using LibraryManagementSystem.Server.Services.Reservations;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Data
{
    // Subscriptions against a real PostgreSQL: the one-to-one link, creation at sign-up, the expiry warning job's service,
    // and the refusal of reservation requests from an account whose subscription is not active. See PostgresFactAttribute.
    public sealed class SubscriptionDatabaseTests : ThrowawayDatabaseTests
    {
        private static readonly DateTime Start = DateTime.UtcNow.Date.AddDays(7).AddHours(9);

        private readonly RecordingAudit audit = new();

        // ---- One user, one subscription ----

        [PostgresFact]
        public async Task A_user_saved_with_a_subscription_has_exactly_one_for_a_month()
        {
            var userId = await UserAsync("reader", withSubscription: true);

            await using var db = NewContext();
            var user = await db.Users.Include(u => u.Subscription).SingleAsync(u => u.Id == userId);
            var subscription = await db.Subscriptions.SingleAsync();
            Assert.Equal(subscription.Id, user.Subscription!.Id);
            Assert.Equal(userId, subscription.UserId);
            Assert.Equal(SubscriptionStatus.Active, subscription.Status);
            Assert.InRange(subscription.ExpiresAtUtc, DateTime.UtcNow.AddMonths(1).AddMinutes(-5), DateTime.UtcNow.AddMonths(1).AddMinutes(5));
        }

        [PostgresFact]
        public async Task A_second_subscription_for_the_same_user_is_refused_by_the_database()
        {
            var userId = await UserAsync("reader", withSubscription: true);

            await using var db = NewContext();
            db.Subscriptions.Add(new Subscription { UserId = userId });

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        [PostgresFact]
        public async Task Deleting_a_user_deletes_their_subscription()
        {
            var userId = await UserAsync("reader", withSubscription: true);

            await using (var db = NewContext())
            {
                db.Users.Remove(await db.Users.SingleAsync(u => u.Id == userId));
                await db.SaveChangesAsync();
            }

            await using var check = NewContext();
            Assert.Empty(await check.Subscriptions.ToListAsync());
        }

        private sealed class NoObjection : IRegistrationEmailCheck
        {
            public Task<string?> ProblemAsync(string email, CancellationToken cancellationToken = default) =>
                Task.FromResult<string?>(null);
        }

        // ---- Created at sign-up ----

        [PostgresFact]
        public async Task Registering_with_a_password_creates_the_users_subscription()
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var controller = AuthControllerFor(scope.ServiceProvider);

            var response = await controller.Register(
                new RegisterRequest("ada", "Ada", "Lovelace", "ada@example.test", "Passw0rd!x", "Passw0rd!x"), new NoObjection());

            Assert.Equal(StatusCodes.Status201Created, Assert.IsType<ObjectResult>(response).StatusCode);
            await using var db = NewContext();
            var user = await db.Users.Include(u => u.Subscription).SingleAsync(u => u.UserName == "ada");
            Assert.NotNull(user.Subscription);
            Assert.Equal(SubscriptionStatus.Active, user.Subscription.Status);
            Assert.True(user.Subscription.ExpiresAtUtc > DateTime.UtcNow.AddDays(27));
        }

        [PostgresFact]
        public async Task A_registration_that_fails_leaves_no_subscription_behind()
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var controller = AuthControllerFor(scope.ServiceProvider);

            // Too short for the password rules.
            var response = await controller.Register(new RegisterRequest("ada", "Ada", "Lovelace", "ada@example.test", "x", "x"), new NoObjection());

            Assert.IsAssignableFrom<ObjectResult>(response);
            await using var db = NewContext();
            Assert.Empty(await db.Users.ToListAsync());
            Assert.Empty(await db.Subscriptions.ToListAsync());
        }

        [PostgresFact]
        public async Task Signing_up_with_google_creates_the_users_subscription_once()
        {
            var identity = new ExternalIdentity("google", "key-1", "grace@example.test", EmailVerified: true, Name: "Grace Hopper");

            var first = await FindOrCreateAsync(identity);
            var again = await FindOrCreateAsync(identity);

            Assert.True(first.Created);
            Assert.False(again.Created);
            await using var db = NewContext();
            var subscription = await db.Subscriptions.SingleAsync();
            Assert.Equal(first.User!.Id, subscription.UserId);
            Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        }

        // ---- The expiry warning ----

        [PostgresFact]
        public async Task The_job_warns_a_subscriber_once_per_expiry_date_however_often_it_runs()
        {
            var userId = await UserAsync("reader", withSubscription: false);
            var subscriptionId = await AddSubscriptionAsync(userId, DateTime.UtcNow.AddDays(10));

            Assert.Equal(1, await WarnAsync());
            Assert.Equal(0, await WarnAsync());

            await using var db = NewContext();
            var warning = await db.Notifications.SingleAsync();
            Assert.Equal(userId, warning.UserId);
            Assert.Equal(subscriptionId, warning.SubscriptionId);
            Assert.Equal(NotificationKind.SubscriptionExpiring, warning.Kind);
            Assert.Null(warning.BorrowingId);
        }

        [PostgresFact]
        public async Task A_renewed_subscription_is_warned_about_again_when_its_new_date_nears()
        {
            var userId = await UserAsync("reader", withSubscription: false);
            var subscriptionId = await AddSubscriptionAsync(userId, DateTime.UtcNow.AddDays(10));
            await WarnAsync();

            await using (var db = NewContext())
            {
                (await db.Subscriptions.SingleAsync(s => s.Id == subscriptionId)).ExpiresAtUtc = DateTime.UtcNow.AddDays(60);
                await db.SaveChangesAsync();
            }

            Assert.Equal(0, await WarnAsync());

            // Time passes: the renewed date is now ten days off, and it is a different date from the warned one.
            Assert.Equal(1, await WarnAsync(DateTime.UtcNow.AddDays(50)));
            await using var check = NewContext();
            Assert.Equal(2, await check.Notifications.CountAsync());
        }

        [PostgresFact]
        public async Task The_job_skips_subscriptions_that_are_far_off_over_cancelled_or_for_a_deactivated_user()
        {
            var farOff = await UserAsync("far", withSubscription: false);
            var cancelled = await UserAsync("cancelled", withSubscription: false);
            var expired = await UserAsync("expired", withSubscription: false);
            var deactivated = await UserAsync("deactivated", withSubscription: false);
            await AddSubscriptionAsync(farOff, DateTime.UtcNow.AddDays(90));
            await AddSubscriptionAsync(cancelled, DateTime.UtcNow.AddDays(5), SubscriptionStatus.Cancelled);
            await AddSubscriptionAsync(expired, DateTime.UtcNow.AddDays(-2));
            await AddSubscriptionAsync(deactivated, DateTime.UtcNow.AddDays(5));
            await using (var db = NewContext())
            {
                (await db.Users.SingleAsync(u => u.Id == deactivated)).IsActive = false;
                await db.SaveChangesAsync();
            }

            Assert.Equal(0, await WarnAsync());
        }

        // ---- A subscription that is not active stops a reservation request ----

        [PostgresFact]
        public async Task An_expired_subscription_stops_a_book_reservation_until_it_is_renewed()
        {
            var userId = await StudentAsync("reader", DateTime.UtcNow.AddDays(-1));
            var bookId = await BookAsync();

            var refused = await Assert.ThrowsAsync<BookReservationException>(() => ReserveBookAsync(userId, bookId));
            Assert.Contains("expired on", refused.Message);
            await using (var db = NewContext())
            {
                Assert.Equal(BookStatus.Available, (await db.Books.SingleAsync()).Status);
                Assert.Empty(await db.BookReservations.ToListAsync());
            }

            await RenewAsync(userId);
            await ReserveBookAsync(userId, bookId);

            await using var check = NewContext();
            Assert.Equal(BookStatus.Reserved, (await check.Books.SingleAsync()).Status);
        }

        [PostgresFact]
        public async Task An_expired_subscription_stops_a_room_request_until_it_is_renewed()
        {
            var userId = await StudentAsync("reader", DateTime.UtcNow.AddDays(-1));
            var room = await RoomAsync();

            var refused = await Assert.ThrowsAsync<ReservationException>(() => RequestRoomAsync(userId, room));
            Assert.Equal(ReservationError.NotAllowed, refused.Error);
            Assert.Contains("expired on", refused.Message);
            await using (var db = NewContext())
            {
                Assert.Empty(await db.RoomReservations.ToListAsync());
            }

            await RenewAsync(userId);
            await RequestRoomAsync(userId, room);

            await using var check = NewContext();
            Assert.Single(await check.RoomReservations.ToListAsync());
        }

        [PostgresFact]
        public async Task An_expired_subscription_stops_a_table_request_until_it_is_renewed()
        {
            var userId = await StudentAsync("reader", DateTime.UtcNow.AddDays(-1));
            var table = await TableAsync();

            var refused = await Assert.ThrowsAsync<ReservationException>(() => RequestTableAsync(userId, table));
            Assert.Equal(ReservationError.NotAllowed, refused.Error);
            await using (var db = NewContext())
            {
                Assert.Empty(await db.TableReservations.ToListAsync());
            }

            await RenewAsync(userId);
            await RequestTableAsync(userId, table);

            await using var check = NewContext();
            Assert.Single(await check.TableReservations.ToListAsync());
        }

        [PostgresFact]
        public async Task A_cancelled_subscription_or_none_at_all_stops_requests_too()
        {
            var cancelled = await StudentAsync("cancelled", DateTime.UtcNow.AddDays(20), SubscriptionStatus.Cancelled);
            var none = await StudentAsync("none", expiresAt: null);
            var table = await TableAsync();

            var first = await Assert.ThrowsAsync<ReservationException>(() => RequestTableAsync(cancelled, table));
            var second = await Assert.ThrowsAsync<ReservationException>(() => RequestTableAsync(none, table));

            Assert.Contains("was cancelled", first.Message);
            Assert.Contains("do not have a subscription", second.Message);
        }

        // ---- Helpers ----

        private AuthController AuthControllerFor(IServiceProvider services)
        {
            var jwt = Options.Create(new JwtSettings
            {
                Issuer = "test", Audience = "test", SigningKey = new string('k', 48), RefreshTokenDays = 7
            });

            var controller = new AuthController(
                services.GetRequiredService<UserManager<ApplicationUser>>(),
                new TokenService(jwt),
                ActivatorUtilities.CreateInstance<SessionService>(services, jwt),
                audit,
                new FirebaseTokenValidator(""),
                ActivatorUtilities.CreateInstance<ExternalSignInService>(services),
                new RecordingDeactivation(),
                ActivatorUtilities.CreateInstance<TwoFactorService>(services),
                services.GetRequiredService<ILogger<AuthController>>())
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal() } }
            };

            return controller;
        }

        private async Task<ExternalSignInResult> FindOrCreateAsync(ExternalIdentity identity)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();

            return await ActivatorUtilities.CreateInstance<ExternalSignInService>(scope.ServiceProvider).FindOrCreateAsync(identity);
        }

        private async Task<int> WarnAsync(DateTime? at = null)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var settings = Options.Create(new ReminderSettings { SubscriptionWarnDays = 30 });
            var service = ActivatorUtilities.CreateInstance<NotificationService>(scope.ServiceProvider, settings);

            return await service.CreateSubscriptionWarningsAsync(at ?? DateTime.UtcNow);
        }

        private async Task<string> UserAsync(string name, bool withSubscription)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test", IsActive = true };
            if (withSubscription)
            {
                user.StartSubscription(DateTime.UtcNow);
            }

            Assert.True((await users.CreateAsync(user)).Succeeded);

            return user.Id;
        }

        // A student who may reserve (has the Student role), with a subscription ending at expiresAt, or none when null.
        private async Task<string> StudentAsync(string name, DateTime? expiresAt, SubscriptionStatus status = SubscriptionStatus.Active)
        {
            var userId = await UserAsync(name, withSubscription: false);
            await using (var services = NewServices())
            await using (var scope = services.CreateAsyncScope())
            {
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                if (!await roles.RoleExistsAsync(AppRoles.Student))
                {
                    Assert.True((await roles.CreateAsync(new IdentityRole(AppRoles.Student))).Succeeded);
                }

                Assert.True((await users.AddToRoleAsync((await users.FindByIdAsync(userId))!, AppRoles.Student)).Succeeded);
            }

            if (expiresAt is { } date)
            {
                await AddSubscriptionAsync(userId, date, status);
            }

            return userId;
        }

        private async Task<Guid> AddSubscriptionAsync(string userId, DateTime expiresAt, SubscriptionStatus status = SubscriptionStatus.Active)
        {
            await using var db = NewContext();
            var subscription = new Subscription { UserId = userId, ExpiresAtUtc = expiresAt, Status = status };
            db.Subscriptions.Add(subscription);
            await db.SaveChangesAsync();

            return subscription.Id;
        }

        private async Task RenewAsync(string userId)
        {
            await using var db = NewContext();
            var subscription = await db.Subscriptions.SingleAsync(s => s.UserId == userId);
            subscription.ExpiresAtUtc = DateTime.UtcNow.AddMonths(1);
            subscription.Status = SubscriptionStatus.Active;
            await db.SaveChangesAsync();
        }

        private async Task<Guid> BookAsync()
        {
            await using var db = NewContext();
            var book = new Book
            {
                Id = Guid.NewGuid(), Title = "Dune", Isbn = "9780441013593", Pages = 600,
                Genre = new Genre { Id = Guid.NewGuid(), Name = "Fiction" }
            };
            db.Add(book);
            await db.SaveChangesAsync();

            return book.Id;
        }

        private async Task<Guid> RoomAsync()
        {
            await using var db = NewContext();
            var floor = new Floor { Id = Guid.NewGuid(), Name = "Ground" };
            var room = new Section
            {
                Id = Guid.NewGuid(), Name = "Quiet room", Model = SectionModel.ReadingRoom, Floor = floor,
                Shelf = new Shelf { Id = Guid.NewGuid(), Name = "A", Floor = floor }
            };
            db.Add(room);
            await db.SaveChangesAsync();

            return room.Id;
        }

        private async Task<Guid> TableAsync()
        {
            await using var db = NewContext();
            var table = new StudyTable { Id = Guid.NewGuid(), Name = "Table 1", IsActive = true };
            db.Add(table);
            await db.SaveChangesAsync();

            return table.Id;
        }

        private async Task ReserveBookAsync(string userId, Guid bookId)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();
            var lending = Options.Create(new BorrowingSettings { PenaltyPerDay = 1m, LoanPeriodDays = 10 });

            await ActivatorUtilities.CreateInstance<BookReservationService>(scope.ServiceProvider, audit, lending)
                .ReserveAsync(userId, new BookReservationRequest(bookId));
        }

        private async Task RequestRoomAsync(string userId, Guid room)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();

            await ActivatorUtilities.CreateInstance<RoomReservationService>(scope.ServiceProvider, audit)
                .RequestAsync(userId, new RoomReservationRequest(room, Start, Start.AddHours(1), null));
        }

        private async Task RequestTableAsync(string userId, Guid table)
        {
            await using var services = NewServices();
            await using var scope = services.CreateAsyncScope();

            await ActivatorUtilities.CreateInstance<TableReservationService>(scope.ServiceProvider, audit)
                .RequestAsync(userId, new TableReservationRequest(table, Start, Start.AddHours(1), null));
        }
    }
}
