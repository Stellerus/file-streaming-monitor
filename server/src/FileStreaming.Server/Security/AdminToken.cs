using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Administrator token (US-6.5, NFR-10). Read from configuration key Admin:Token (environment variable Admin__Token);
/// never stored in the repository. When it is not set, a random token is generated for this run and written to the log.
/// </summary>
public sealed class AdminToken
{
    private readonly byte[] _token;

    public AdminToken(IConfiguration configuration, ILogger<AdminToken> logger)
    {
        var configured = configuration["Admin:Token"];
        if (string.IsNullOrWhiteSpace(configured))
        {
            configured = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            logger.LogWarning(
                "Admin:Token is not set. Temporary administrator token for this run: {Token}",
                configured);
        }

        _token = Encoding.UTF8.GetBytes(configured.Trim());
    }

    public bool Matches(string? presented) =>
        presented is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(presented), _token);
}
