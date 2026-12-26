using LibraryManagementSystem.Server.Models;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Data
{
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : IdentityDbContext<ApplicationUser, IdentityRole, string>(options), IDataProtectionKeyContext
    {
        // PostgreSQL compares text by exact characters. Columns with this collation ignore letter case, so "Fiction" and
        // "fiction" count as the same name and a unique index refuses the second one.
        private const string IgnoreCase = "ignore_case";

        public DbSet<Book> Books => Set<Book>();
        public DbSet<Genre> Genres => Set<Genre>();
        public DbSet<Author> Authors => Set<Author>();
        public DbSet<Language> Languages => Set<Language>();
        public DbSet<Floor> Floors => Set<Floor>();
        public DbSet<Shelf> Shelves => Set<Shelf>();
        public DbSet<Row> Rows => Set<Row>();
        public DbSet<Section> Sections => Set<Section>();
        public DbSet<Announcement> Announcements => Set<Announcement>();
        public DbSet<NewsPost> NewsPosts => Set<NewsPost>();
        public DbSet<Faq> Faqs => Set<Faq>();
        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
        public DbSet<TimeCard> TimeCards => Set<TimeCard>();
        public DbSet<ClockEntry> ClockEntries => Set<ClockEntry>();
        public DbSet<Borrowing> Borrowings => Set<Borrowing>();
        public DbSet<BookReservation> BookReservations => Set<BookReservation>();
        public DbSet<PenaltyFee> PenaltyFees => Set<PenaltyFee>();
        public DbSet<Contact> Contacts => Set<Contact>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<UserSession> UserSessions => Set<UserSession>();
        public DbSet<Subscription> Subscriptions => Set<Subscription>();
        public DbSet<StudyTable> StudyTables => Set<StudyTable>();
        public DbSet<TableReservation> TableReservations => Set<TableReservation>();
        public DbSet<RoomReservation> RoomReservations => Set<RoomReservation>();
        // The keys that sign password-reset links (see Program.cs).
        public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.HasCollation(IgnoreCase, locale: "und-u-ks-level2", provider: "icu", deterministic: false);

            builder.Entity<Book>().Property(b => b.Isbn).UseCollation(IgnoreCase);
            builder.Entity<Genre>().Property(g => g.Name).UseCollation(IgnoreCase);
            builder.Entity<Language>().Property(l => l.Name).UseCollation(IgnoreCase);
            builder.Entity<Floor>().Property(f => f.Name).UseCollation(IgnoreCase);
            builder.Entity<Shelf>().Property(s => s.Name).UseCollation(IgnoreCase);
            builder.Entity<Row>().Property(r => r.Name).UseCollation(IgnoreCase);
            builder.Entity<Section>().Property(s => s.Name).UseCollation(IgnoreCase);
            builder.Entity<StudyTable>().Property(t => t.Name).UseCollation(IgnoreCase);
            builder.Entity<Contact>().Property(c => c.Email).UseCollation(IgnoreCase);

            builder.Entity<Book>(book =>
            {
                // Not unique: the library can own two copies of a title, each added as its own book with the same ISBN.
                book.HasIndex(b => b.Isbn);
                book.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);

                // A genre has many books; a genre cannot be deleted while books still use it.
                book.HasOne(b => b.Genre)
                    .WithMany(g => g.Books)
                    .HasForeignKey(b => b.GenreId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Many-to-many: EF creates the AuthorBook / BookLanguage join tables.
                book.HasMany(b => b.Authors).WithMany(a => a.Books);
                book.HasMany(b => b.Languages).WithMany(l => l.Books);
                book.HasMany(b => b.Rows).WithMany(r => r.Books);
            });

            // Floor 1-* Shelf 1-* Row. Parents cannot be deleted while they still have children (checked in the services).
            builder.Entity<Floor>().HasIndex(f => f.Name).IsUnique();

            builder.Entity<Shelf>(shelf =>
            {
                shelf.HasIndex(s => new { s.FloorId, s.Name }).IsUnique();
                shelf.Property(s => s.Rotation).HasDefaultValue(Shelf.RotationQuarter);
                shelf.ToTable(t => t.HasCheckConstraint("CK_Shelves_Rotation", "\"Rotation\" IN (90, 180)"));
                shelf.HasOne(s => s.Floor)
                    .WithMany(f => f.Shelves)
                    .HasForeignKey(s => s.FloorId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // An announcement belongs to one floor, or to the whole library when FloorId is null. Removing a floor removes its notices.
            builder.Entity<Announcement>(announcement =>
            {
                announcement.HasIndex(a => a.CreatedAt);
                announcement.HasOne(a => a.Floor).WithMany().HasForeignKey(a => a.FloorId).OnDelete(DeleteBehavior.Cascade);
            });

            // News is read newest-first; FAQs are listed by position.
            builder.Entity<NewsPost>().HasIndex(n => n.CreatedAt);
            builder.Entity<Faq>().HasIndex(f => new { f.Position, f.CreatedAt });

            builder.Entity<Row>(row =>
            {
                row.HasIndex(r => new { r.ShelfId, r.Name }).IsUnique();
                row.HasOne(r => r.Shelf)
                    .WithMany(s => s.Rows)
                    .HasForeignKey(r => r.ShelfId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // A section points at a floor and a shelf; neither can be deleted while a section uses it.
            builder.Entity<Floor>(floor => floor.Property(f => f.Wings).HasDefaultValue(4));

            builder.Entity<Section>(section =>
            {
                section.HasIndex(s => s.Name).IsUnique();
                section.HasOne(s => s.Floor).WithMany().HasForeignKey(s => s.FloorId).OnDelete(DeleteBehavior.Restrict);
                section.HasOne(s => s.Shelf).WithMany().HasForeignKey(s => s.ShelfId).OnDelete(DeleteBehavior.Restrict);
            });

            // The log is read newest-first and filtered by action.
            builder.Entity<AuditLog>(log =>
            {
                log.HasIndex(l => l.TimestampUtc);
                log.HasIndex(l => l.Action);
            });

            // One card per user per day; deleting a user or a card removes its clock entries.
            builder.Entity<TimeCard>(card =>
            {
                card.HasIndex(c => new { c.UserId, c.Date }).IsUnique();
                card.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
                card.HasMany(c => c.Entries).WithOne(e => e.TimeCard).HasForeignKey(e => e.TimeCardId).OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<ClockEntry>().Property(e => e.Status).HasConversion<string>().HasMaxLength(20);

            // Loans are history: a book or user with loans cannot be deleted. The filtered unique index allows only one
            // open loan per book even if two borrow requests race.
            builder.Entity<Borrowing>(borrowing =>
            {
                borrowing.Property(b => b.PenaltyAmount).HasPrecision(18, 2);
                borrowing.HasIndex(b => b.BookId).IsUnique().HasFilter("\"ReturnedAtUtc\" IS NULL").HasDatabaseName("IX_Borrowings_BookId_Open");
                borrowing.HasIndex(b => new { b.UserId, b.ReturnedAtUtc });
                borrowing.HasIndex(b => b.DueAtUtc);
                borrowing.HasOne(b => b.Book).WithMany().HasForeignKey(b => b.BookId).OnDelete(DeleteBehavior.Restrict);
                borrowing.HasOne(b => b.User).WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Restrict);
            });

            // A student's claim on a book. Reservations are history: a book or user that has them cannot be deleted. The
            // filtered unique index allows only one open reservation per book even if two students reserve at once.
            builder.Entity<BookReservation>(reservation =>
            {
                reservation.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
                reservation.HasIndex(r => r.BookId).IsUnique()
                    .HasFilter("\"Status\" IN ('Reserved', 'Borrowed', 'ReturnRequested')").HasDatabaseName("IX_BookReservations_BookId_Open");
                reservation.HasIndex(r => new { r.StudentId, r.ReservedAtUtc });
                reservation.HasIndex(r => r.Status);
                reservation.HasIndex(r => r.BorrowingId);
                reservation.HasOne(r => r.Book).WithMany().HasForeignKey(r => r.BookId).OnDelete(DeleteBehavior.Restrict);
                reservation.HasOne(r => r.Student).WithMany().HasForeignKey(r => r.StudentId).OnDelete(DeleteBehavior.Restrict);
                reservation.HasOne(r => r.Borrowing).WithMany().HasForeignKey(r => r.BorrowingId).OnDelete(DeleteBehavior.Restrict);
            });

            // One reminder per loan, kind and day (and one warning per subscription and expiry day), so the reminder job can
            // safely run more than once a day. A row has a loan or a subscription, never both, so the unique indexes
            // ignore the null side. Notifications go with their user and with their subscription; a loan that has
            // notifications cannot be deleted.
            builder.Entity<Notification>(notification =>
            {
                notification.Property(n => n.Kind).HasConversion<string>().HasMaxLength(30);
                notification.HasIndex(n => new { n.BorrowingId, n.Kind, n.Day }).IsUnique();
                notification.HasIndex(n => new { n.SubscriptionId, n.Kind, n.Day }).IsUnique();
                notification.HasIndex(n => new { n.UserId, n.CreatedAtUtc });
                notification.HasOne(n => n.User).WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
                notification.HasOne(n => n.Borrowing).WithMany().HasForeignKey(n => n.BorrowingId).OnDelete(DeleteBehavior.Restrict);
                notification.HasOne(n => n.Subscription).WithMany().HasForeignKey(n => n.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
            });

            // One row per sign-in; removing a user removes their sessions. Looked up by id, listed per user.
            builder.Entity<UserSession>(session =>
            {
                session.HasIndex(s => new { s.UserId, s.LastSeenAtUtc });
                session.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            });

            // One subscription per user account, one account per subscription: the relationship is one-to-one, which makes
            // UserId a unique foreign key. Removing a user removes their subscription.
            builder.Entity<Subscription>(subscription =>
            {
                subscription.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
                subscription.HasOne(s => s.User).WithOne(u => u.Subscription).HasForeignKey<Subscription>(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            });

            // StudyTable 1-* TableReservation. Reservations are history: a table or user that has them cannot be deleted.
            // Deleting a section leaves its tables in the library, just unassigned.
            builder.Entity<StudyTable>(table =>
            {
                table.HasIndex(t => t.Name).IsUnique();
                table.HasOne(t => t.Section).WithMany().HasForeignKey(t => t.SectionId).OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<TableReservation>(reservation =>
            {
                reservation.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
                reservation.HasIndex(r => new { r.TableId, r.StartUtc });
                reservation.HasIndex(r => new { r.UserId, r.StartUtc });
                reservation.HasIndex(r => r.Status);
                reservation.HasIndex(r => new { r.UserId, r.IdempotencyKey }).IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
                reservation.HasOne(r => r.Table).WithMany(t => t.Reservations).HasForeignKey(r => r.TableId).OnDelete(DeleteBehavior.Restrict);
                reservation.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
            });

            // Reading-room reservations are history too: a section or user that has them cannot be deleted.
            builder.Entity<RoomReservation>(reservation =>
            {
                reservation.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
                reservation.HasIndex(r => new { r.SectionId, r.StartUtc });
                reservation.HasIndex(r => new { r.UserId, r.StartUtc });
                reservation.HasIndex(r => r.Status);
                reservation.HasIndex(r => new { r.UserId, r.IdempotencyKey }).IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
                reservation.HasOne(r => r.Section).WithMany().HasForeignKey(r => r.SectionId).OnDelete(DeleteBehavior.Restrict);
                reservation.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
            });

            // What borrowers owe for lost or damaged books: one per loan, and history like the loan itself.
            builder.Entity<PenaltyFee>(fee =>
            {
                fee.Property(f => f.PenaltyAmount).HasPrecision(18, 2);
                fee.Property(f => f.Status).HasConversion<string>().HasMaxLength(20);
                fee.HasIndex(f => f.BorrowingId).IsUnique();
                fee.HasIndex(f => new { f.UserId, f.Status });
                fee.HasOne(f => f.Book).WithMany().HasForeignKey(f => f.BookId).OnDelete(DeleteBehavior.Restrict);
                fee.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Restrict);
                fee.HasOne(f => f.ClearedBy).WithMany().HasForeignKey(f => f.ClearedById).OnDelete(DeleteBehavior.Restrict);
                fee.HasOne(f => f.Borrowing).WithMany().HasForeignKey(f => f.BorrowingId).OnDelete(DeleteBehavior.Restrict);
            });

            // Two contacts cannot share an email address; listings sort by name.
            builder.Entity<Contact>(contact =>
            {
                contact.HasIndex(c => c.Email).IsUnique();
                contact.HasIndex(c => new { c.LastName, c.FirstName });
            });

            builder.Entity<Genre>().HasIndex(g => g.Name).IsUnique();
            builder.Entity<Language>().HasIndex(l => l.Name).IsUnique();
        }
    }
}
