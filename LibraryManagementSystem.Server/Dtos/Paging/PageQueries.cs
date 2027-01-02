using System.ComponentModel.DataAnnotations;
using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Dtos.Paging
{
    public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

    // What every table asks for, bound from the query string. Each table adds its own filters below; all are optional.
    public class PageQuery
    {
        public const int MaxPageSize = 100;

        [Range(1, 1_000_000)]
        public int Page { get; set; } = 1;

        [Range(1, MaxPageSize)]
        public int PageSize { get; set; } = 10;

        [StringLength(100)]
        public string? Search { get; set; }

        // The id of the table column to sort by; the table's own order when left out or unknown.
        public string? Sort { get; set; }

        public bool Desc { get; set; }

        // What to search for, lower-cased because PostgreSQL's Contains is case-sensitive. Null when there is nothing.
        internal string? Term => string.IsNullOrWhiteSpace(Search) ? null : Search.Trim().ToLower();
    }

    public class BookPageQuery : PageQuery
    {
        public Guid? GenreId { get; set; }

        public BookStatus? Status { get; set; }
    }

    public class AnnouncementPageQuery : PageQuery
    {
        // A floor's id, or "library" for the announcements meant for the entire library.
        public string? Floor { get; set; }
    }

    public class FloorPageQuery : PageQuery
    {
        public int? Wings { get; set; }
    }

    public class ShelfPageQuery : PageQuery
    {
        public Guid? FloorId { get; set; }

        public int? Rotation { get; set; }
    }

    public class RowPageQuery : PageQuery
    {
        public Guid? FloorId { get; set; }

        public Guid? ShelfId { get; set; }
    }

    public class SectionPageQuery : PageQuery
    {
        public Guid? FloorId { get; set; }

        public SectionModel? Model { get; set; }

        // Only reading rooms and study rooms, for the page that manages them.
        public bool Rooms { get; set; }
    }

    public class TablePageQuery : PageQuery
    {
        public Guid? SectionId { get; set; }

        public bool? Active { get; set; }
    }

    public class UserPageQuery : PageQuery
    {
        public string? Role { get; set; }

        public bool? Active { get; set; }
    }

    public class PenaltyFeePageQuery : PageQuery
    {
        public PenaltyFeeStatus? Status { get; set; }

        // Narrows staff to their own fees, for the readers' view.
        public bool Mine { get; set; }
    }

    public class LoanPageQuery : PageQuery
    {
        // True for books handed back, false for those still out, both when left out.
        public bool? Returned { get; set; }

        // True for loans that ran past their due date.
        public bool? Late { get; set; }
    }

    public class BookReservationPageQuery : PageQuery
    {
        public BookReservationStatus? Status { get; set; }

        // Only reservations that are over: returned, cancelled or charged for.
        public bool History { get; set; }
    }

    public class LoginHistoryPageQuery : PageQuery
    {
        public string? Action { get; set; }

        public bool? Success { get; set; }
    }
}
