namespace FileStreaming.Application.Files;

/// <summary>A file in the storage folder.</summary>
/// <param name="Name">File name.</param>
/// <param name="Length">Size in bytes.</param>
/// <param name="ContentType">Media type derived from the extension.</param>
/// <param name="ModifiedAt">Last change on disk (UTC).</param>
public sealed record StoredFile(string Name, long Length, string ContentType, DateTimeOffset ModifiedAt)
{
    /// <summary>
    /// Validator for conditional and resumed requests (ETag): changes whenever the size or the modification time
    /// changes, so If-Range never mixes two versions of a file.
    /// </summary>
    public string EntityTag => $"\"{Length:x}-{ModifiedAt.UtcTicks:x}\"";
}

/// <summary>Port to the file storage (implemented by the file system in the infrastructure layer).</summary>
public interface IFileStorage
{
    /// <summary>Visible files of the storage folder, sorted by name (case-insensitive).</summary>
    IReadOnlyList<StoredFile> List();

    /// <summary>The file with this exact name, or null when it does not exist or would be outside the folder.</summary>
    StoredFile? Find(string name);

    /// <summary>Opens the file for sequential, asynchronous reading.</summary>
    Stream OpenRead(StoredFile file);
}
