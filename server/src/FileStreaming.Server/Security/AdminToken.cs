using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Administrator token (US-6.5, NFR-10). Never stored in the repository. Configuration, in order of preference:
/// <list type="bullet">
/// <item>Admin:TokenSha256 (Admin__TokenSha256): hex SHA-256 of the token, so the server never holds the token itself;</item>
/// <item>Admin:Token (Admin__Token / ADMIN_TOKEN in .env): the token; the server keeps only its hash in memory;</item>
/// <item>neither: a random token is generated for this run and written once to the log (development only).</item>
/// </list>
/// Presented tokens are hashed and compared in constant time. A plain SHA-256 is enough here because the token is a
/// long random value; salts protect short human passwords, which this design does not use.
/// </summary>
public sealed class AdminToken
{
    private readonly byte[] _hash;

    /// <summary>Reads the configuration and prepares the hash.</summary>
    public AdminToken(IConfiguration configuration, ILogger<AdminToken> logger)
    {
        var configuredHash = configuration["Admin:TokenSha256"];
        if (!string.IsNullOrWhiteSpace(configuredHash))
        {
            _hash = Convert.FromHexString(configuredHash.Trim());
            return;
        }

        var token = configuration["Admin:Token"];
        if (string.IsNullOrWhiteSpace(token))
        {
            token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            logger.LogWarning(
                "Admin:Token is not set. Temporary administrator token for this run: {Token}. Set ADMIN_TOKEN in .env for any shared setup",
                token);
        }

        else if (token.Trim().Length < MinimumLength)
        {
            logger.LogWarning(
                "Admin:Token is shorter than {MinimumLength} characters; use a long random value (e.g. openssl rand -hex 16)",
                MinimumLength);
        }

        _hash = Hash(token.Trim());
    }

    /// <summary>Shorter tokens are accepted (tests, local runs) but logged as a warning.</summary>
    public const int MinimumLength = 16;

    /// <summary>True when <paramref name="presented"/> is the administrator token.</summary>
    public bool Matches(string? presented) =>
        !string.IsNullOrEmpty(presented) && CryptographicOperations.FixedTimeEquals(Hash(presented), _hash);

    /// <summary>SHA-256 of a token (also the value expected in Admin:TokenSha256, as hex).</summary>
    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
