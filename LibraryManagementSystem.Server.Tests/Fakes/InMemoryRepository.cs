using System.Linq.Expressions;
using LibraryManagementSystem.Server.Repositories;

namespace LibraryManagementSystem.Server.Tests.Fakes
{
    // IRepository<T> over a list, for testing services without a database. As with the real one, Add and Remove only
    // stage a change; InMemoryUnitOfWork.SaveChangesAsync applies it. It cannot imitate what the database does (unique
    // indexes, cascades, concurrency tokens), and Include does nothing: set up related objects on the entities.
    public sealed class InMemoryRepository<T> : IRepository<T>, IStagedChanges where T : class
    {
        private readonly List<T> added = [];
        private readonly List<T> removed = [];

        // What has been saved.
        public List<T> Items { get; } = [];

        public IQueryable<T> Query(bool asNoTracking = true) => new AsyncQueryable<T>(Items);

        public Task<T?> GetByIdAsync(object id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(item => id.Equals(IdOf(item))));

        public Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<T>>(Items.ToList());

        public Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<T>>(Items.Where(predicate.Compile()).ToList());

        public Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(predicate.Compile()));

        public Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Any(predicate.Compile()));

        public Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(predicate is null ? Items.Count : Items.Count(predicate.Compile()));

        public Task AddAsync(T entity, CancellationToken cancellationToken = default)
        {
            // Entity Framework gives a new entity its Guid key when it is added.
            var key = typeof(T).GetProperty("Id");
            if (key?.GetValue(entity) is Guid id && id == Guid.Empty)
            {
                key.SetValue(entity, Guid.NewGuid());
            }

            added.Add(entity);

            return Task.CompletedTask;
        }

        public async Task AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
        {
            foreach (var entity in entities)
            {
                await AddAsync(entity, cancellationToken);
            }
        }

        // Entities are the stored objects themselves, so a change to one is already there.
        public void Update(T entity)
        {
        }

        public void Remove(T entity) => removed.Add(entity);

        public void RemoveRange(IEnumerable<T> entities) => removed.AddRange(entities);

        public void Apply()
        {
            Items.AddRange(added);
            Items.RemoveAll(removed.Contains);
            added.Clear();
            removed.Clear();
        }

        private static object? IdOf(T item) => typeof(T).GetProperty("Id")?.GetValue(item);
    }

    // What InMemoryUnitOfWork needs from each of its repositories when saving.
    public interface IStagedChanges
    {
        void Apply();
    }
}
