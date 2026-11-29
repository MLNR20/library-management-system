using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.HttpOverrides;

namespace LibraryManagementSystem.Server.Settings
{
    // Bound from the "ReverseProxy" configuration section.
    public class ReverseProxySettings
    {
        public const string SectionName = "ReverseProxy";

        // How many proxies stand between the visitor and this app; 0 (the default) means none, and the forwarded
        // headers are ignored. Behind a proxy every request arrives from the proxy's address, so without this all
        // visitors share one rate limit. Set it no higher than the real number: anyone can write the extra entries.
        [Range(0, 10)]
        public int Hops { get; set; }

        public bool IsEnabled => Hops > 0;

        // Takes the visitor's address and scheme from X-Forwarded-For and X-Forwarded-Proto.
        public void Apply(ForwardedHeadersOptions options)
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = Hops;

            // A hosting service's proxy addresses are not fixed, so they are trusted by position, not by address.
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        }
    }
}
