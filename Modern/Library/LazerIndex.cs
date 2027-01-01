using Realms;
using Realms.Exceptions;

namespace Osuld.Library;

/// <summary>Reads filename → blob links from lazer without loading its game or migrating its schema.</summary>
internal static class LazerIndex
{
    internal static void Enumerate(string root, CancellationToken token, Action<LazerFiles, string, double?> add)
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

                // Ratings live on BeatmapInfo, independently of the files. A
                // lazer recalculation can change them without touching the .osu.
                var ratings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                if (set.ObjectSchema?.TryFindProperty("Beatmaps", out _) == true)
                    foreach (var chart in set.DynamicApi.GetList<IRealmObjectBase>("Beatmaps"))
                    {
                        token.ThrowIfCancellationRequested();
                        if (chart.ObjectSchema?.TryFindProperty("StarRating", out _) != true ||
                            !chart.ObjectSchema.TryFindProperty("Hash", out _)) continue;
                        var hash = chart.DynamicApi.Get<string>("Hash");
                        double stars = chart.DynamicApi.Get<double>("StarRating");
                        if (hash != null && double.IsFinite(stars) && stars >= 0)
                            ratings[hash] = stars;
                    }

                var files = new LazerFiles(root, hashes);
                foreach (var (path, hash) in hashes)
                    if (path.EndsWith(".osu", StringComparison.OrdinalIgnoreCase))
                        add(files, path, ratings.TryGetValue(hash, out double stars) ? stars : null);
            }
        }
        catch (Exception ex) when (ex is RealmException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            throw new InvalidDataException("Unable to read client.realm. Close osu!lazer and check the database version.", ex);
        }
    }
}
