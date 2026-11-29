using System.Net;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LibraryManagementSystem.Server.Tests.Settings
{
    public class ReverseProxySettingsTests
    {
        private const string ProxyAddress = "10.0.0.1";
        private const string Visitor = "203.0.113.7";
        private const string EdgeProxy = "198.51.100.2";
        private const string Forged = "192.0.2.99";

        private static async Task<HttpContext> ForwardAsync(int hops, string forwardedFor)
        {
            var options = new ForwardedHeadersOptions();
            new ReverseProxySettings { Hops = hops }.Apply(options);

            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = IPAddress.Parse(ProxyAddress);
            context.Request.Scheme = "http";
            context.Request.Headers["X-Forwarded-For"] = forwardedFor;
            context.Request.Headers["X-Forwarded-Proto"] = "https";

            var middleware = new ForwardedHeadersMiddleware(
                _ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));
            await middleware.Invoke(context);

            return context;
        }

        [Fact]
        public void IsOffByDefault() => Assert.False(new ReverseProxySettings().IsEnabled);

        [Fact]
        public async Task OneHop_TakesTheVisitorsAddressAndScheme()
        {
            var context = await ForwardAsync(1, Visitor);

            Assert.Equal(IPAddress.Parse(Visitor), context.Connection.RemoteIpAddress);
            Assert.Equal("https", context.Request.Scheme);
        }

        [Fact]
        public async Task TwoHops_ReachesPastTheEdgeProxy()
        {
            var context = await ForwardAsync(2, $"{Visitor}, {EdgeProxy}");

            Assert.Equal(IPAddress.Parse(Visitor), context.Connection.RemoteIpAddress);
        }

        [Fact]
        public async Task EntriesBeyondTheHopCount_AreIgnored()
        {
            var context = await ForwardAsync(2, $"{Forged}, {Visitor}, {EdgeProxy}");

            Assert.Equal(IPAddress.Parse(Visitor), context.Connection.RemoteIpAddress);
            Assert.Equal(Forged, context.Request.Headers["X-Forwarded-For"].ToString());
        }
    }
}
