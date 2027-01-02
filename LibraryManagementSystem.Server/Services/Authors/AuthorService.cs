using LibraryManagementSystem.Server.Dtos.Authors;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Authors.Interfaces;
using Microsoft.EntityFrameworkCore;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Services.Shared;
using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Services.Authors
{
    public class AuthorService(IUnitOfWork unitOfWork) : IAuthorService
    {
        public async Task<IReadOnlyList<AuthorDto>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var authors = await unitOfWork.Authors.Query().OrderBy(a => a.Name).ToListAsync(cancellationToken);

            return authors.Select(AuthorMapper.ToDto).ToList();
        }

        public async Task<AuthorDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var author = await unitOfWork.Authors.GetByIdAsync(id, cancellationToken);

            return author is null ? null : AuthorMapper.ToDto(author);
        }

        public async Task<AuthorDto> CreateAsync(AuthorRequest request, CancellationToken cancellationToken = default)
        {
            var author = AuthorMapper.ToEntity(request);

            await unitOfWork.Authors.AddAsync(author, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return AuthorMapper.ToDto(author);
        }

        public async Task<AuthorDto?> UpdateAsync(Guid id, AuthorRequest request, CancellationToken cancellationToken = default)
        {
            var author = await unitOfWork.Authors.GetByIdAsync(id, cancellationToken);
            if (author is null)
            {
                return null;
            }

            AuthorMapper.Apply(request, author);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return AuthorMapper.ToDto(author);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var author = await unitOfWork.Authors.GetByIdAsync(id, cancellationToken);
            if (author is null)
            {
                return false;
            }

            // Removing one that books use would silently take it off all of them, so that one is archived instead.
            if (await unitOfWork.Books.AnyAsync(b => b.Authors.Any(x => x.Id == id), cancellationToken))
            {
                author.IsArchived = true;
            }
            else
            {
                unitOfWork.Authors.Remove(author);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);

            return true;
        }

        public Task<PagedResult<AuthorDto>> GetPageAsync(PageQuery query, CancellationToken cancellationToken = default)
        {
            // Deleted authors that books still use are not listed.
            var authors = unitOfWork.Authors.Query().Where(a => !a.IsArchived);

            if (query.Term is { } term)
            {
                authors = authors.Where(a => a.Name.ToLower().Contains(term));
            }

            var sorts = new ColumnSorts<Author>(rows => rows.OrderBy(a => a.Name)).Add("name", a => a.Name);

            return authors.ToPageAsync(query, sorts, a => a.Id, AuthorMapper.ToDto, cancellationToken);
        }
    }
}
