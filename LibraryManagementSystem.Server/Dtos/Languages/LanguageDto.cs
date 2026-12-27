namespace LibraryManagementSystem.Server.Dtos.Languages
{
    public record LanguageDto(Guid Id, string Name, string? Code, bool IsArchived = false);
}
