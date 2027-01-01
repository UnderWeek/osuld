using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Osuld.Library;

namespace Osuld;

// Android document providers can return content:// URIs and iOS grants scoped
// access. Keep the picker grant alive while copying a private offline snapshot.
internal static class MobileFolders
{
    private const string prefix = "snapshot-";

    // Only prune directories this importer created in private storage.
    // Keep every remembered source, including ones not currently selected.
    internal static void CleanSnapshots()
    {
        string parent = Path.Combine(SongLibrary.Cache, "imports");
        if (!Directory.Exists(parent)) return;
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in Enum.GetValues<MapSource>()) keep.Add(SongLibrary.PathFor(source));
        try
        {
            foreach (string path in Directory.EnumerateDirectories(parent, prefix + "*"))
                if (!keep.Contains(path) && Guid.TryParseExact(Path.GetFileName(path)[prefix.Length..], "N", out _))
                    _ = Task.Run(() => RemoveSnapshot(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void RemoveSnapshot(string path)
    {
        try { Directory.Delete(path, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Retry on next launch. */ }
    }

    public static async Task<string> Copy(IStorageFolder folder, MapSource kind, string cache, CancellationToken token)
    {
        // Keep pending copies away from the default local library. A cancelled
        // setup must not publish the copy on the next local rescan.
        var target = Path.Combine(cache, "imports", prefix + Guid.NewGuid().ToString("N"));
        try
        {
            if (kind == MapSource.Lazer)
            {
                using var database = await folder.GetFileAsync("client.realm");
                using var blobs = await folder.GetFolderAsync("files");
                if (database == null || blobs == null) throw new InvalidDataException();
            }
            using var songs = kind == MapSource.Stable ? await folder.GetFolderAsync("Songs") : null;
            await CopyTree(songs ?? folder, target, 0);
            token.ThrowIfCancellationRequested();
            return target;
        }
        catch
        {
            await Task.Run(() => RemoveSnapshot(target));
            throw;
        }

        async Task CopyTree(IStorageFolder source, string destination, int depth)
        {
            if (source.TryGetLocalPath() is { } dir && Path.GetFullPath(dir) == target) return;
            if (depth > 32) throw new IOException("Folder nesting limit exceeded.");
            Directory.CreateDirectory(destination);
            await foreach (var item in source.GetItemsAsync().WithCancellation(token))
            {
                using var owned = item;
                if (item.Name.StartsWith(prefix, StringComparison.Ordinal) &&
                    Guid.TryParseExact(item.Name[prefix.Length..], "N", out _)) continue;
                token.ThrowIfCancellationRequested();
                string name = item.Name;
                if (name.Length == 0 || name is "." or ".." || name.IndexOfAny(['/', '\\', ':']) >= 0) continue;
                if (kind == MapSource.Lazer && depth == 0 && name != "files" && name != "client.realm") continue;
                string path = Path.Combine(destination, name);
                if (item is IStorageFolder sub)
                    await CopyTree(sub, path, depth + 1);
                else if (item is IStorageFile file)
                {
                    if (kind != MapSource.Lazer && Path.GetExtension(name).ToLowerInvariant() is not
                        (".osu" or ".osz" or ".osf2" or ".osb" or ".mp3" or ".ogg" or ".wav" or ".m4a" or ".jpg" or ".jpeg" or ".png")) continue;
                    await using var input = await file.OpenReadAsync();
                    await using var output = File.Open(path, FileMode.CreateNew);
                    await input.CopyToAsync(output, token);
                }
            }
        }
    }
}
