using LibraryManagementSystem.Server.Dtos.News;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.News.Interfaces;
using LibraryManagementSystem.Server.Services.Shared;
using Microsoft.EntityFrameworkCore;
using LibraryManagementSystem.Server.Dtos.Paging;
using System.Text.RegularExpressions;

namespace LibraryManagementSystem.Server.Services.News
{
    public class FaqService(IUnitOfWork unitOfWork) : IFaqService
    {
        public async Task<IReadOnlyList<FaqDto>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var faqs = await unitOfWork.Repository<Faq>().Query()
                .OrderBy(f => f.Position)
                .ThenBy(f => f.CreatedAt)
                .ToListAsync(cancellationToken);

            return faqs.Select(NewsMapper.ToDto).ToList();
        }

        public async Task<FaqDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var faq = await unitOfWork.Repository<Faq>().GetByIdAsync(id, cancellationToken);

            return faq is null ? null : NewsMapper.ToDto(faq);
        }

        public async Task<FaqDto> CreateAsync(FaqRequest request, CancellationToken cancellationToken = default)
        {
            var faq = NewsMapper.ToEntity(request with { Answer = RichText.Sanitize(request.Answer) });
            await unitOfWork.Repository<Faq>().AddAsync(faq, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return NewsMapper.ToDto(faq);
        }

        public async Task<FaqDto?> UpdateAsync(Guid id, FaqRequest request, CancellationToken cancellationToken = default)
        {
            var faq = await unitOfWork.Repository<Faq>().Query(asNoTracking: false)
                .FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
            if (faq is null)
            {
                return null;
            }

            NewsMapper.Apply(request with { Answer = RichText.Sanitize(request.Answer) }, faq);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return NewsMapper.ToDto(faq);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var faq = await unitOfWork.Repository<Faq>().GetByIdAsync(id, cancellationToken);
            if (faq is null)
            {
                return false;
            }

            unitOfWork.Repository<Faq>().Remove(faq);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return true;
        }

        public Task<PagedResult<FaqDto>> GetPageAsync(PageQuery query, CancellationToken cancellationToken = default)
        {
            var faqs = unitOfWork.Repository<Faq>().Query();

            if (query.Term is { } term)
            {
                var inText = RichText.TextPattern(term);

                faqs = faqs.Where(f =>
                    f.Question.ToLower().Contains(term)
                    || Regex.IsMatch(f.Answer, inText, RegexOptions.IgnoreCase | RegexOptions.Singleline));
            }

            var sorts = new ColumnSorts<Faq>(rows => rows.OrderBy(f => f.Position).ThenBy(f => f.CreatedAt))
                .Add("position", f => f.Position)
                .Add("question", f => f.Question)
                .Add("answer", f => f.Answer);

            return faqs.ToPageAsync(query, sorts, f => f.Id, NewsMapper.ToDto, cancellationToken);
        }
    }
}
