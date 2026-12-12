namespace LibraryManagementSystem.Server.Logging
{
    // Returns the request's id in an X-Request-Id header. It is the same id ASP.NET Core writes on every log line the
    // request causes (the RequestId field), so a user can quote it from a failed page and a log search finds everything
    // that request did. Error responses also carry it as "requestId" (see AddProblemDetails in Program.cs).
    public class RequestIdMiddleware(RequestDelegate next)
    {
        public const string HeaderName = "X-Request-Id";

        public Task InvokeAsync(HttpContext context)
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[HeaderName] = context.TraceIdentifier;

                return Task.CompletedTask;
            });

            return next(context);
        }
    }
}
