using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Services.Reservations.Interfaces;
using Microsoft.EntityFrameworkCore;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Services.Shared;

namespace LibraryManagementSystem.Server.Services.Reservations
{
    public class StudyTableService(IUnitOfWork unitOfWork) : IStudyTableService
    {
        public async Task<IReadOnlyList<StudyTableDto>> GetAllAsync(bool includeInactive, CancellationToken cancellationToken = default)
        {
            IQueryable<StudyTable> tables = unitOfWork.Repository<StudyTable>().Query().Include(t => t.Section);
            if (!includeInactive)
            {
                tables = tables.Where(t => t.IsActive);
            }

            return (await tables.OrderBy(t => t.Name).ToListAsync(cancellationToken)).Select(ToDto).ToList();
        }

        public async Task<StudyTableDto> CreateAsync(StudyTableRequest request, CancellationToken cancellationToken = default)
        {
            var table = new StudyTable { Id = Guid.NewGuid() };
            await ApplyAsync(table, request, cancellationToken);

            await unitOfWork.Repository<StudyTable>().AddAsync(table, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return ToDto(table);
        }

        public async Task<StudyTableDto?> UpdateAsync(Guid id, StudyTableRequest request, CancellationToken cancellationToken = default)
        {
            StudyTable? table = null;

            // Checking the new room and moving the table must act as one step, or an approval made at the same moment could
            // book the table or the room in between. Approvals are serializable too, so the two see each other.
            await unitOfWork.ExecuteSerializableAsync(async token =>
            {
                table = await unitOfWork.Repository<StudyTable>().Query(asNoTracking: false)
                    .Include(t => t.Section)
                    .FirstOrDefaultAsync(t => t.Id == id, token);
                if (table is null)
                {
                    return;
                }

                var previousSectionId = table.SectionId;
                await ApplyAsync(table, request, token);
                if (table.Section is { } room && room.Id != previousSectionId)
                {
                    await EnsureNoClashAsync(table, room, token);
                }

                await unitOfWork.SaveChangesAsync(token);
            }, cancellationToken);

            return table is null ? null : ToDto(table);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var table = await unitOfWork.Repository<StudyTable>().GetByIdAsync(id, cancellationToken);
            if (table is null)
            {
                return false;
            }

            if (await unitOfWork.Repository<TableReservation>().AnyAsync(r => r.TableId == id, cancellationToken))
            {
                throw new InvalidOperationException("A table with reservations cannot be deleted. Take it out of service instead.");
            }

            unitOfWork.Repository<StudyTable>().Remove(table);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return true;
        }

        private async Task EnsureNoClashAsync(StudyTable table, Section room, CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            var approvedOnTable = await unitOfWork.Repository<TableReservation>().Query()
                .Where(r => r.TableId == table.Id && r.Status == ReservationStatus.Approved && r.EndUtc > now)
                .ToListAsync(cancellationToken);
            var approvedOnRoom = await unitOfWork.Repository<RoomReservation>().Query()
                .Where(r => r.SectionId == room.Id && r.Status == ReservationStatus.Approved && r.EndUtc > now)
                .ToListAsync(cancellationToken);

            table.EnsureNoClashWithRoom(room, approvedOnTable, approvedOnRoom);
        }

        // Copies the request onto the table. The section, when given, must exist and be a reading room.
        private async Task ApplyAsync(StudyTable table, StudyTableRequest request, CancellationToken cancellationToken)
        {
            Section? section = null;
            if (request.SectionId is { } sectionId)
            {
                section = await unitOfWork.Sections.GetByIdAsync(sectionId, cancellationToken)
                    ?? throw new KeyNotFoundException($"Section {sectionId} was not found.");
                StudyTable.EnsureSectionAllowsTables(section);
            }

            table.Name = request.Name.Trim();
            table.Seats = request.Seats;
            table.IsActive = request.IsActive;
            table.Section = section;
            table.SectionId = section?.Id;
        }

        private static StudyTableDto ToDto(StudyTable table) =>
            new(table.Id, table.Name, table.Seats, table.IsActive, table.SectionId, table.Section?.Name);

        public async Task<PagedResult<StudyTableDto>> GetPageAsync(
            TablePageQuery query, bool includeInactive, CancellationToken cancellationToken = default)
        {
            IQueryable<StudyTable> tables = unitOfWork.Repository<StudyTable>().Query().Include(t => t.Section);
            if (!includeInactive)
            {
                tables = tables.Where(t => t.IsActive);
            }

            if (query.SectionId is { } sectionId)
            {
                tables = tables.Where(t => t.SectionId == sectionId);
            }

            if (query.Active is { } active)
            {
                tables = tables.Where(t => t.IsActive == active);
            }

            if (query.Term is { } term)
            {
                tables = tables.Where(t =>
                    EF.Functions.Collate(t.Name, Paging.PlainCollation).ToLower().Contains(term)
                    || (t.Section != null && EF.Functions.Collate(t.Section.Name, Paging.PlainCollation).ToLower().Contains(term)));
            }

            // Sorted here, not in the database, so that "Table 2" stays ahead of "Table 10".
            var found = (await tables.ToListAsync(cancellationToken)).Select(ToDto);
            var sorted = query.Sort switch
            {
                "seats" => query.Desc ? found.OrderByDescending(t => t.Seats) : found.OrderBy(t => t.Seats),
                "section" => OrderByName(found, t => t.SectionName ?? "", query.Desc),
                "status" => query.Desc ? found.OrderByDescending(t => !t.IsActive) : found.OrderBy(t => !t.IsActive),
                "name" => OrderByName(found, t => t.Name, query.Desc),
                _ => OrderByName(found, t => t.Name, false)
            };

            return sorted.ThenBy(t => t.Name, NameOrder.Instance).ThenBy(t => t.Id).ToPage(query);
        }

        private static IOrderedEnumerable<StudyTableDto> OrderByName(
            IEnumerable<StudyTableDto> tables, Func<StudyTableDto, string> name, bool descending) =>
            descending ? tables.OrderByDescending(name, NameOrder.Instance) : tables.OrderBy(name, NameOrder.Instance);
    }
}
