using LibraryManagementSystem.Server.Dtos.AuditLogs;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryManagementSystem.Server.Tests.Services
{
    // The audit trail through the generic repository, with no database.
    public class AuditServiceTests
    {
        private static readonly DateTime Noon = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

        private readonly InMemoryUnitOfWork unitOfWork = new();
        private readonly AuditService service;

        public AuditServiceTests()
        {
            service = new AuditService(unitOfWork, new HttpContextAccessor(), NullLogger<AuditService>.Instance);
        }

        private List<AuditLog> Saved => unitOfWork.Fake<AuditLog>().Items;

        private void Have(string action, int hour, bool success = true, string? userName = null) =>
            Saved.Add(new AuditLog
            {
                Id = Guid.NewGuid(), Action = action, Success = success, UserName = userName, TimestampUtc = Noon.AddHours(hour)
            });

        [Fact]
        public async Task Write_saves_one_entry_with_the_actor_it_was_given()
        {
            await service.WriteAsync("Auth.Login", success: false, target: "Dana", userId: "user-1", userName: "dana");

            var entry = Assert.Single(Saved);
            Assert.Equal(("Auth.Login", false, "Dana", "user-1", "dana"),
                (entry.Action, entry.Success, entry.Target, entry.UserId, entry.UserName));
            Assert.Equal(1, unitOfWork.Saves);
        }

        [Fact]
        public async Task Write_does_not_fail_the_caller_when_the_entry_cannot_be_saved()
        {
            unitOfWork.SaveFailure = new InvalidOperationException("The database is away.");

            await service.WriteAsync("Auth.Login");

            Assert.Empty(Saved);
        }

        [Fact]
        public async Task Query_returns_the_newest_entries_first_one_page_at_a_time()
        {
            Have("First", 1);
            Have("Third", 3);
            Have("Second", 2);

            var page = await service.QueryAsync(new AuditLogQuery { Page = 2, PageSize = 2 });

            Assert.Equal(3, page.Total);
            Assert.Equal("First", Assert.Single(page.Items).Action);
        }

        [Fact]
        public async Task Query_applies_every_filter()
        {
            Have("Auth.Login", 1, userName: "Dana");
            Have("Auth.Login", 2, success: false, userName: "Dana");
            Have("Auth.Login", 3, userName: "Lee");
            Have("Book.Updated", 2, userName: "Dana");
            Have("Auth.Login", 9, userName: "Dana");

            var page = await service.QueryAsync(new AuditLogQuery
            {
                Search = " dana ",
                Action = "Auth.Login",
                Success = true,
                From = new DateTimeOffset(Noon),
                To = new DateTimeOffset(Noon.AddHours(4))
            });

            Assert.Equal(Noon.AddHours(1), Assert.Single(page.Items).TimestampUtc);
        }

        [Fact]
        public async Task The_action_list_has_each_action_once_in_order()
        {
            Have("Book.Updated", 1);
            Have("Auth.Login", 2);
            Have("Book.Updated", 3);

            Assert.Equal(["Auth.Login", "Book.Updated"], await service.GetActionsAsync());
        }
    }
}
