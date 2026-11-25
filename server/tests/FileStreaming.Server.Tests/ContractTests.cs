using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FileStreaming.Server.Tests;

/// <summary>Keeps docs/api/reference/openapi.yaml and the implemented routes in step (NFR-16: 100 % of endpoints documented).</summary>
public partial class ContractTests(StorageFactory factory) : IClassFixture<StorageFactory>
{
    [Fact]
    public void Every_documented_operation_is_implemented_and_every_api_route_is_documented()
    {
        _ = factory.CreateClient();

        var implemented = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(e =>
                (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(method => $"{method} {Normalize(e.RoutePattern.RawText ?? "")}"))
            .Where(op => op.Contains(" /api/") || op.EndsWith(" /health"))
            .Order()
            .ToList();

        var documented = ReadDocumentedOperations().Order().ToList();

        Assert.Equal(documented, implemented);
    }

    private static string Normalize(string route) =>
        RouteConstraint().Replace("/" + route.TrimStart('/'), "{$1}");

    private static IEnumerable<string> ReadDocumentedOperations()
    {
        var spec = DocumentationEndpoints.FindSpec(AppContext.BaseDirectory)
                   ?? throw new FileNotFoundException("docs/api/reference/openapi.yaml not found");

        var inPaths = false;
        string? path = null;
        foreach (var line in File.ReadLines(spec))
        {
            if (line.StartsWith("paths:"))
            {
                inPaths = true;
                continue;
            }

            if (!inPaths)
            {
                continue;
            }

            if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && !line.StartsWith('#'))
            {
                yield break; // next top-level section
            }

            var pathMatch = PathLine().Match(line);
            if (pathMatch.Success)
            {
                path = pathMatch.Groups[1].Value;
                continue;
            }

            var methodMatch = MethodLine().Match(line);
            if (methodMatch.Success && path is not null)
            {
                yield return $"{methodMatch.Groups[1].Value.ToUpperInvariant()} {path}";
            }
        }
    }

    [GeneratedRegex(@"\{(\w+):[^}]+\}")]
    private static partial Regex RouteConstraint();

    [GeneratedRegex(@"^  (/\S*):\s*$")]
    private static partial Regex PathLine();

    [GeneratedRegex(@"^    (get|put|post|delete|patch):\s*$")]
    private static partial Regex MethodLine();
}
