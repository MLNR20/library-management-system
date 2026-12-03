using LibraryManagementSystem.Server.Dtos.Genres;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Genres.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Services.Genres
{
    // Ranks genres by how many times their books have been borrowed. The database does the counting.
    public class GenrePopularityService(IUnitOfWork unitOfWork) : IGenrePopularityService
    {
        public async Task<IReadOnlyList<GenrePopularityDto>> GetAsync(CancellationToken cancellationToken = default)
        {
            var counts = await unitOfWork.Repository<Borrowing>().Query()
                .GroupBy(loan => new { loan.Book.GenreId, loan.Book.Genre.Name })
                .Select(loans => new { loans.Key.GenreId, loans.Key.Name, Count = loans.Count() })
                .OrderByDescending(genre => genre.Count)
                .ThenBy(genre => genre.Name)
                .ToListAsync(cancellationToken);

            return counts.Select(genre => new GenrePopularityDto(genre.GenreId, genre.Name, genre.Count)).ToList();
        }
    }
}
