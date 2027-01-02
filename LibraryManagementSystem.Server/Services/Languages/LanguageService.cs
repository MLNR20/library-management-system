using LibraryManagementSystem.Server.Dtos.Languages;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Languages.Interfaces;
using Microsoft.EntityFrameworkCore;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Services.Shared;
using LibraryManagementSystem.Server.Models;

namespace LibraryManagementSystem.Server.Services.Languages
{
    public class LanguageService(IUnitOfWork unitOfWork) : ILanguageService
    {
        public async Task<IReadOnlyList<LanguageDto>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var languages = await unitOfWork.Languages.Query().OrderBy(l => l.Name).ToListAsync(cancellationToken);

            return languages.Select(LanguageMapper.ToDto).ToList();
        }

        public async Task<LanguageDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var language = await unitOfWork.Languages.GetByIdAsync(id, cancellationToken);

            return language is null ? null : LanguageMapper.ToDto(language);
        }

        public async Task<LanguageDto> CreateAsync(LanguageRequest request, CancellationToken cancellationToken = default)
        {
            // Names are unique, so adding an archived language again brings it back.
            var archived = await unitOfWork.Languages.Query(asNoTracking: false)
                .FirstOrDefaultAsync(l => l.IsArchived && l.Name == request.Name, cancellationToken);
            if (archived is not null)
            {
                LanguageMapper.Apply(request, archived);
                archived.IsArchived = false;
                await unitOfWork.SaveChangesAsync(cancellationToken);

                return LanguageMapper.ToDto(archived);
            }

            var language = LanguageMapper.ToEntity(request);

            await unitOfWork.Languages.AddAsync(language, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return LanguageMapper.ToDto(language);
        }

        public async Task<LanguageDto?> UpdateAsync(Guid id, LanguageRequest request, CancellationToken cancellationToken = default)
        {
            var language = await unitOfWork.Languages.GetByIdAsync(id, cancellationToken);
            if (language is null)
            {
                return null;
            }

            LanguageMapper.Apply(request, language);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return LanguageMapper.ToDto(language);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var language = await unitOfWork.Languages.GetByIdAsync(id, cancellationToken);
            if (language is null)
            {
                return false;
            }

            // Removing one that books use would silently take it off all of them, so that one is archived instead.
            if (await unitOfWork.Books.AnyAsync(b => b.Languages.Any(x => x.Id == id), cancellationToken))
            {
                language.IsArchived = true;
            }
            else
            {
                unitOfWork.Languages.Remove(language);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);

            return true;
        }

        public Task<PagedResult<LanguageDto>> GetPageAsync(PageQuery query, CancellationToken cancellationToken = default)
        {
            var languages = unitOfWork.Languages.Query().Where(l => !l.IsArchived);

            if (query.Term is { } term)
            {
                languages = languages.Where(l =>
                    EF.Functions.Collate(l.Name, Paging.PlainCollation).ToLower().Contains(term)
                    || (l.Code != null && l.Code.ToLower().Contains(term)));
            }

            var sorts = new ColumnSorts<Language>(rows => rows.OrderBy(l => l.Name))
                .Add("name", l => l.Name)
                .Add("code", l => l.Code ?? "");

            return languages.ToPageAsync(query, sorts, l => l.Id, LanguageMapper.ToDto, cancellationToken);
        }
    }
}
