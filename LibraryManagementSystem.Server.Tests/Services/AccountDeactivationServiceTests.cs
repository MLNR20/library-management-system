using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Hubs;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Services
{
    public class AccountDeactivationServiceTests
    {
        private readonly RecordingAudit audit = new();
        private readonly SessionService sessions = new(new InMemoryUnitOfWork(), Options.Create(new JwtSettings { RefreshTokenDays = 7 }));

        private static readonly UserLoginInfo Google = new("google.com", "1234567890", "google.com");

        private sealed class FakeFirebaseUsers(int found, bool configured = true, bool fails = false) : IFirebaseUsers
        {
            public bool IsConfigured => configured;

            public List<(string? Email, IReadOnlyCollection<UserLoginInfo> Logins)> Calls { get; } = [];

            public Task<bool> IsActiveAsync(string email, CancellationToken cancellationToken = default) => Task.FromResult(false);

            public Task<int> DeleteAsync(string? email, IReadOnlyCollection<UserLoginInfo> logins, CancellationToken cancellationToken = default)
            {
                Calls.Add((email, logins));

                return fails ? Task.FromException<int>(new HttpRequestException("offline")) : Task.FromResult(found);
            }
        }

        // One account and its sign-in providers, which is all the removal reads.
        private sealed class OneUserStore(ApplicationUser user, params UserLoginInfo[] logins) : IUserLoginStore<ApplicationUser>
        {
            public Task<ApplicationUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) =>
                Task.FromResult(userId == user.Id ? user : null);

            public Task<IList<UserLoginInfo>> GetLoginsAsync(ApplicationUser user, CancellationToken cancellationToken) =>
                Task.FromResult<IList<UserLoginInfo>>(logins.ToList());

            public void Dispose() { }
            public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id);
            public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(user.UserName);
            public Task SetUserNameAsync(ApplicationUser user, string? userName, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task SetNormalizedUserNameAsync(ApplicationUser user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;
            public Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken cancellationToken) => Task.FromResult(IdentityResult.Success);
            public Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<ApplicationUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task AddLoginAsync(ApplicationUser user, UserLoginInfo login, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task RemoveLoginAsync(ApplicationUser user, string loginProvider, string providerKey, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<ApplicationUser?> FindByLoginAsync(string loginProvider, string providerKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        }

        private readonly ApplicationUser account = new() { Id = "u1", UserName = "grace", Email = "grace@example.test" };

        private AccountDeactivationService ServiceFor(IFirebaseUsers firebase, params UserLoginInfo[] logins) =>
            new(
                firebase,
                new UserManager<ApplicationUser>(
                    new OneUserStore(account, logins), null!, null!, null!, null!, null!, null!, null!, NullLogger<UserManager<ApplicationUser>>.Instance),
                audit,
                sessions,
                new HubConnections(),
                NullLogger<AccountDeactivationService>.Instance);

        private Task RemoveAsync(IFirebaseUsers firebase, params UserLoginInfo[] logins) =>
            ServiceFor(firebase, logins).RemoveFromFirebaseAsync("u1");

        [Fact]
        public async Task Deactivating_turns_the_account_off_and_removes_it_from_Firebase()
        {
            var firebase = new FakeFirebaseUsers(found: 1);

            Assert.True(await ServiceFor(firebase, Google).SetActiveAsync("u1", false));

            Assert.False(account.IsActive);
            Assert.Single(firebase.Calls);
            Assert.Equal([AuditActions.UserDeactivated, AuditActions.UserRemovedFromFirebase], audit.Actions);
        }

        [Fact]
        public async Task Activating_leaves_Firebase_alone()
        {
            var firebase = new FakeFirebaseUsers(found: 1);
            account.IsActive = false;

            Assert.True(await ServiceFor(firebase, Google).SetActiveAsync("u1", true));

            Assert.True(account.IsActive);
            Assert.Empty(firebase.Calls);
            Assert.Equal([AuditActions.UserActivated], audit.Actions);
        }

        [Fact]
        public async Task An_unknown_account_is_reported_as_missing()
        {
            var firebase = new FakeFirebaseUsers(found: 1);

            Assert.False(await ServiceFor(firebase).SetActiveAsync("nobody", false));

            Assert.Empty(firebase.Calls);
            Assert.Empty(audit.Actions);
        }

        [Fact]
        public async Task The_account_is_looked_up_by_email_and_provider_and_the_removal_is_audited()
        {
            var firebase = new FakeFirebaseUsers(found: 1);

            await RemoveAsync(firebase, Google);

            var call = Assert.Single(firebase.Calls);
            Assert.Equal("grace@example.test", call.Email);
            Assert.Equal("1234567890", Assert.Single(call.Logins).ProviderKey);
            Assert.Equal([AuditActions.UserRemovedFromFirebase], audit.Actions);
        }

        [Fact]
        public async Task Nothing_is_audited_when_Firebase_has_no_such_user()
        {
            await RemoveAsync(new FakeFirebaseUsers(found: 0));

            Assert.Empty(audit.Actions);
        }

        [Fact]
        public async Task A_Firebase_failure_is_audited_and_not_thrown()
        {
            await RemoveAsync(new FakeFirebaseUsers(found: 0, fails: true), Google);

            Assert.Contains("retry", Assert.Single(audit.Entries).Details);
        }

        [Fact]
        public async Task Without_a_service_account_a_Google_account_is_reported_as_left_in_Firebase()
        {
            var firebase = new FakeFirebaseUsers(found: 0, configured: false);

            await RemoveAsync(firebase, Google);

            Assert.Empty(firebase.Calls);
            Assert.Equal([AuditActions.UserRemovedFromFirebase], audit.Actions);
        }

        [Fact]
        public async Task Without_a_service_account_a_password_account_needs_no_report()
        {
            await RemoveAsync(new FakeFirebaseUsers(found: 0, configured: false));

            Assert.Empty(audit.Actions);
        }

        [Fact]
        public void It_is_off_until_a_service_account_is_set()
        {
            Assert.False(new FirebaseUsers(new FirebaseSettings { ProjectId = "demo" }).IsConfigured);
            Assert.True(new FirebaseUsers(new FirebaseSettings { ProjectId = "demo", ServiceAccount = "key.json" }).IsConfigured);
        }
    }
}
