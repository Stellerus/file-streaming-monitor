using Microsoft.AspNetCore.StaticFiles;

/// <summary>
/// Read-only view of the storage folder. Only plain files directly inside the folder are visible;
/// names that could point outside it are rejected (NFR-11).
/// </summary>
public sealed class FileCatalog
{
    private readonly FileExtensionContentTypeProvider _types = new();

    public string RootPath { get; }

    public FileCatalog(IConfiguration configuration)
    {
        RootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configuration["Storage:Path"] ?? "data/files"));
        Directory.CreateDirectory(RootPath);
    }

    public IReadOnlyList<FileItem> List() =>
        new DirectoryInfo(RootPath)
            .EnumerateFiles()
            .Where(f => !IsHidden(f.Name))
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(ToItem)
            .ToList();

    public FileItem? Describe(string name)
    {
        var file = Find(name);
        return file is null ? null : ToItem(file);
    }

    public string ContentTypeOf(string name) =>
        _types.TryGetContentType(name, out var type) ? type : "application/octet-stream";

    /// <summary>A valid name is a bare file name: no directory parts, no dot segments, no hidden files.</summary>
    public static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not ("." or "..")
        && name.IndexOfAny(['/', '\\', '\0']) < 0
        && !IsHidden(name);

    /// <summary>Returns the file, or null when it does not exist or is not inside the storage folder.</summary>
    public FileInfo? Find(string name)
    {
        if (!IsValidName(name))
        {
            return null;
        }

        var fullPath = Path.GetFullPath(Path.Combine(RootPath, name));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(Path.GetDirectoryName(fullPath), RootPath, comparison))
        {
            return null;
        }

        var file = new FileInfo(fullPath);
        return file.Exists ? file : null;
    }

    private FileItem ToItem(FileInfo f) => new(
        f.Name,
        f.Length,
        ContentTypeOf(f.Name),
        new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero));

    private static bool IsHidden(string name) => name.StartsWith('.');
}
