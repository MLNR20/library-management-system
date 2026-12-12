using System.ComponentModel.DataAnnotations;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Settings;

namespace LibraryManagementSystem.Server.Models
{
    public enum ReservationStatus
    {
        // Filed by a student, waiting for a librarian.
        Pending,

        // A librarian approved it; the table or room is held for that time.
        Approved,

        // A librarian declined it.
        Rejected,

        // Withdrawn before it happened, by the student or by staff.
        Cancelled
    }

    // What a table reservation and a reading-room reservation have in common: one student's request for one thing for one
    // stretch of time, decided by a librarian. It only holds the thing once a librarian approves it. Not an entity itself;
    // its properties are mapped onto each reservation table.
    public abstract class ReservationBase
    {
        public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(4);

        public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(30);

        // How far ahead of now a reservation may start.
        public static readonly TimeSpan MaxAdvance = TimeSpan.FromDays(30);

        public const int NoteMaxLength = 300;

        public const int IdempotencyKeyMaxLength = 64;

        public Guid Id { get; set; }

        [Required]
        [StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;

        public DateTime StartUtc { get; set; }

        public DateTime EndUtc { get; set; }

        // What the student wants it for.
        [StringLength(NoteMaxLength)]
        public string? Note { get; set; }

        public ReservationStatus Status { get; set; } = ReservationStatus.Pending;

        public DateTime RequestedAtUtc { get; set; }

        // Set when a librarian approves or rejects it.
        public DateTime? DecidedAtUtc { get; set; }

        [StringLength(256)]
        public string? DecidedByName { get; set; }

        // The librarian's reason, mainly for a rejection.
        [StringLength(NoteMaxLength)]
        public string? DecisionNote { get; set; }

        // The client's Idempotency-Key for the request that created this reservation. With UserId it is unique, so a
        // retried or double-submitted request finds this reservation instead of filing a second one. Null when none was sent.
        [StringLength(IdempotencyKeyMaxLength)]
        public string? IdempotencyKey { get; set; }

        // Optimistic concurrency token (PostgreSQL xmin), like Book.RowVersion: a rejection or cancellation made without
        // seeing the latest change, such as an approval a moment earlier, fails with a 409 instead of overwriting it.
        [Timestamp]
        public uint RowVersion { get; set; }

        // Two reservations overlap in time when each starts before the other ends; touching ends do not.
        public bool OverlapsInTime(ReservationBase other) => StartUtc < other.EndUtc && other.StartUtc < EndUtc;

        // A librarian declines it.
        public void Reject(string deciderName, DateTime nowUtc, string? reason)
        {
            EnsurePending("rejected");
            Decide(ReservationStatus.Rejected, deciderName, nowUtc, reason);
        }

        // Withdrawn by the student or by staff while it is pending or approved and has not finished.
        public void Cancel(DateTime nowUtc)
        {
            if (Status is not (ReservationStatus.Pending or ReservationStatus.Approved))
            {
                throw new ReservationException($"A {Status.ToString().ToLowerInvariant()} reservation cannot be cancelled.");
            }

            if (EndUtc <= nowUtc)
            {
                throw new ReservationException("This reservation has already finished.");
            }

            Status = ReservationStatus.Cancelled;
        }

        // Only active students and visitors may reserve. what is "tables" or "reading rooms", for the message.
        protected static void EnsureCanReserve(ApplicationUser user, IEnumerable<string> roles, string what)
        {
            if (!user.IsActive)
            {
                throw new ReservationException($"This account is not active and cannot reserve {what}.", ReservationError.NotAllowed);
            }

            if (!roles.Any(role => AppRoles.Borrowers.Contains(role, StringComparer.OrdinalIgnoreCase)))
            {
                throw new ReservationException(
                    $"Only users with the {AppRoles.Student} or {AppRoles.Visitor} role can reserve {what}.", ReservationError.NotAllowed);
            }
        }

        // Only a future slot of 30 minutes to four hours, starting at most 30 days ahead.
        protected static void EnsureValidTimes(DateTime startUtc, DateTime endUtc, DateTime nowUtc)
        {
            if (endUtc <= startUtc)
            {
                throw new ReservationException("The reservation must end after it starts.", ReservationError.Invalid);
            }

            if (startUtc <= nowUtc)
            {
                throw new ReservationException("The reservation must start in the future.", ReservationError.Invalid);
            }

            if (endUtc - startUtc > MaxDuration)
            {
                throw new ReservationException(
                    $"A reservation can last at most {MaxDuration.TotalHours:0} hours.", ReservationError.Invalid);
            }

            if (endUtc - startUtc < MinDuration)
            {
                throw new ReservationException(
                    $"A reservation must last at least {MinDuration.TotalMinutes:0} minutes.", ReservationError.Invalid);
            }

            if (startUtc - nowUtc > MaxAdvance)
            {
                throw new ReservationException(
                    $"A reservation can start at most {MaxAdvance.TotalDays:0} days ahead.", ReservationError.Invalid);
            }
        }

        // A note is stored trimmed, and a blank one not at all.
        protected static string? NormalizeNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        // Approving is a promise that the thing is free: it must be pending, not over, its account still active, and the
        // caller found no clash. clashMessage is what the caller found in the way, or null when nothing is. User must be loaded.
        protected void ApproveUnlessClashing(string deciderName, DateTime nowUtc, string? clashMessage)
        {
            EnsurePending("approved");

            if (EndUtc <= nowUtc)
            {
                throw new ReservationException("This reservation has already passed and cannot be approved.");
            }

            if (!User.IsActive)
            {
                throw new ReservationException("This account is no longer active, so its reservation cannot be approved.");
            }

            if (clashMessage is not null)
            {
                throw new ReservationException(clashMessage);
            }

            Decide(ReservationStatus.Approved, deciderName, nowUtc, null);
        }

        private void EnsurePending(string verb)
        {
            if (Status != ReservationStatus.Pending)
            {
                throw new ReservationException($"Only a pending reservation can be {verb}; this one is {Status.ToString().ToLowerInvariant()}.");
            }
        }

        private void Decide(ReservationStatus status, string deciderName, DateTime nowUtc, string? note)
        {
            Status = status;
            DecidedAtUtc = nowUtc;
            DecidedByName = deciderName;
            DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        }
    }

    // What kind of rule was broken, so the API can answer with a fitting status.
    public enum ReservationError
    {
        // Something already there is in the way: a clash, a limit reached, or a status that forbids the move.
        Conflict,

        // The request itself is wrong, such as a bad time or something that cannot be reserved.
        Invalid,

        // The account may not reserve.
        NotAllowed
    }

    // A reservation rule was broken (ineligible student, table out of service, bad time, clash, wrong status).
    public class ReservationException(string message, ReservationError error = ReservationError.Conflict)
        : InvalidOperationException(message)
    {
        public ReservationError Error { get; } = error;
    }
}
