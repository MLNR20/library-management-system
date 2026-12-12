using LibraryManagementSystem.Server.Services.News.Interfaces;
using Microsoft.AspNetCore.Http;

namespace LibraryManagementSystem.Server.Tests.Fakes
{
    // Remembers which image names exist and which were deleted; nothing touches the disk.
    internal sealed class FakeImageStore : INewsImageStore
    {
        public HashSet<string> Stored { get; } = [];

        public List<string> Deleted { get; } = [];

        public Task<string> SaveAsync(IFormFile file, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public bool Exists(string fileName) => Stored.Contains(fileName);

        public (Stream Content, string ContentType)? Open(string fileName) => null;

        public void Delete(string fileName) => Deleted.Add(fileName);
    }
}
