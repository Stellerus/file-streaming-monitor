namespace FileStreaming.Domain;

/// <summary>
/// Which file names a client may ask for (NFR-11). A valid name is a bare file name: no directory parts, no dot
/// segments, no hidden files. This keeps every request inside the storage folder.
/// </summary>
public static class FileNameRules
{
    /// <summary>Longest file name stored in a session record.</summary>
    public const int MaxStoredLength = 255;

    /// <summary>True when <paramref name="name"/> is a bare, visible file name.</summary>
    public static bool IsValid(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not ("." or "..")
        && name.IndexOfAny(['/', '\\', '\0']) < 0
        && !IsHidden(name);

    /// <summary>Hidden files (names starting with a dot) are never listed or delivered.</summary>
    public static bool IsHidden(string name) => name.StartsWith('.');

    /// <summary>Shortens a name that came from a request so that a session record stays bounded.</summary>
    public static string ForRecord(string name) => name.Length <= MaxStoredLength ? name : name[..MaxStoredLength];
}
