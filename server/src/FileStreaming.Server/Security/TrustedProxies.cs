using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

/// <summary>
/// Real client address behind the admin web app's nginx and, on the public instance, Caddy in front of it.
/// X-Forwarded-For is trusted only from the addresses in Proxy:KnownNetworks (comma-separated CIDR; Docker Compose
/// gives the two proxy containers fixed addresses, see docker-compose.yml). From anyone else it is ignored, so
/// clients cannot fake their address to escape the rate limit.
/// </summary>
public static class TrustedProxies
{
    /// <summary>Configures forwarded headers from the "Proxy" section (read when the options are first used).</summary>
    public static IServiceCollection AddTrustedProxies(this IServiceCollection services)
    {
        services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            // Up to two proxies (Caddy → nginx → server). Entries are taken from the right only while they come from
            // a known proxy, so the first untrusted address — the real client — is the one the rate limit sees.
            options.ForwardLimit = 2;

            var networks = (configuration["Proxy:KnownNetworks"] ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var cidr in networks)
            {
                var parts = cidr.Split('/');
                var prefix = parts.Length == 2 ? int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : 32;
                options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse(parts[0]), prefix));
            }
        });
        return services;
    }
}
