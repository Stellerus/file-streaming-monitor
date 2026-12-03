using FileStreaming.Application.Files;
using FileStreaming.Domain;
using Microsoft.AspNetCore.StaticFiles;

namespace FileStreaming.Infrastructure.Files;

/// <summary>Settings of the file storage (configuration section "Storage").</summary>
public sealed class StorageOptions
{
    /// <summary>Folder with the files of the catalog (environment variable Storage__Path).</summary>
    public string Path { get; set; } = "data/files";
}

/// <summary>
/// Read-only view of the storage folder. Only plain files directly inside the folder are visible; a resolved path
/// that would end up outside the folder is rejected even if the name looked valid (NFR-11, defence in depth).
/// </summary>
public sealed class FileSystemStorage : IFileStorage
{
    private const int BufferSize = 64 * 1024;
    private readonly FileExtensionContentTypeProvider _types = new();

    /// <summary>Opens the folder, creating it if it does not exist.</summary>
    public FileSystemStorage(StorageOptions options)
    {
        RootPath = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(options.Path));
        Directory.CreateDirectory(RootPath);
    }

    /// <summary>Absolute path of the storage folder.</summary>
    public string RootPath { get; }

    /// <inheritdoc />
    public IReadOnlyList<StoredFile> List() =>
        new DirectoryInfo(RootPath)
            .EnumerateFiles()
            .Where(f => !FileNameRules.IsHidden(f.Name))
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(ToStoredFile)
            .ToList();

    /// <inheritdoc />
    public StoredFile? Find(string name)
    {
        if (!FileNameRules.IsValid(name))
        {
            return null;
        }

        var file = Locate(name);
        return file is null ? null : ToStoredFile(file);
    }

    /// <inheritdoc />
    public Stream OpenRead(StoredFile file)
    {
        var info = Locate(file.Name) ?? throw new FileNotFoundException("The file disappeared from the storage folder.", file.Name);
        return new FileStream(
            info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
            BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
    }

    private FileInfo? Locate(string name)
    {
        var fullPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(RootPath, name));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(System.IO.Path.GetDirectoryName(fullPath), RootPath, comparison))
        {
            return null;
        }

        var file = new FileInfo(fullPath);
        return file.Exists ? file : null;
    }

    private StoredFile ToStoredFile(FileInfo f) => new(
        f.Name,
        f.Length,
        _types.TryGetContentType(f.Name, out var type) ? type : "application/octet-stream",
        new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero));
}
