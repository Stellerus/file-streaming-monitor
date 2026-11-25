using Microsoft.AspNetCore.Mvc;

/// <summary>Publishes the API contract (docs/api/reference/openapi.yaml) with Swagger UI and Redoc (US-6.2, NFR-16).</summary>
public static class DocumentationEndpoints
{
    public static void MapDocumentation(this WebApplication app)
    {
        var specPath = FindSpec(app.Environment.ContentRootPath);

        app.MapGet("/", () => Results.Redirect("/docs"));

        app.MapGet("/openapi.yaml", () => specPath is null
            ? Results.Problem(new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "API specification file not found" })
            : Results.Text(File.ReadAllText(specPath), "application/yaml"));

        app.MapGet("/swagger", () => Results.Content(DocumentationPages.SwaggerUi, "text/html"));
        app.MapGet("/docs", () => Results.Content(DocumentationPages.Redoc, "text/html"));
    }

    /// <summary>Looks for docs/api/reference/openapi.yaml next to the binaries (Docker image) or in a parent folder (repository).</summary>
    public static string? FindSpec(string contentRoot)
    {
        foreach (var start in new[] { AppContext.BaseDirectory, contentRoot })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "docs", "api", "reference", "openapi.yaml");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
