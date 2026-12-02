using System.Collections.Concurrent;
using LibraryManagementSystem.Server.Dtos.AuditLogs;
using LibraryManagementSystem.Server.Services.Audit.Interfaces;

namespace LibraryManagementSystem.Server.Tests.Fakes
{
    // Remembers which actions were audited. Safe for two sides writing at once.
    public sealed class RecordingAudit : IAuditService
    {
        public ConcurrentQueue<string> Actions { get; } = new();

        public Task WriteAsync(
            string action, bool success = true, string? target = null, string? details = null,
            string? userId = null, string? userName = null, CancellationToken cancellationToken = default)
        {
            Actions.Enqueue(action);

            return Task.CompletedTask;
        }

        public Task<PagedResult<AuditLogDto>> QueryAsync(AuditLogQuery query, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetActionsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
