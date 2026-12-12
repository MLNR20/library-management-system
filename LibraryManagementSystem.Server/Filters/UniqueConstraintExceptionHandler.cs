using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LibraryManagementSystem.Server.Filters
{
    // Turns a PostgreSQL unique-index violation (duplicate ISBN, genre name, ...) into a 409 instead of a 500.
    public class UniqueConstraintExceptionHandler : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } })
            {
                return false;
            }

            await Results
                .Problem(statusCode: StatusCodes.Status409Conflict, detail: "A record with the same unique value already exists.")
                .ExecuteAsync(httpContext);

            return true;
        }
    }
}
