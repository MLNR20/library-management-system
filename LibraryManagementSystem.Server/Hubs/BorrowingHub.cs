using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LibraryManagementSystem.Server.Hubs
{
    // Server-to-client only. Every connection receives its own user's loan events; administrators and librarians also receive everyone's.
    // Client methods: "BorrowingChanged" (a loan was opened or returned) and "PenaltyUpdated" (an overdue penalty grew),
    // both carrying a BorrowingDto.
    [Authorize]
    public class BorrowingHub(IHubConnections connections) : Hub
    {
        public const string Path = "/api/hubs/borrowings";
        public const string BorrowingChanged = "BorrowingChanged";
        public const string PenaltyUpdated = "PenaltyUpdated";
        public const string AdministratorsGroup = "administrators";

        public override async Task OnConnectedAsync()
        {
            if (Context.User?.IsInRole(AppRoles.Administrator) == true || Context.User?.IsInRole(AppRoles.Librarian) == true)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, AdministratorsGroup);
            }

            if (Context.UserIdentifier is { } userId)
            {
                connections.Add(userId, Context);
            }

            await base.OnConnectedAsync();
        }

        public override Task OnDisconnectedAsync(Exception? exception)
        {
            if (Context.UserIdentifier is { } userId)
            {
                connections.Remove(userId, Context.ConnectionId);
            }

            return base.OnDisconnectedAsync(exception);
        }
    }
}
