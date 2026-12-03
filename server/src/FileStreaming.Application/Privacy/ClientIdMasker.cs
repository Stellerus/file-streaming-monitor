using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace FileStreaming.Application.Privacy;

/// <summary>
/// Pseudonymises client ids (installation ids are personal data when linked to a device, BA section 2.8).
/// The same id always gives the same pseudonym while the key is the same, so log lines can still be correlated.
/// </summary>
public interface IClientIdMasker
{
    /// <summary>The pseudonym of <paramref name="clientId"/>, or null for null.</summary>
    string? Mask(string? clientId);
}

/// <summary>Settings of personal-data handling (configuration section "Privacy").</summary>
public sealed class PrivacyOptions
{
    /// <summary>
    /// Secret key for client-id pseudonyms (environment variable Privacy__ClientIdKey). When it is empty, a random key
    /// is generated at start-up, so pseudonyms change with every restart. Discarding the key after an experiment
    /// series leaves only anonymous ids, as the BA requires.
    /// </summary>
    public string? ClientIdKey { get; set; }
}

/// <summary>
/// HMAC-SHA256 pseudonyms: "c_" followed by the first 12 hexadecimal characters of the HMAC. A keyed hash is used
/// because a plain hash of a short id could be reversed by trying every possible id.
/// </summary>
public sealed class HmacClientIdMasker : IClientIdMasker
{
    /// <summary>Prefix of every pseudonym.</summary>
    public const string Prefix = "c_";

    private const int HexLength = 12;
    private readonly byte[] _key;

    /// <summary>Creates the masker; logs a warning when a random key has to be generated.</summary>
    public HmacClientIdMasker(PrivacyOptions options, ILogger<HmacClientIdMasker> logger)
    {
        if (string.IsNullOrWhiteSpace(options.ClientIdKey))
        {
            _key = RandomNumberGenerator.GetBytes(32);
            logger.LogWarning("Privacy:ClientIdKey is not set; client-id pseudonyms use a random key for this run.");
        }
        else
        {
            _key = Encoding.UTF8.GetBytes(options.ClientIdKey);
        }
    }

    /// <inheritdoc />
    public string? Mask(string? clientId)
    {
        if (clientId is null)
        {
            return null;
        }

        var hash = HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(clientId));
        return Prefix + Convert.ToHexString(hash, 0, HexLength / 2).ToLowerInvariant();
    }
}
