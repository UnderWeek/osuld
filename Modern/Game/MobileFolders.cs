using System;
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
    public static async Task<string> Copy(IStorageFolder folder, MapSource kind, string local, string cache, CancellationToken token)
    {
        var parent = kind == MapSource.Local ? local : Path.Combine(cache, "imports");
        var target = Path.Combine(parent, Guid.NewGuid().ToString("N"));
        try
        {
            await CopyTree(folder, target, 0);
            return kind == MapSource.Local ? local : target;
        }
        catch
        {
            if (Directory.Exists(target)) Directory.Delete(target, true);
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
                if (item.Name == Path.GetFileName(target)) continue;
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
                        (".osu" or ".osz" or ".mp3" or ".ogg" or ".wav" or ".m4a" or ".jpg" or ".jpeg" or ".png")) continue;
                    await using var input = await file.OpenReadAsync();
                    await using var output = File.Open(path, FileMode.CreateNew);
                    await input.CopyToAsync(output, token);
                }
            }
        }
    }
}
