using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Query;

namespace LibraryManagementSystem.Server.Tests.Fakes
{
    // Services call Entity Framework's ToListAsync and FirstOrDefaultAsync on what IRepository.Query returns, and a plain
    // list's AsQueryable throws on those. This is a list-backed query that supports them.
    public sealed class AsyncQueryable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public AsyncQueryable(IEnumerable<T> items) : base(items)
        {
        }

        public AsyncQueryable(Expression expression) : base(expression)
        {
        }

        IQueryProvider IQueryable.Provider => new AsyncProvider(this);

        public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;

            foreach (var item in this.AsEnumerable())
            {
                yield return item;
            }
        }

        private sealed class AsyncProvider(IQueryProvider inner) : IAsyncQueryProvider
        {
            private static readonly MethodInfo Run = typeof(IQueryProvider)
                .GetMethod(nameof(IQueryProvider.Execute), 1, [typeof(Expression)])!;

            private static readonly MethodInfo Completed = typeof(Task).GetMethod(nameof(Task.FromResult))!;

            public IQueryable CreateQuery(Expression expression) => new AsyncQueryable<T>(expression);

            public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new AsyncQueryable<TElement>(expression);

            public object? Execute(Expression expression) => inner.Execute(expression);

            public TResult Execute<TResult>(Expression expression) => inner.Execute<TResult>(expression);

            // TResult is a Task<something>: run the query now and wrap the answer.
            public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
            {
                var type = typeof(TResult).GetGenericArguments()[0];
                var value = Run.MakeGenericMethod(type).Invoke(inner, [expression]);

                return (TResult)Completed.MakeGenericMethod(type).Invoke(null, [value])!;
            }
        }
    }
}
