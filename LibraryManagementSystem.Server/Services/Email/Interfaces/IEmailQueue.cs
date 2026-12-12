namespace LibraryManagementSystem.Server.Services.Email.Interfaces
{
    public interface IEmailQueue
    {
        // Returns at once; the message is sent in the background.
        void Enqueue(EmailMessage message);
    }
}
