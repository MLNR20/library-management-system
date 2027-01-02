using System.Reflection;
using Asp.Versioning;
using LibraryManagementSystem.Server.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LibraryManagementSystem.Server.Tests.Services
{
    public class ApiVersioningTests
    {
        public static TheoryData<Type> Controllers() => new(
            typeof(Program).Assembly.GetTypes().Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(ControllerBase))));

        // A controller added without these would be left out of /api/v1.
        [Theory]
        [MemberData(nameof(Controllers))]
        public void Every_controller_is_versioned(Type controller)
        {
            Assert.NotEmpty(controller.GetCustomAttributes<ApiVersionAttribute>());
            Assert.StartsWith("api/v{version:apiVersion}/", controller.GetCustomAttribute<RouteAttribute>()?.Template);
        }

        [Theory]
        [InlineData("/api/books", "/api/v1/books")]
        [InlineData("/api/books/5", "/api/v1/books/5")]
        [InlineData("/API/auth/refresh", "/api/v1/auth/refresh")]
        [InlineData("/api/vendors", "/api/v1/vendors")]
        [InlineData("/api/v1/books", "/api/v1/books")]
        [InlineData("/api/v2/books", "/api/v2/books")]
        [InlineData("/api/V1.0/books", "/api/V1.0/books")]
        [InlineData("/api/hubs/borrowings", "/api/hubs/borrowings")]
        [InlineData("/api/hubs/borrowings/negotiate", "/api/hubs/borrowings/negotiate")]
        [InlineData("/api", "/api")]
        [InlineData("/apiary/books", "/apiary/books")]
        [InlineData("/health/ready", "/health/ready")]
        [InlineData("/books", "/books")]
        public void An_address_without_a_version_is_read_as_version_1(string requested, string served) =>
            Assert.Equal(served, ApiVersioning.ToVersionedPath(new PathString(requested)).Value);
    }
}
