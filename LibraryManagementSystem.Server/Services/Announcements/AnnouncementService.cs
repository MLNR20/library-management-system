using LibraryManagementSystem.Server.Dtos.Announcements;
using LibraryManagementSystem.Server.Mapping;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Announcements.Interfaces;
using LibraryManagementSystem.Server.Services.Shared;
using Microsoft.EntityFrameworkCore;
using LibraryManagementSystem.Server.Dtos.Paging;
using System.Text.RegularExpressions;

namespace LibraryManagementSystem.Server.Services.Announcements
{
    public class AnnouncementService(IUnitOfWork unitOfWork) : IAnnouncementService
    {
        public async Task<IReadOnlyList<AnnouncementDto>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var announcements = await unitOfWork.Repository<Announcement>().Query()
                .Include(a => a.Floor)
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync(cancellationToken);

            return announcements.Select(AnnouncementMapper.ToDto).ToList();
        }

        public async Task<IReadOnlyList<AnnouncementDto>> GetLatestForEveryoneAsync(int count, CancellationToken cancellationToken = default)
        {
            var announcements = await unitOfWork.Repository<Announcement>().Query()
                .Include(a => a.Floor)
                .Where(a => a.FloorId == null)
                .OrderByDescending(a => a.CreatedAt)
                .Take(count)
                .ToListAsync(cancellationToken);

            return announcements.Select(AnnouncementMapper.ToDto).ToList();
        }

        public async Task<AnnouncementDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var announcement = await unitOfWork.Repository<Announcement>().Query()
                .Include(a => a.Floor)
                .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

            return announcement is null ? null : AnnouncementMapper.ToDto(announcement);
        }

        public async Task<AnnouncementDto> CreateAsync(AnnouncementRequest request, CancellationToken cancellationToken = default)
        {
            var announcement = AnnouncementMapper.ToEntity(request with { Body = RichText.Sanitize(request.Body) });
            announcement.Floor = await FindFloorAsync(request.FloorId, cancellationToken);

            await unitOfWork.Repository<Announcement>().AddAsync(announcement, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return AnnouncementMapper.ToDto(announcement);
        }

        public async Task<AnnouncementDto?> UpdateAsync(Guid id, AnnouncementRequest request, CancellationToken cancellationToken = default)
        {
            var announcement = await unitOfWork.Repository<Announcement>().Query(asNoTracking: false)
                .Include(a => a.Floor)
                .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
            if (announcement is null)
            {
                return null;
            }

            var floor = await FindFloorAsync(request.FloorId, cancellationToken);
            AnnouncementMapper.Apply(request with { Body = RichText.Sanitize(request.Body) }, announcement);
            announcement.Floor = floor;
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return AnnouncementMapper.ToDto(announcement);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var announcement = await unitOfWork.Repository<Announcement>().GetByIdAsync(id, cancellationToken);
            if (announcement is null)
            {
                return false;
            }

            unitOfWork.Repository<Announcement>().Remove(announcement);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return true;
        }

        private async Task<Floor?> FindFloorAsync(Guid? floorId, CancellationToken cancellationToken)
        {
            if (floorId is null)
            {
                return null;
            }

            return await unitOfWork.Floors.GetByIdAsync(floorId.Value, cancellationToken)
                ?? throw new KeyNotFoundException($"Floor {floorId} was not found.");
        }

        public Task<PagedResult<AnnouncementDto>> GetPageAsync(
            AnnouncementPageQuery query, CancellationToken cancellationToken = default)
        {
            var announcements = unitOfWork.Repository<Announcement>().Query().Include(a => a.Floor).AsQueryable();

            if (query.Floor == "library")
            {
                announcements = announcements.Where(a => a.FloorId == null);
            }
            else if (Guid.TryParse(query.Floor, out var floorId))
            {
                announcements = announcements.Where(a => a.FloorId == floorId);
            }

            if (query.Term is { } term)
            {
                var inText = RichText.TextPattern(term);
                var namesLibrary = "entire library".Contains(term);

                announcements = announcements.Where(a =>
                    a.Title.ToLower().Contains(term)
                    || (a.Floor != null && EF.Functions.Collate(a.Floor.Name, Paging.PlainCollation).ToLower().Contains(term))
                    || (namesLibrary && a.FloorId == null)
                    || Regex.IsMatch(a.Body, inText, RegexOptions.IgnoreCase | RegexOptions.Singleline));
            }

            var sorts = new ColumnSorts<Announcement>(rows => rows.OrderByDescending(a => a.CreatedAt))
                .Add("title", a => a.Title)
                .Add("floor", a => a.Floor == null ? "Entire library" : a.Floor.Name)
                .Add("body", a => a.Body)
                .Add("createdAt", a => a.CreatedAt);

            return announcements.ToPageAsync(query, sorts, a => a.Id, AnnouncementMapper.ToDto, cancellationToken);
        }
    }
}
