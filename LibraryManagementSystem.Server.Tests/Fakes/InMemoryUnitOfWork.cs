using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Repositories;

namespace LibraryManagementSystem.Server.Tests.Fakes
{
    // IUnitOfWork over InMemoryRepository. It has no transactions on purpose: code that needs one is tested against
    // PostgreSQL (see UnitOfWorkTransactionTests).
    public sealed class InMemoryUnitOfWork : IUnitOfWork
    {
        private readonly Dictionary<Type, IStagedChanges> repositories = [];

        public int Saves { get; private set; }

        // Set to make the next saves fail, as an unreachable database would.
        public Exception? SaveFailure { get; set; }

        public IRepository<Book> Books => Repository<Book>();

        public IRepository<Genre> Genres => Repository<Genre>();

        public IRepository<Author> Authors => Repository<Author>();

        public IRepository<Language> Languages => Repository<Language>();

        public IRepository<Floor> Floors => Repository<Floor>();

        public IRepository<Shelf> Shelves => Repository<Shelf>();

        public IRepository<Row> Rows => Repository<Row>();

        public IRepository<Section> Sections => Repository<Section>();

        public IRepository<T> Repository<T>() where T : class => Fake<T>();

        // The same repository with its saved Items in reach, for arranging and checking a test.
        public InMemoryRepository<T> Fake<T>() where T : class
        {
            if (!repositories.TryGetValue(typeof(T), out var repository))
            {
                repository = new InMemoryRepository<T>();
                repositories[typeof(T)] = repository;
            }

            return (InMemoryRepository<T>)repository;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (SaveFailure is not null)
            {
                return Task.FromException<int>(SaveFailure);
            }

            Saves++;
            foreach (var repository in repositories.Values)
            {
                repository.Apply();
            }

            return Task.FromResult(0);
        }

        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Test transactions against PostgreSQL.");

        public Task ExecuteSerializableAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Test transactions against PostgreSQL.");
    }
}
