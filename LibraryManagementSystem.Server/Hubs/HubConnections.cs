using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace LibraryManagementSystem.Server.Hubs
{
    // The open hub connections of each user, so they can be dropped when the account is deactivated. A connection is only
    // authenticated when it opens, so revoking its session alone would leave it receiving events. Holds the connections of
    // this server only; more than one server would need the message sent to all of them.
    public interface IHubConnections
    {
        void Add(string userId, HubCallerContext connection);

        void Remove(string userId, string connectionId);

        void Disconnect(string userId);
    }

    public sealed class HubConnections : IHubConnections
    {
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, HubCallerContext>> users = new();

        public void Add(string userId, HubCallerContext connection) =>
            users.GetOrAdd(userId, _ => new())[connection.ConnectionId] = connection;

        public void Remove(string userId, string connectionId)
        {
            if (users.TryGetValue(userId, out var open))
            {
                open.TryRemove(connectionId, out _);
            }
        }

        public void Disconnect(string userId)
        {
            if (users.TryRemove(userId, out var open))
            {
                foreach (var connection in open.Values)
                {
                    connection.Abort();
                }
            }
        }
    }
}
