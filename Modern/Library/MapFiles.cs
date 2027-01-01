using System.IO.Compression;

namespace Osuld.Library;

/// <summary>Map references are relative to the containing set, never absolute OS paths.</summary>
internal abstract class MapFiles
{
    internal const int MapSizeLimit = 16 * 1024 * 1024;
    internal const int StoryboardSizeLimit = 48 * 1024 * 1024;
    internal const int MediaSizeLimit = 256 * 1024 * 1024;

    internal abstract Stream? Open(string relativePath, int limit);
    internal abstract Stream? OpenStoryboard(string chart);

    protected static bool IsStoryboard(string path, string chart) =>
        path.EndsWith(".osb", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(chart), StringComparison.OrdinalIgnoreCase);

    internal static string? Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name[0] is '/' or '\\' || name.Contains(':') || name.Contains('\0'))
            return null;

        var parts = name.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (part == ".")
                continue;
            if (part == ".." || (OperatingSystem.IsWindows() && part.TrimEnd(' ', '.').Length != part.Length))
                return null;
        }
        var result = string.Join('/', parts.Where(p => p != "."));
        return result.Length == 0 ? null : result;
    }

    // Reject links even if they appeared after indexing. Legacy maps frequently
    // use inconsistent casing, including in intermediate directory names.
    internal static string? Resolve(string root, string relativePath, bool ignoreCase = false)
    {
        // Also validate names supplied by the directory enumerator. A backslash
        // is a literal filename character on Unix and a path separator in .osu.
        if (Normalize(relativePath) != relativePath)
            return null;

        string path = root;
        foreach (string part in relativePath.Split('/'))
        {
            string next = Path.Join(path, part);
            if (ignoreCase && !Path.Exists(next) && Directory.Exists(path))
            {
                next = Directory.EnumerateFileSystemEntries(path)
                    .FirstOrDefault(p => string.Equals(Path.GetFileName(p), part, StringComparison.OrdinalIgnoreCase)) ?? next;
            }

            if (!Path.Exists(next) || (File.GetAttributes(next) & FileAttributes.ReparsePoint) != 0)
                return null;

            path = next;
        }
        return path;
    }
}

internal abstract class DiskFiles : MapFiles
{
    internal abstract string? GetPath(string relativePath);

    internal FileInfo? Find(string relativePath, int limit)
    {
        if (GetPath(relativePath) is not { } path)
            return null;

        var info = new FileInfo(path);
        return info.Exists && info.Length > 0 && info.Length <= limit ? info : null;
    }

    internal override Stream? Open(string relativePath, int limit)
        => Find(relativePath, limit)?.Open(FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
}

internal sealed class FolderFiles(string root) : DiskFiles
{
    internal override string? GetPath(string relativePath) => Resolve(root, relativePath, ignoreCase: true);

    internal override Stream? OpenStoryboard(string chart)
    {
        if (GetPath(chart) is not { } path || Path.GetDirectoryName(path) is not { } dir) return null;
        var file = Directory.EnumerateFiles(dir).Where(f => f.EndsWith(".osb", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return file == null ? null : Open(Path.GetRelativePath(root, file).Replace('\\', '/'), StoryboardSizeLimit);
    }
}

internal sealed class LazerFiles(string root, Dictionary<string, string> hashes) : DiskFiles
{
    internal override Stream? OpenStoryboard(string chart)
    {
        string? path = hashes.Keys.Where(f => IsStoryboard(f, chart)).Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return path == null ? null : Open(path, StoryboardSizeLimit);
    }

    internal override string? GetPath(string relativePath)
    {
        if (!hashes.TryGetValue(relativePath, out var hash))
            return null;

        return Resolve(root, $"files/{hash[..1]}/{hash[..2]}/{hash}");
    }
}

internal sealed class ArchiveFiles(string root, string archive) : MapFiles
{
    internal override Stream? OpenStoryboard(string chart)
    {
        var path = Resolve(root, archive);
        if (path == null) return null;
        using var zip = ZipFile.OpenRead(path);
        var item = zip.Entries.Where(i => Normalize(i.FullName) is { } n && IsStoryboard(n, chart))
            .OrderBy(i => i.FullName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return item == null ? null : ReadEntry(item, StoryboardSizeLimit);
    }

    internal override Stream? Open(string relativePath, int limit)
    {
        var path = Resolve(root, archive);
        if (path == null)
            return null;

        using var zip = ZipFile.OpenRead(path);
        var item = zip.GetEntry(relativePath) ?? zip.Entries.FirstOrDefault(e =>
            string.Equals(Normalize(e.FullName), relativePath, StringComparison.OrdinalIgnoreCase));

        return item == null ? null : ReadEntry(item, limit);
    }

    // Keep streams seekable for the audio decoder. No archive entry is extracted
    // to disk. Read at most the advertised size, even for malformed zip files.
    internal static MemoryStream? ReadEntry(ZipArchiveEntry item, int limit)
    {
        if (item.Length > limit)
            return null;

        using var stream = item.Open();
        byte[] bytes = new byte[(int)item.Length];
        stream.ReadExactly(bytes);
        return new MemoryStream(bytes, writable: false);
    }
}
