using LibraryManagementSystem.Server.Services.Auth.Interfaces;

namespace LibraryManagementSystem.Server.Tests.Fakes
{
    // Remembers which accounts were to be removed from Firebase.
    public sealed class RecordingDeactivation : IAccountDeactivationService
    {
        public List<string> RemovedFromFirebase { get; } = [];

        public Task<bool> SetActiveAsync(string userId, bool isActive) => throw new NotSupportedException();

        public Task RemoveFromFirebaseAsync(string userId, string? actorName = null)
        {
            RemovedFromFirebase.Add(userId);

            return Task.CompletedTask;
        }
    }
}
