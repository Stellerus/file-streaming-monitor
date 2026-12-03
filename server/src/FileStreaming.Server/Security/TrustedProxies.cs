using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

/// <summary>
/// Real client address behind the admin web app's nginx (or another reverse proxy). X-Forwarded-For is trusted only
/// from the networks in Proxy:KnownNetworks (comma-separated CIDR, for example the Docker network 172.16.0.0/12);
/// from anyone else it is ignored, so clients cannot fake their address to escape the rate limit.
/// </summary>
public static class TrustedProxies
{
    /// <summary>Configures forwarded headers from the "Proxy" section (read when the options are first used).</summary>
    public static IServiceCollection AddTrustedProxies(this IServiceCollection services)
    {
        services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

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
