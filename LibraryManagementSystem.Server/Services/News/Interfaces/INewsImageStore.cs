namespace LibraryManagementSystem.Server.Services.News.Interfaces
{
    public interface INewsImageStore
    {
        /// <summary>Checks that the upload really is an allowed image, stores it under a new name and returns that name.</summary>
        Task<string> SaveAsync(IFormFile file, CancellationToken cancellationToken = default);

        bool Exists(string fileName);

        /// <summary>The stored file and its content type, or null when there is no such image.</summary>
        (Stream Content, string ContentType)? Open(string fileName);

        void Delete(string fileName);
    }
}
