using Realms;
using Realms.Exceptions;

namespace Osuld.Library;

/// <summary>Reads filename → blob links from lazer without loading its game or migrating its schema.</summary>
internal static class LazerIndex
{
    internal static void Enumerate(string root, CancellationToken token, Action<LazerFiles, string> add)
    {
        string? database = MapFiles.Resolve(root, "client.realm");
        if (database == null || MapFiles.Resolve(root, "files") == null)
            throw new DirectoryNotFoundException("Choose the osu!lazer data folder containing client.realm and files.");

        try
        {
            // DynamicApi reads the on-disk schema without a C# dynamic binder or a
            // hardcoded lazer schema version. No managed Realm objects leave this thread.
            using var realm = Realm.GetInstance(new RealmConfiguration(database)
            {
                IsReadOnly = true,
                IsDynamic = true
            });

            foreach (IRealmObjectBase set in realm.DynamicApi.All("BeatmapSet"))
            {
                token.ThrowIfCancellationRequested();
                if (set.DynamicApi.Get<bool>("DeletePending"))
                    continue;

                var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var usage in set.DynamicApi.GetList<IRealmObjectBase>("Files"))
                {
                    token.ThrowIfCancellationRequested();
                    var path = MapFiles.Normalize(usage.DynamicApi.Get<string>("Filename"));
                    var file = usage.DynamicApi.Get<IRealmObjectBase?>("File");
                    string? hash = file?.DynamicApi.Get<string>("Hash");
                    if (path != null && hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit))
                        hashes.TryAdd(path, hash);
                }

                var files = new LazerFiles(root, hashes);
                foreach (var path in hashes.Keys)
                    if (path.EndsWith(".osu", StringComparison.OrdinalIgnoreCase))
                        add(files, path);
            }
        }
        catch (Exception ex) when (ex is RealmException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            throw new InvalidDataException("Unable to read client.realm. Close osu!lazer and check the database version.", ex);
        }
    }
}
