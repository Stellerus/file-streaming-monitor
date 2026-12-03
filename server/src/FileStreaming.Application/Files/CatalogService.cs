using FileStreaming.Application.Common;
using FileStreaming.Application.Contracts;
using FileStreaming.Domain;

namespace FileStreaming.Application.Files;

/// <summary>File catalog use cases (US-1.1, US-1.2): list files, describe one file, resolve a file for delivery.</summary>
public sealed class CatalogService(IFileStorage storage)
{
    /// <summary>All visible files.</summary>
    public IReadOnlyList<FileItem> List() => storage.List().Select(ToItem).ToList();

    /// <summary>Details of one file, or an expected failure (invalid name, not found).</summary>
    public Result<FileItem> Describe(string name)
    {
        var resolved = Resolve(name);
        return resolved.IsSuccess ? ToItem(resolved.Value) : resolved.Error!;
    }

    /// <summary>The file to deliver, or an expected failure. The name rule is checked before the storage is touched.</summary>
    public Result<StoredFile> Resolve(string name)
    {
        if (!FileNameRules.IsValid(name))
        {
            return AppErrors.InvalidFileName();
        }

        var file = storage.Find(name);
        return file is null ? AppErrors.FileNotFound(name) : file;
    }

    /// <summary>Opens a resolved file for reading.</summary>
    public Stream Open(StoredFile file) => storage.OpenRead(file);

    private static FileItem ToItem(StoredFile f) => new(f.Name, f.Length, f.ContentType, f.ModifiedAt);
}
