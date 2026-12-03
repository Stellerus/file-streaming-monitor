/// <summary>
/// "--health" mode of the server binary, used by the container health check. Asks the running server for /health on
/// the loopback interface and returns the exit code: 0 healthy, 1 not healthy. Runtime images without a shell or curl
/// can still check themselves this way.
/// </summary>
public static class HealthCheckCommand
{
    /// <summary>Command-line argument that selects this mode.</summary>
    public const string Argument = "--health";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    /// <summary>Performs the check and returns the exit code.</summary>
    public static async Task<int> RunAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = Timeout };
            using var response = await client.GetAsync($"http://127.0.0.1:{Port()}/health");
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception)
        {
            return 1;
        }
    }

    /// <summary>First port of ASPNETCORE_HTTP_PORTS (the variable the server itself listens on), default 8080.</summary>
    internal static string Port()
    {
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
        var first = ports?.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrEmpty(first) ? "8080" : first;
    }
}
