using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Osuld.Library;

public static class MapIndex
{
    // Validate with the same rules as the picker before making an archive
    // visible. The input may be a non-seekable stream from a document provider.
    public static Task ImportAsync(Stream input, string filename, string root, CancellationToken token = default)
        => Task.Run(async () =>
        {
            if (!filename.EndsWith(".osz", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            root = Directory.CreateDirectory(root).FullName;
            string staging = Path.Join(root, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                                                         4096, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    var buffer = new byte[65536];
                    int count;
                    while ((count = await input.ReadAsync(buffer, token)) != 0)
                    {
                        hash.AppendData(buffer, 0, count);
                        await output.WriteAsync(buffer.AsMemory(0, count), token);
                    }
                }

                token.ThrowIfCancellationRequested();
                if (!new Scan(root, "", MapSource.Local, token).HasSongs(new FileInfo(staging)))
                    throw new InvalidDataException();
                token.ThrowIfCancellationRequested();
                var target = Path.Join(root, Convert.ToHexStringLower(hash.GetHashAndReset()) + ".osz");
                if (!File.Exists(target)) File.Move(staging, target);
            }
            finally { File.Delete(staging); }
        }, token);

    /// <summary>Scan on a worker; no game objects or open files are retained.</summary>
    public static Task<IReadOnlyList<MapEntry>> ScanAsync(MapSource source, string root, string cacheDirectory,
                                                          CancellationToken token = default)
        => Task.Run<IReadOnlyList<MapEntry>>(() =>
        {
            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            cacheDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cacheDirectory));
            if (!Directory.Exists(root))
                throw new DirectoryNotFoundException(root);

            if (source == MapSource.Stable && MapFiles.Resolve(root, "Songs", ignoreCase: true) is { } songs)
                root = songs;

            var scan = new Scan(root, cacheDirectory, source, token);
            return scan.Run();
        }, token);

    private sealed class Scan(string root, string cacheDirectory, MapSource source, CancellationToken token)
    {
        private readonly Dictionary<string, CachedMap> current = new();
        private readonly Dictionary<string, MapEntry> entries = new();
        private Dictionary<string, CachedMap>? previous;
        private bool addedOrChanged;

        public IReadOnlyList<MapEntry> Run()
        {
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{source}:{root}")));
            string cache = Path.Join(cacheDirectory, $"maps-v2-{id}.json");
            try
            {
                using var stream = File.OpenRead(cache);
                previous = JsonSerializer.Deserialize(stream, CacheContext.Default.DictionaryStringCachedMap);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // A missing, inaccessible or invalid cache only affects scan speed.
            }

            if (source == MapSource.Lazer)
            {
                LazerIndex.Enumerate(root, token, (files, name, stars) =>
                {
                    if (files.Find(name, MapFiles.MapSizeLimit) is { } file)
                        Add(files, name, file, stars: stars);
                });
            }
            else
                ScanDirectory();

            token.ThrowIfCancellationRequested();
            // Every cached map that survived the scan is in current. A count
            // change without new entries means some difficulties were removed.
            if (addedOrChanged || previous?.Count != current.Count)
                SaveCache(cache);
            return entries.Values.OrderBy(e => e.Artist, StringComparer.OrdinalIgnoreCase)
                          .ThenBy(e => e.Title, StringComparer.OrdinalIgnoreCase)
                          .ThenBy(e => e.ApproachRate)
                          .ThenBy(e => e.Version, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private void ScanDirectory()
        {
            var folders = new Stack<DirectoryInfo>();
            folders.Push(new DirectoryInfo(root));
            var files = new FolderFiles(root);
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
            while (folders.TryPop(out var folder))
            {
                foreach (var item in folder.EnumerateFileSystemInfos("*", options))
                {
                    token.ThrowIfCancellationRequested();
                    if (item is DirectoryInfo subdir)
                    {
                        if (!string.Equals(item.FullName, cacheDirectory, StringComparison.OrdinalIgnoreCase))
                            folders.Push(subdir);
                        continue;
                    }

                    var file = (FileInfo)item;
                    if (file.Extension.Equals(".osu", StringComparison.OrdinalIgnoreCase))
                        Add(files, Relative(file), file);
                    else if (file.Extension.Equals(".osz", StringComparison.OrdinalIgnoreCase))
                        ScanArchive(file);
                }
            }
        }

        private string Relative(FileInfo file) => Path.GetRelativePath(root, file.FullName).Replace('\\', '/');

        public bool HasSongs(FileInfo file)
        {
            ScanArchive(file);
            return entries.Count != 0;
        }

        private void ScanArchive(FileInfo file)
        {
            try
            {
                using var zip = ZipFile.OpenRead(file.FullName);
                var files = new ArchiveFiles(root, Relative(file));
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in zip.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    if (item.Length is > 0 and <= MapFiles.MediaSizeLimit && MapFiles.Normalize(item.FullName) is { } name)
                        names.Add(name);
                }

                foreach (var item in zip.Entries)
                    if (item.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase) && MapFiles.Normalize(item.FullName) is { } name)
                        Add(files, name, file, item, names);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // An unfinished or corrupt download must not hide other sets.
            }
        }

        private void Add(MapFiles files, string name, FileInfo file, ZipArchiveEntry? item = null,
                         HashSet<string>? names = null, double? stars = null)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                string key = item == null ? file.FullName : file.FullName + "\0" + name;
                if (previous?.TryGetValue(key, out var cached) != true || cached == null ||
                    cached.Timestamp != file.LastWriteTimeUtc.Ticks || cached.Size != file.Length)
                {
                    using var stream = item == null ? files.Open(name, MapFiles.MapSizeLimit)
                                                    : ArchiveFiles.ReadEntry(item, MapFiles.MapSizeLimit);
                    if (stream == null)
                        return;
                    cached = new CachedMap(file.LastWriteTimeUtc.Ticks, file.Length, MapMetadata.Parse(stream));
                    addedOrChanged = true;
                }

                current[key] = cached;
                if (cached.Metadata is not { } metadata || string.IsNullOrEmpty(metadata.Id))
                    return;

                var entry = new MapEntry(files, name, metadata, stars);
                if (entry.ResolveFile(metadata.AudioFilename) is not { } audio)
                    return;

                // Only stat the audio here. Open it for playback on demand.
                if (files is DiskFiles disk ? disk.Find(audio, MapFiles.MediaSizeLimit) != null : names!.Contains(audio))
                    entries.TryAdd(metadata.Id, entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // Skip a removed or unreadable difficulty.
            }
        }

        private void SaveCache(string path)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(cacheDirectory);
                using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write))
                    JsonSerializer.Serialize(stream, current, CacheContext.Default.DictionaryStringCachedMap);
                File.Move(temp, path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The index remains usable in memory.
                try { File.Delete(temp); }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}

internal sealed record CachedMap(long Timestamp, long Size, MapMetadata? Metadata);

[JsonSourceGenerationOptions(RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(Dictionary<string, CachedMap>))]
internal partial class CacheContext : JsonSerializerContext;
