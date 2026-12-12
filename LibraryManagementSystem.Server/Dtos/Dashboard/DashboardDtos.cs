namespace LibraryManagementSystem.Server.Dtos.Dashboard
{
    public enum BookingKind
    {
        Table,
        Room
    }

    // An approved table or reading-room reservation.
    public record BookingDto(Guid Id, BookingKind Kind, string Name, string UserName, DateTime StartUtc, DateTime EndUtc);

    public record ExpiringSubscriptionDto(Guid SubscriptionId, string UserName, string FullName, string Email, DateTime ExpiresAtUtc);

    public record BookBorrowCountDto(Guid BookId, string Title, int BorrowCount);

    public record IdleBookDto(Guid BookId, string Title, DateOnly DateAcquired);

    // NeverBorrowedCount counts them all; NeverBorrowed lists only the longest-held few.
    public record BookRankingsDto(
        IReadOnlyList<BookBorrowCountDto> MostBorrowed, int NeverBorrowedCount, IReadOnlyList<IdleBookDto> NeverBorrowed);
}
