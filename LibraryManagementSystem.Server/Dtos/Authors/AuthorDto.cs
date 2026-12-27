namespace LibraryManagementSystem.Server.Dtos.Authors
{
    public record AuthorDto(Guid Id, string Name, bool IsArchived = false);
}
