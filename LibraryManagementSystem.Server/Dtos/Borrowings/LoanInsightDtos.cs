namespace LibraryManagementSystem.Server.Dtos.Borrowings
{
    // How many books were lent on one calendar day.
    public record DailyLoanCountDto(DateOnly Date, int Count);

    // Just how many there are of each, for the cards and the sidebar.
    public record DueCountsDto(int DueSoonDays, int Overdue, int DueSoon);

    // The open loans somebody should be chased or reminded about. DueSoonDays is how far ahead DueSoon looks.
    public record DueLoansDto(int DueSoonDays, IReadOnlyList<BorrowingDto> Overdue, IReadOnlyList<BorrowingDto> DueSoon);
}
