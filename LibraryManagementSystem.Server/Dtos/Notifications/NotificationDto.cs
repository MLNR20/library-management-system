using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Dtos.Notifications
{
    // BorrowingId is set for loan reminders and SubscriptionId for subscription warnings; the other is null.
    public record NotificationDto(
        Guid Id,
        Guid? BorrowingId,
        Guid? SubscriptionId,
        NotificationKind Kind,
        string Message,
        DateTime CreatedAtUtc,
        bool IsRead);
}
