/// <summary>HTML shells for the documentation viewers; the viewers load from a CDN, the contract from /openapi.yaml.</summary>
public static class DocumentationPages
{
    public const string SwaggerUi = """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>File Streaming Monitor API – Swagger UI</title>
          <link rel="stylesheet" href="https://unpkg.com/swagger-ui-dist@5.17.14/swagger-ui.css">
        </head>
        <body>
          <div id="swagger-ui"></div>
          <script src="https://unpkg.com/swagger-ui-dist@5.17.14/swagger-ui-bundle.js"></script>
          <script>
            window.onload = () => SwaggerUIBundle({ url: '/openapi.yaml', dom_id: '#swagger-ui', persistAuthorization: true });
          </script>
        </body>
        </html>
        """;

    public const string Redoc = """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>File Streaming Monitor API – Reference</title>
          <style>body { margin: 0; }</style>
        </head>
        <body>
          <redoc spec-url="/openapi.yaml"></redoc>
          <script src="https://cdn.jsdelivr.net/npm/redoc@2.1.5/bundles/redoc.standalone.js"></script>
        </body>
        </html>
        """;
}
