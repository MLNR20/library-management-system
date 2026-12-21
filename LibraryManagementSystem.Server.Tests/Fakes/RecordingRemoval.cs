using LibraryManagementSystem.Server.Services.Auth.Interfaces;

namespace LibraryManagementSystem.Server.Tests.Fakes
{
    // Remembers which accounts were to be removed from Firebase.
    public sealed class RecordingRemoval : IFirebaseAccountRemoval
    {
        public List<string> UserIds { get; } = [];

        public Task RemoveAsync(string userId, string? actorName = null)
        {
            UserIds.Add(userId);

            return Task.CompletedTask;
        }
    }
}
