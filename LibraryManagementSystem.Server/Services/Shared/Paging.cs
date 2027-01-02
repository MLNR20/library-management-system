using System.Globalization;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using LibraryManagementSystem.Server.Dtos.Paging;
using Microsoft.EntityFrameworkCore;

namespace LibraryManagementSystem.Server.Services.Shared
{
    public static class Paging
    {
        // Several name columns compare without regard to case (see ApplicationDbContext), and PostgreSQL cannot search
        // inside such a column. Searching reads them with this ordinary collation instead.
        public const string PlainCollation = "default";

        // Counts what the filters left, then reads one page of it. The tie breaker keeps rows that sort equal from moving
        // between pages.
        public static async Task<PagedResult<TDto>> ToPageAsync<T, TKey, TDto>(
            this IQueryable<T> rows,
            PageQuery query,
            ColumnSorts<T> sorts,
            Expression<Func<T, TKey>> tieBreaker,
            Func<T, TDto> map,
            CancellationToken cancellationToken)
        {
            var total = await rows.CountAsync(cancellationToken);
            var page = await sorts.Apply(rows, query)
                .ThenBy(tieBreaker)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .ToListAsync(cancellationToken);

            return new PagedResult<TDto>(page.Select(map).ToList(), total, query.Page, query.PageSize);
        }

        // For the few short lists that have to be sorted here, where "Room V" comes before "Room IX" (see NameOrder).
        public static PagedResult<T> ToPage<T>(this IEnumerable<T> sorted, PageQuery query)
        {
            var all = sorted.ToList();

            return new PagedResult<T>(
                all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList(), all.Count, query.Page, query.PageSize);
        }
    }

    // The columns one table can be sorted by, under the ids the client gives them.
    public sealed class ColumnSorts<T>(Func<IQueryable<T>, IOrderedQueryable<T>> unsorted)
    {
        private readonly Dictionary<string, Func<IQueryable<T>, bool, IOrderedQueryable<T>>> columns =
            new(StringComparer.OrdinalIgnoreCase);

        public ColumnSorts<T> Add<TKey>(string column, Expression<Func<T, TKey>> key)
        {
            columns[column] = (rows, descending) => descending ? rows.OrderByDescending(key) : rows.OrderBy(key);

            return this;
        }

        public IOrderedQueryable<T> Apply(IQueryable<T> rows, PageQuery query) =>
            query.Sort is { } column && columns.TryGetValue(column, out var sort) ? sort(rows, query.Desc) : unsorted(rows);
    }

    // Orders names the way people count them: "Room V" before "Room IX", and "Table 2" before "Table 10". The client's
    // compareNames does the same for the lists it sorts itself.
    public static partial class NameOrder
    {
        private static readonly StringComparer Numbers = StringComparer.Create(
            CultureInfo.InvariantCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);

        public static readonly IComparer<string> Instance =
            Comparer<string>.Create((a, b) => Numbers.Compare(WithArabicNumeral(a), WithArabicNumeral(b)));

        // A trailing Roman numeral up to XXXIX, as in "Reading Room IX".
        [GeneratedRegex(" (?=[IVX])(X{0,3})(IX|IV|V?I{0,3})$")]
        private static partial Regex RomanSuffix();

        private static string WithArabicNumeral(string name) => RomanSuffix().Replace(name, match =>
        {
            var units = match.Groups[2].Value;
            var unit = units switch
            {
                "IX" => 9,
                "IV" => 4,
                _ => units.StartsWith('V') ? 4 + units.Length : units.Length
            };

            return $" {match.Groups[1].Length * 10 + unit}";
        });
    }
}
