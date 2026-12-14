using Sentry.AspNetCore;
using Serilog;

namespace LibraryManagementSystem.Server.Logging
{
    // Serilog writes the log; errors are also handed on to Sentry, which emails about new ones.
    public static class ApiLogging
    {
        public static WebApplicationBuilder AddApiLogging(this WebApplicationBuilder builder)
        {
            // Serilog prints everything itself, so the framework's own console writers go. Without this, passing log lines
            // on to the other providers (below) would print each one twice. Must come before UseSentry, which adds one.
            builder.Logging.ClearProviders();

            // writeToProviders: without it Serilog keeps every line to itself and an error that is only logged, such as a
            // failed reminder run or email, never reaches Sentry.
            builder.Host.UseSerilog((context, services, configuration) => configuration
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .WriteToConsole(json: !context.HostingEnvironment.IsDevelopment()),
                writeToProviders: true);

            // Unexpected errors go to Sentry when Sentry:Dsn (or SENTRY_DSN) is set; with no address it does nothing.
            // No user details are sent.
            builder.WebHost.UseSentry((SentryAspNetCoreOptions options) => SentryFilter.Apply(options));

            return builder;
        }
    }
}
