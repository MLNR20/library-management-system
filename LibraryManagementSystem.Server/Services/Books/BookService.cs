using LibraryManagementSystem.Server.Dtos.Books;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Books.Interfaces;
using LibraryManagementSystem.Server.Services.News.Interfaces;
using Microsoft.EntityFrameworkCore;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Services.Shared;

namespace LibraryManagementSystem.Server.Services.Books
{
    public class BookService(IUnitOfWork unitOfWork, INewsImageStore images) : IBookService
    {
        public async Task<IReadOnlyList<BookDto>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var books = await WithRelations(unitOfWork.Books.Query())
                .OrderBy(b => b.Title)
                .ToListAsync(cancellationToken);

            return books.Select(BookMapper.ToDto).ToList();
        }

        public async Task<BookDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var book = await WithRelations(unitOfWork.Books.Query()).FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            return book is null ? null : BookMapper.ToDto(book);
        }

        public async Task<BookDto> CreateAsync(BookRequest request, CancellationToken cancellationToken = default)
        {
            EnsureCoverExists(request.CoverFileName);

            var book = BookMapper.ToEntity(request);
            book.ChangeCondition(request.Status);
            await ResolveRelationsAsync(book, request, cancellationToken);

            await unitOfWork.Books.AddAsync(book, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return BookMapper.ToDto(book);
        }

        public async Task<BookDto?> UpdateAsync(Guid id, BookRequest request, CancellationToken cancellationToken = default)
        {
            // Tracked, so the changes below are picked up by SaveChangesAsync without calling Update.
            var book = await WithRelations(unitOfWork.Books.Query(asNoTracking: false))
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
            if (book is null)
            {
                return null;
            }

            // Saved by someone else since the caller read it: applying the caller's copy would silently undo that. The
            // same exception as a save that loses the race, so both answer 409.
            if (request.Version is { } seen && seen != book.RowVersion)
            {
                throw new DbUpdateConcurrencyException($"Book {id} changed since version {seen} was read.");
            }

            // Keeping the same cover needs no check; a new one must exist.
            if (request.CoverFileName != book.CoverFileName)
            {
                EnsureCoverExists(request.CoverFileName);
            }

            var previousCover = book.CoverFileName;
            BookMapper.Apply(request, book);
            var madeAvailable = request.Status == BookStatus.Available && book.Status != BookStatus.Available;
            book.ChangeCondition(request.Status, madeAvailable && await IsOutOrHeldAsync(id, cancellationToken));
            await ResolveRelationsAsync(book, request, cancellationToken);
            // Writes the book's own row even when only its authors, languages or rows changed, so its version moves on.
            unitOfWork.Books.Update(book);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            // The old file is only removed once the book no longer points at it.
            if (previousCover is not null && previousCover != book.CoverFileName)
            {
                images.Delete(previousCover);
            }

            return BookMapper.ToDto(book);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var book = await unitOfWork.Books.GetByIdAsync(id, cancellationToken);
            if (book is null)
            {
                return false;
            }

            // A borrow or reservation made after this check changes the book's RowVersion, so the delete then fails as a 409.
            await new BookDeletionValidator(unitOfWork).EnsureCanDeleteAsync(book, cancellationToken);

            // The AuthorBook / BookLanguage join rows are removed by the database cascade.
            unitOfWork.Books.Remove(book);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            if (book.CoverFileName is not null)
            {
                images.Delete(book.CoverFileName);
            }

            return true;
        }

        // Reported as a 400 by the controller (it answers KeyNotFoundException that way).
        private void EnsureCoverExists(string? fileName)
        {
            if (fileName is not null && !images.Exists(fileName))
            {
                throw new KeyNotFoundException("The cover image was not found. Upload it again.");
            }
        }

        // Whether a loan or reservation of the book is still open. Marking a book lost or damaged does not close either.
        // Neither can be opened unless the book is Available, so none can appear between this check and the save.
        private async Task<bool> IsOutOrHeldAsync(Guid bookId, CancellationToken cancellationToken) =>
            await unitOfWork.Repository<Borrowing>()
                .AnyAsync(b => b.BookId == bookId && b.ReturnedAtUtc == null, cancellationToken)
            || await unitOfWork.Repository<BookReservation>().AnyAsync(
                r => r.BookId == bookId
                    && (r.Status == BookReservationStatus.Reserved || r.Status == BookReservationStatus.Borrowed
                        || r.Status == BookReservationStatus.ReturnRequested),
                cancellationToken);

        private static IQueryable<Book> WithRelations(IQueryable<Book> books) =>
            books.Include(b => b.Genre)
                .Include(b => b.Authors)
                .Include(b => b.Languages)
                .Include(b => b.Rows).ThenInclude(r => r.Shelf).ThenInclude(s => s.Floor);

        // Replaces the genre, authors and languages on the book with the entities named in the request.
        private async Task ResolveRelationsAsync(Book book, BookRequest request, CancellationToken cancellationToken)
        {
            book.Genre = await unitOfWork.Genres.GetByIdAsync(request.GenreId, cancellationToken)
                ?? throw new KeyNotFoundException($"Genre {request.GenreId} was not found.");

            var authorIds = request.AuthorIds.Distinct().ToList();
            var authors = await unitOfWork.Authors.Query(asNoTracking: false)
                .Where(a => authorIds.Contains(a.Id))
                .ToListAsync(cancellationToken);
            EnsureAllFound("Author", authorIds, authors.Select(a => a.Id));
            EnsureNotNewlyArchived("Author", authors.Where(a => a.IsArchived && book.Authors.All(x => x.Id != a.Id)).Select(a => a.Name));

            var languageIds = request.LanguageIds.Distinct().ToList();
            var languages = await unitOfWork.Languages.Query(asNoTracking: false)
                .Where(l => languageIds.Contains(l.Id))
                .ToListAsync(cancellationToken);
            EnsureAllFound("Language", languageIds, languages.Select(l => l.Id));
            EnsureNotNewlyArchived("Language", languages.Where(l => l.IsArchived && book.Languages.All(x => x.Id != l.Id)).Select(l => l.Name));

            var rowIds = request.RowIds.Distinct().ToList();
            // Shelf and Floor are loaded so the returned DTO can show the full location.
            var rows = await unitOfWork.Rows.Query(asNoTracking: false)
                .Include(r => r.Shelf).ThenInclude(s => s.Floor)
                .Where(r => rowIds.Contains(r.Id))
                .ToListAsync(cancellationToken);
            EnsureAllFound("Row", rowIds, rows.Select(r => r.Id));

            book.Rows.Clear();
            foreach (var row in rows)
            {
                book.Rows.Add(row);
            }

            book.Authors.Clear();
            foreach (var author in authors)
            {
                book.Authors.Add(author);
            }

            book.Languages.Clear();
            foreach (var language in languages)
            {
                book.Languages.Add(language);
            }
        }

        // A book that already had a deleted author or language keeps it; no other book can be given it.
        private static void EnsureNotNewlyArchived(string kind, IEnumerable<string> names)
        {
            if (names.FirstOrDefault() is { } name)
            {
                throw new KeyNotFoundException($"{kind} '{name}' has been deleted and cannot be added to a book.");
            }
        }

        private static void EnsureAllFound(string name, IEnumerable<Guid> requested, IEnumerable<Guid> found)
        {
            var missing = requested.Except(found).ToList();
            if (missing.Count > 0)
            {
                throw new KeyNotFoundException($"{name} not found: {string.Join(", ", missing)}.");
            }
        }

        public Task<PagedResult<BookDto>> GetPageAsync(BookPageQuery query, CancellationToken cancellationToken = default)
        {
            var books = WithRelations(unitOfWork.Books.Query());

            if (query.GenreId is { } genreId)
            {
                books = books.Where(b => b.GenreId == genreId);
            }

            if (query.Status is { } status)
            {
                books = books.Where(b => b.Status == status);
            }

            if (query.Term is { } term)
            {
                var statuses = Enum.GetValues<BookStatus>()
                    .Where(s => (s == BookStatus.ReturnPending ? "return pending" : s.ToString().ToLowerInvariant()).Contains(term))
                    .ToList();

                books = books.Where(b =>
                    b.Title.ToLower().Contains(term)
                    || EF.Functions.Collate(b.Isbn, Paging.PlainCollation).ToLower().Contains(term)
                    || EF.Functions.Collate(b.Genre.Name, Paging.PlainCollation).ToLower().Contains(term)
                    || b.Authors.Any(a => a.Name.ToLower().Contains(term))
                    || b.Rows.Any(r =>
                        EF.Functions.Collate(r.Name, Paging.PlainCollation).ToLower().Contains(term)
                        || EF.Functions.Collate(r.Shelf.Name, Paging.PlainCollation).ToLower().Contains(term)
                        || EF.Functions.Collate(r.Shelf.Floor.Name, Paging.PlainCollation).ToLower().Contains(term))
                    || statuses.Contains(b.Status));
            }

            var sorts = new ColumnSorts<Book>(rows => rows.OrderBy(b => b.Title))
                .Add("title", b => b.Title)
                .Add("authors", b => b.Authors.Min(a => a.Name))
                .Add("genreName", b => b.Genre.Name)
                .Add("isbn", b => b.Isbn)
                .Add("status", b => b.Status)
                .Add("location", b => b.Rows.Min(r => r.Shelf.Floor.Name + " " + r.Shelf.Name + " " + r.Name))
                .Add("pages", b => b.Pages)
                .Add("dateAcquired", b => b.DateAcquired);

            return books.ToPageAsync(query, sorts, b => b.Id, BookMapper.ToDto, cancellationToken);
        }
    }
}
