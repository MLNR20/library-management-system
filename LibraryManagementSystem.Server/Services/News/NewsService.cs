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
    public class NewsService(IUnitOfWork unitOfWork, INewsImageStore images) : INewsService
    {
        public async Task<IReadOnlyList<NewsPostDto>> GetAllAsync(int? take = null, CancellationToken cancellationToken = default)
        {
            var query = unitOfWork.Repository<NewsPost>().Query().OrderByDescending(n => n.CreatedAt);
            var posts = await (take is null ? query : query.Take(take.Value)).ToListAsync(cancellationToken);

            return posts.Select(NewsMapper.ToDto).ToList();
        }

        public async Task<NewsPostDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var post = await unitOfWork.Repository<NewsPost>().GetByIdAsync(id, cancellationToken);

            return post is null ? null : NewsMapper.ToDto(post);
        }

        public async Task<NewsPostDto> CreateAsync(NewsPostRequest request, CancellationToken cancellationToken = default)
        {
            EnsureImageExists(request.ImageFileName);

            var post = NewsMapper.ToEntity(request with { Body = RichText.Sanitize(request.Body) });
            await unitOfWork.Repository<NewsPost>().AddAsync(post, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return NewsMapper.ToDto(post);
        }

        public async Task<NewsPostDto?> UpdateAsync(Guid id, NewsPostRequest request, CancellationToken cancellationToken = default)
        {
            var post = await unitOfWork.Repository<NewsPost>().Query(asNoTracking: false)
                .FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
            if (post is null)
            {
                return null;
            }

            // Keeping the same image needs no check; a new one must exist.
            if (request.ImageFileName != post.ImageFileName)
            {
                EnsureImageExists(request.ImageFileName);
            }

            var previousImage = post.ImageFileName;
            NewsMapper.Apply(request with { Body = RichText.Sanitize(request.Body) }, post);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            // The old file is only removed once the article no longer points at it.
            if (previousImage is not null && previousImage != post.ImageFileName)
            {
                images.Delete(previousImage);
            }

            return NewsMapper.ToDto(post);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var post = await unitOfWork.Repository<NewsPost>().GetByIdAsync(id, cancellationToken);
            if (post is null)
            {
                return false;
            }

            unitOfWork.Repository<NewsPost>().Remove(post);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            if (post.ImageFileName is not null)
            {
                images.Delete(post.ImageFileName);
            }

            return true;
        }

        private void EnsureImageExists(string? fileName)
        {
            if (fileName is not null && !images.Exists(fileName))
            {
                throw new KeyNotFoundException("The cover image was not found. Upload it again.");
            }
        }

        public Task<PagedResult<NewsPostDto>> GetPageAsync(PageQuery query, CancellationToken cancellationToken = default)
        {
            var posts = unitOfWork.Repository<NewsPost>().Query();

            if (query.Term is { } term)
            {
                var inText = RichText.TextPattern(term);

                posts = posts.Where(n =>
                    n.Title.ToLower().Contains(term)
                    || Regex.IsMatch(n.Body, inText, RegexOptions.IgnoreCase | RegexOptions.Singleline));
            }

            var sorts = new ColumnSorts<NewsPost>(rows => rows.OrderByDescending(n => n.CreatedAt))
                .Add("title", n => n.Title)
                .Add("body", n => n.Body)
                .Add("createdAt", n => n.CreatedAt);

            return posts.ToPageAsync(query, sorts, n => n.Id, NewsMapper.ToDto, cancellationToken);
        }
    }
}
