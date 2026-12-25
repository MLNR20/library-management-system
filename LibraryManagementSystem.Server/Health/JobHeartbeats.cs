using System.Collections.Concurrent;

namespace LibraryManagementSystem.Server.Health
{
    public static class JobNames
    {
        public const string OverduePenalties = "overdue-penalties";
        public const string DueReminders = "due-reminders";
        public const string SubscriptionWarnings = "subscription-warnings";
        public const string DatabaseKeepAlive = "database-keep-alive";
    }

    // How each background job's last run went. Kept in memory: every job runs once at startup, so a restart fills it in
    // again within seconds.
    public class JobHeartbeats(TimeProvider clock)
    {
        private readonly ConcurrentDictionary<string, (DateTimeOffset At, bool Succeeded)> runs = new();

        public DateTimeOffset Now => clock.GetUtcNow();

        public DateTimeOffset StartedAt { get; } = clock.GetUtcNow();

        public void Succeeded(string job) => runs[job] = (Now, true);

        public void Failed(string job) => runs[job] = (Now, false);

        public (DateTimeOffset At, bool Succeeded)? LastRun(string job) => runs.TryGetValue(job, out var run) ? run : null;
    }
}
