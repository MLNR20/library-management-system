using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;

namespace LibraryManagementSystem.Server.Services.Books
{
    // Loans, reservations and penalty fees are history that names the book, so such a book cannot be deleted. The database
    // refuses it too; asking first turns that into an answer the librarian can read.
    public class BookDeletionValidator(IUnitOfWork unitOfWork)
    {
        public async Task EnsureCanDeleteAsync(Book book, CancellationToken cancellationToken = default)
        {
            var id = book.Id;
            if (await unitOfWork.Repository<Borrowing>().AnyAsync(b => b.BookId == id, cancellationToken)
                || await unitOfWork.Repository<BookReservation>().AnyAsync(r => r.BookId == id, cancellationToken)
                || await unitOfWork.Repository<PenaltyFee>().AnyAsync(f => f.BookId == id, cancellationToken))
            {
                throw new BookHasHistoryException(book.Title);
            }
        }
    }

    // ConflictExceptionHandler answers this with a 409 and ProblemType, which the client recognises.
    public class BookHasHistoryException(string title) : InvalidOperationException(
        $"'{title}' has loan or reservation history, so it cannot be deleted. The history has to be kept. " +
        "If the book is no longer in the library, mark it as Lost or Damaged instead.")
    {
        public const string ProblemType = "urn:lms:book-has-history";
    }
}
