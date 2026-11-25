using System.Globalization;
using System.Threading.RateLimiting;

/// <summary>
/// Rate limit of the administrator API: a fixed window of RateLimit:AdminPermitPerMinute requests (default 300)
/// per client IP address. File delivery is not limited, so experiments are not distorted.
/// A rejected request gets 429 with Retry-After and a Problem Details body with code "rate_limited".
/// </summary>
public static class RateLimits
{
    public const string AdminPolicy = "admin";
    public const int DefaultAdminPermitPerMinute = 300;

    public static IServiceCollection AddAdminRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(AdminPolicy, http =>
            {
                var permit = http.RequestServices.GetRequiredService<IConfiguration>()
                    .GetValue("RateLimit:AdminPermitPerMinute", DefaultAdminPermitPerMinute);
                return RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
            });

            options.OnRejected = async (context, _) =>
            {
                var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? (int)Math.Ceiling(retryAfter.TotalSeconds)
                    : 60;
                context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                await Problems.TooManyRequests(seconds).ExecuteAsync(context.HttpContext);
            };
        });
}
