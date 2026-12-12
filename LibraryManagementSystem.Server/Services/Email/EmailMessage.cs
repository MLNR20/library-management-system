namespace LibraryManagementSystem.Server.Services.Email
{
    // Body is plain text.
    public record EmailMessage(string To, string Subject, string Body);
}
