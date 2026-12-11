using LibraryManagementSystem.Server.Dtos.Books;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Books;
using LibraryManagementSystem.Server.Services.News;
using Riok.Mapperly.Abstractions;

namespace LibraryManagementSystem.Server.Mapping
{
    [Mapper]
    [UseStaticMapper(typeof(AuthorMapper))]
    [UseStaticMapper(typeof(LanguageMapper))]
    [UseStaticMapper(typeof(RowMapper))]
    public static partial class BookMapper
    {
        // GenreName is flattened from Genre.Name; the book must be loaded with its Genre, Authors, Languages
        // and Rows (each row with its Shelf and Floor).
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        [MapProperty(nameof(Book.RowVersion), nameof(BookDto.Version))]
        [MapProperty(nameof(Book.CoverFileName), nameof(BookDto.CoverUrl), Use = nameof(CoverUrlFor))]
        public static partial BookDto ToDto(Book book);

        // Not a default mapping, or Mapperly would run every string? through it, such as the edition.
        [UserMapping(Default = false)]
        private static string? CoverUrlFor(string? fileName) => fileName is null ? null : NewsImageStore.UrlFor(fileName);

        // Genre, Authors, Languages and Rows are resolved from their ids by BookService, not mapped here. Status is not
        // mapped either: Book.ChangeCondition applies it through the state machine. Nor is Version: BookService compares
        // it, and only the database sets the book's own.
        [MapperRequiredMapping(RequiredMappingStrategy.Source)]
        [MapperIgnoreSource(nameof(BookRequest.AuthorIds))]
        [MapperIgnoreSource(nameof(BookRequest.LanguageIds))]
        [MapperIgnoreSource(nameof(BookRequest.RowIds))]
        [MapperIgnoreSource(nameof(BookRequest.Status))]
        [MapperIgnoreSource(nameof(BookRequest.Version))]
        public static partial Book ToEntity(BookRequest request);

        [MapperRequiredMapping(RequiredMappingStrategy.Source)]
        [MapperIgnoreSource(nameof(BookRequest.AuthorIds))]
        [MapperIgnoreSource(nameof(BookRequest.LanguageIds))]
        [MapperIgnoreSource(nameof(BookRequest.RowIds))]
        [MapperIgnoreSource(nameof(BookRequest.Status))]
        [MapperIgnoreSource(nameof(BookRequest.Version))]
        public static partial void Apply(BookRequest request, [MappingTarget] Book book);
    }
}
