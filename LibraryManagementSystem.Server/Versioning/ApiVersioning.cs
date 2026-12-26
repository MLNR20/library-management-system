using System.Text.RegularExpressions;
using Asp.Versioning;

namespace LibraryManagementSystem.Server.Versioning
{
    // The version is part of the address: /api/v1/books. Every controller declares [ApiVersion] and puts
    // v{version:apiVersion} in its route. The SignalR hub and the /health checks are not versioned.
    public static partial class ApiVersioning
    {
        public static IServiceCollection AddUrlApiVersioning(this IServiceCollection services)
        {
            services
                .AddApiVersioning(options =>
                {
                    options.DefaultApiVersion = new ApiVersion(1, 0);
                    options.ApiVersionReader = new UrlSegmentApiVersionReader();
                    // Responses list what is served, in an api-supported-versions header.
                    options.ReportApiVersions = true;
                })
                .AddMvc()
                // The OpenAPI document shows /api/v1/... rather than a version parameter.
                .AddApiExplorer(options =>
                {
                    options.GroupNameFormat = "'v'VVV";
                    options.SubstituteApiVersionInUrl = true;
                })
                .AddOpenApi();

            return services;
        }

        /// <summary>
        /// Answers an address with no version (/api/books) as version 1, so that pages already open in a browser and
        /// other callers from before versioning keep working. Must run before UseRouting.
        /// </summary>
        public static IApplicationBuilder UseUnversionedApiAsV1(this IApplicationBuilder app) =>
            app.Use((context, next) =>
            {
                context.Request.Path = ToVersionedPath(context.Request.Path);
                return next(context);
            });

        /// <summary>
        /// An /api address that nothing serves, such as a version that does not exist, is a 404 and not the website.
        /// </summary>
        public static void MapUnknownApiAsNotFound(this IEndpointRouteBuilder endpoints) =>
            endpoints.MapFallback("/api/{**path}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound))
                // Reads only, like the website's own fallback, so a wrong method on a real address stays a 405.
                .WithMetadata(new HttpMethodMetadata([HttpMethods.Get, HttpMethods.Head]));

        public static PathString ToVersionedPath(PathString path)
        {
            if (!path.StartsWithSegments("/api", out var rest)
                || rest.Value is null or "" or "/"
                || rest.StartsWithSegments("/hubs")
                || VersionSegment().IsMatch(rest.Value))
            {
                return path;
            }

            return new PathString("/api/v1").Add(rest);
        }

        [GeneratedRegex(@"^/v\d+(\.\d+)?(/|$)", RegexOptions.IgnoreCase)]
        private static partial Regex VersionSegment();
    }
}
