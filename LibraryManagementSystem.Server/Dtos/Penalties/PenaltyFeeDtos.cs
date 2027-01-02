using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Dtos.Penalties
{
    public record PenaltyFeeDto(
        Guid Id,
        string UserId,
        string UserName,
        Guid BookId,
        string BookTitle,
        decimal PenaltyAmount,
        PenaltyFeeStatus Status,
        DateTime DateIssuedUtc,
        string? ClearedByName,
        DateTime? ClearedDateUtc,
        string? Remarks);

    // Amount is for the loss or damage; any overdue penalty already built up is added to it.
    public record ChargeLoanRequest(decimal Amount, string? Remarks);

    public record ResolvePenaltyFeeRequest(string? Remarks);

    // A fee staff enter by hand.
    public record CreatePenaltyFeeRequest(string UserId, Guid BookId, decimal Amount, string? Remarks);

    // Who owes it and for which book are fixed; a mistake there is deleted and entered again.
    public record UpdatePenaltyFeeRequest(decimal Amount, string? Remarks);

    // Someone a fee can be entered against.
    public record FeeBorrowerDto(string Id, string UserName, string FullName);
}
