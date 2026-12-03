using System.Text.Json;

namespace FileStreaming.Application.Common;

/// <summary>JSON settings of the contract: camelCase names, as in docs/api/reference/openapi.yaml.</summary>
public static class JsonDefaults
{
    /// <summary>Web defaults (camelCase, case-insensitive reading).</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
