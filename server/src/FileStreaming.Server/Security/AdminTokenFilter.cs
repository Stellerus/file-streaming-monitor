/// <summary>
/// Requires "Authorization: Bearer &lt;token&gt;". The query parameter access_token is also accepted because
/// browser EventSource connections cannot set headers.
/// </summary>
public sealed class AdminTokenFilter(AdminToken token) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        string? presented = null;

        var authorization = http.Request.Headers.Authorization.ToString();
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            presented = authorization["Bearer ".Length..].Trim();
        }
        else if (http.Request.Query.TryGetValue("access_token", out var fromQuery))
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
