/// <summary>
/// Requires "Authorization: Bearer &lt;token&gt;". Only the live stream also accepts the query parameter access_token,
/// because browser EventSource connections cannot set headers; everywhere else a token in the URL is ignored, so it
/// does not end up in URLs, browser history or proxy logs without need.
/// </summary>
public sealed class AdminTokenFilter(AdminToken token) : IEndpointFilter
{
    /// <summary>The only route that accepts the token in the query string.</summary>
    public const string StreamPath = "/api/admin/monitoring/stream";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        string? presented = null;

        var authorization = http.Request.Headers.Authorization.ToString();
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            presented = authorization["Bearer ".Length..].Trim();
        }
        else if (http.Request.Path.Equals(StreamPath, StringComparison.OrdinalIgnoreCase)
                 && http.Request.Query.TryGetValue("access_token", out var fromQuery))
        {
            presented = fromQuery.ToString();
        }

        if (!token.Matches(presented))
        {
            http.Response.Headers.WWWAuthenticate = "Bearer";
            return Problems.Unauthorized();
        }

        return await next(context);
    }
}
