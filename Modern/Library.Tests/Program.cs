using Realms;
using Osuld.Library;
using System.Security.Cryptography;
using System.Text;

const string sample = """
    osu file format v14

    [General]
    AudioFilename: audio.ogg
    PreviewTime: 12345
    Mode: 0

    [Metadata]
    Title: Test: Title
    TitleUnicode: テスト
    ArtistUnicode: Артист
    Source: Test series
    Artist: Artist
    Creator: Mapper
    Version: Hard

    [Difficulty]
    ApproachRate: 9.3
    OverallDifficulty: 8
    CircleSize: 4.25
    HPDrainRate: 6.7
    SliderMultiplier: 1.65
    SliderTickRate: 2

    [Events]
    0,0,"bg, wide.jpg",0,0

    [HitObjects]
    160,240,12345,1,0
    """;

var root = Directory.CreateTempSubdirectory("osuld-index-").FullName;
var cache = Path.Join(root, "cache");
try
{
    var dbPath = Path.Join(root, "client.realm");
    var set = new BeatmapSet { ID = Guid.NewGuid() };
    foreach (var (name, value) in new[] { ("Test.osu", sample), ("audio.ogg", "audio fixture"), ("BG, Wide.JPG", "image fixture"),
                                            ("local.OSB", "storyboard"), ("other/other.osb", "unrelated") })
    {
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        string dir = Path.Join(root, "files", hash[..1], hash[..2]);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Join(dir, hash), value);
        set.Files.Add(new RealmNamedFileUsage { Filename = name, File = new RealmFile { Hash = hash } });
        if (name.EndsWith(".osu")) set.Beatmaps.Add(new BeatmapInfo { Hash = hash.ToUpperInvariant(), StarRating = 8.512 });
    }

    using (var realm = Realm.GetInstance(new RealmConfiguration(dbPath) { SchemaVersion = 74 }))
    {
        realm.Write(() => realm.Add(set));
    }

    // Only the standalone database remains. A reader must not create sidecars.
    foreach (var path in Directory.GetFileSystemEntries(root, "client.realm.*", new EnumerationOptions()))
    {
        if (Directory.Exists(path))
            Directory.Delete(path, true);
        else
            File.Delete(path);
    }

    var before = File.GetLastWriteTimeUtc(dbPath);
    var maps = await MapIndex.ScanAsync(MapSource.Lazer, root, cache, default);
    Check(File.GetLastWriteTimeUtc(dbPath) == before && Directory.GetFileSystemEntries(root, "client.realm.*", new EnumerationOptions()).Length == 0,
        "read-only realm");
    Verify(maps.Single());
    Check(maps.Single().StarRating == 8.512, "read stars by chart hash, not AR or OD");
    using (var realm = Realm.GetInstance(new RealmConfiguration(dbPath) { SchemaVersion = 74 }))
    {
        var saved = realm.All<BeatmapInfo>().Single();
        realm.Write(() => saved.StarRating = 5.57);
    }
    Check((await MapIndex.ScanAsync(MapSource.Lazer, root, cache)).Single().StarRating == 5.57,
        "read the current Realm rating even when map metadata is cached");
    Console.WriteLine("Passed lazer including star rating refresh");

    // The local folder is recursive. Do not treat cached files, unsupported modes,
    // missing audio, links or files outside a set as maps.
    var local = Path.Join(root, "local");
    var setDir = Path.Join(local, "nested", "set");
    var localCache = Path.Join(local, "cache");
    Directory.CreateDirectory(setDir);
    Directory.CreateDirectory(localCache);
    File.WriteAllText(Path.Join(localCache, "Cached.osu"), sample.Replace("Hard", "Cached"));
    File.WriteAllText(Path.Join(localCache, "audio.ogg"), "audio fixture");
    File.WriteAllText(Path.Join(setDir, "Test.osu"), sample);
    File.WriteAllText(Path.Join(setDir, "Mode.osu"), sample.Replace("Mode: 0", "Mode: 3"));
    File.WriteAllText(Path.Join(setDir, "Missing.osu"), sample.Replace("audio.ogg", "missing.wav"));
    File.WriteAllText(Path.Join(setDir, "Malformed.osu"), "No map data");
    File.WriteAllText(Path.Join(setDir, "AUDIO.OGG"), "audio fixture");
    File.WriteAllText(Path.Join(setDir, "BG, WIDE.JPG"), "image fixture");
    File.WriteAllText(Path.Join(setDir, "local.osb"), "storyboard");
    File.WriteAllText(Path.Join(local, "other.osb"), "unrelated");
    File.WriteAllText(Path.Join(setDir, "Traversal.osu"), sample.Replace("audio.ogg", "../audio.ogg"));
    File.WriteAllText(Path.Join(local, "nested", "audio.ogg"), "inaccessible");

    if (!OperatingSystem.IsWindows())
    {
        Directory.CreateSymbolicLink(Path.Join(setDir, "Loop"), local);
        File.CreateSymbolicLink(Path.Join(setDir, "linked.ogg"), Path.Join(setDir, "AUDIO.OGG"));
        File.WriteAllText(Path.Join(setDir, "Linked.osu"), sample.Replace("audio.ogg", "linked.ogg"));
    }

    var first = (await MapIndex.ScanAsync(MapSource.Local, local, localCache)).Single();
    Verify(first);
    Check(first.Id == maps.Single().Id, "identical map IDs for local and lazer");
    foreach (string unsafeName in new[] { "../audio.ogg", @"..\audio.ogg", "/etc/passwd", @"C:\file", "linked.ogg", "Loop/../audio.ogg" })
        Check(first.OpenFile(unsafeName) == null, "reject unsafe name " + unsafeName);

    var cacheFile = Directory.GetFiles(localCache, "*.json").Single();
    File.SetLastWriteTimeUtc(cacheFile, DateTime.UnixEpoch);
    Verify((await MapIndex.ScanAsync(MapSource.Local, local, localCache)).Single());
    Check(File.GetLastWriteTimeUtc(cacheFile) == DateTime.UnixEpoch, "unchanged cache not rewritten");
    File.WriteAllText(cacheFile, "{broken");
    Verify((await MapIndex.ScanAsync(MapSource.Local, local, localCache)).Single());
    // Older charts can omit AR and the slider settings. Zero CS/HP are
    // genuine values, not missing fields.
    string minimal = sample.Replace("ApproachRate: 9.3", "").Replace("CircleSize: 4.25", "CircleSize: 0")
        .Replace("HPDrainRate: 6.7", "HPDrainRate: 0").Replace("SliderMultiplier: 1.65", "").Replace("SliderTickRate: 2", "");
    File.WriteAllText(Path.Join(setDir, "Test.osu"), minimal);
    Check((await MapIndex.ScanAsync(MapSource.Local, local, localCache)).Single() is
        { ApproachRate: 8, OverallDifficulty: 8, CircleSize: 0, DrainRate: 0, SliderMultiplier: 1.4, SliderTickRate: 1 },
        "cache invalidation, zero ratings and missing AR/slider defaults");
    File.WriteAllText(Path.Join(setDir, "Test.osu"), sample.Replace("CircleSize: 4.25", "CircleSize: NaN"));
    Check((await MapIndex.ScanAsync(MapSource.Local, local, localCache)).Count == 0,
        "an invalid difficulty must not put a non-finite value into the cache");
    File.Delete(Path.Join(setDir, "Test.osu"));
    Check((await MapIndex.ScanAsync(MapSource.Local, local, localCache)).Count == 0, "deleted entries removed");
    Console.WriteLine("Passed local, content IDs, cache, path safety and AR fallback");

    string stable = Path.Join(root, "stable");
    var songs = Path.Join(stable, "Songs");
    Directory.CreateDirectory(songs);
    File.WriteAllText(Path.Join(stable, "Outside.osu"), sample.Replace("Hard", "Outside"));
    File.WriteAllText(Path.Join(stable, "audio.ogg"), "audio fixture");
    File.WriteAllText(Path.Join(songs, "Broken.osz"), "unfinished download");
    using (var zip = System.IO.Compression.ZipFile.Open(Path.Join(songs, "packed.osz"), System.IO.Compression.ZipArchiveMode.Create))
    {
        foreach (var (name, value) in new[] { ("Test.osu", sample), ("audio.ogg", "audio fixture"), ("BG, Wide.JPG", "image fixture"),
                                                ("local.osb", "storyboard"), ("elsewhere/other.osb", "unrelated"),
                                                ("../unsafe.osu", sample.Replace("Hard", "Unsafe")) })
        {
            using var writer = new StreamWriter(zip.CreateEntry("nested/" + name).Open());
            writer.Write(value);
        }
    }

    Verify((await MapIndex.ScanAsync(MapSource.Stable, stable, cache)).Single());
    Verify((await MapIndex.ScanAsync(MapSource.Stable, songs, cache)).Single());
    Verify((await MapIndex.ScanAsync(MapSource.Local, songs, cache)).Single());
    Check(!Directory.Exists(Path.Join(songs, "nested")), "archive is read in place");
    Console.WriteLine("Passed stable root, Songs folder, local .osz and archive safety");

    string imported = Path.Join(root, "imported");
    foreach (string name in new[] { "one.osz", "../two.OSZ" })
    {
        await using var input = File.OpenRead(Path.Join(songs, "packed.osz"));
        await MapIndex.ImportAsync(input, name, imported);
    }
    Verify((await MapIndex.ScanAsync(MapSource.Local, imported, cache)).Single());
    Check(Directory.GetFiles(imported, "*.osz").Length == 1, "same archive imported just once");
    foreach (string name in new[] { "broken.osz", "missing.osz", "unsupported.osz", "not-an-archive.txt" })
    {
        using var input = new MemoryStream();
        if (name != "broken.osz")
        {
            using var zip = new System.IO.Compression.ZipArchive(input, System.IO.Compression.ZipArchiveMode.Create, true);
            using (var writer = new StreamWriter(zip.CreateEntry("song.osu").Open()))
                writer.Write(name == "unsupported.osz" ? sample.Replace("Mode: 0", "Mode: 3") : sample);
            if (name != "missing.osz")
            {
                using var audio = zip.CreateEntry("audio.ogg").Open();
                audio.Write("audio fixture"u8);
            }
        }
        input.Position = 0;
        try
        {
            await MapIndex.ImportAsync(input, name, imported);
            throw new Exception($"Invalid archive accepted: {name}");
        }
        catch (InvalidDataException) { }
    }
    Check(Directory.GetFiles(imported).Length == 1, "failed imports leave no files");
    Console.WriteLine("Passed archive validation, cleanup and duplicate imports");

    string same = Path.Join(songs, "one");
    string other = Path.Join(songs, "two");
    Directory.CreateDirectory(same);
    Directory.CreateDirectory(other);
    foreach (string folder in new[] { same, other })
        File.WriteAllText(Path.Join(folder, "audio.ogg"), "audio fixture");
    File.WriteAllText(Path.Join(same, "a.osu"), sample.Replace("Hard", "Insane"));
    File.WriteAllText(Path.Join(same, "b.osu"), sample.Replace("Hard", "Easy").Replace("9.3", "2.5")
        .Replace("4.25", "2.75").Replace("6.7", "3.5").Replace("audio.ogg", "AUDIO.OGG"));
    File.WriteAllText(Path.Join(other, "a.osu"), sample.Replace("Hard", "Extra"));
    for (int pass = 0; pass < 2; pass++)
    {
        var sets = MapSet.Group(await MapIndex.ScanAsync(MapSource.Stable, stable, cache)).ToArray();
        Check(sets.Length == 3, "Distinct folders and archives stay separate");
        var grouped = sets.Single(g => g.Difficulties.Count == 2);
        var pair = grouped.Difficulties;
        Check(pair[0].Version == "Easy" && pair[1].Version == "Insane", "Order variants of one track");
        Check(pair[0].ApproachRate == 2.5 && pair[1].ApproachRate == 9.3, "Keep each chart's AR");
        Check(pair[0].OverallDifficulty == 8 && pair[0].ArtistUnicode == "Артист" &&
              pair[0].TitleUnicode == "テスト" && pair[0].Source == "Test series", "Song info metadata");
        var rated = await grouped.WithMissingRatingsAsync(m => m.Version == "Easy" ? 4.1 : 3.8, default);
        Check(rated.Difficulties[0].Id == pair[1].Id && rated.Difficulties[0].ApproachRate == 9.3
            && rated.Difficulties[0] is { StarRating: 3.8, CircleSize: 4.25, DrainRate: 6.7 }
            && rated.Difficulties[1] is { CircleSize: 2.75, DrainRate: 3.5 } && pair[0].StarRating == null,
            "reorder by stars without mutating AR or the unranked snapshot");
        Check(await rated.WithMissingRatingsAsync(_ => throw new Exception("Repeated calculation"), default) == rated,
            "already rated songs require no extra file reads");
        try
        {
            await grouped.WithMissingRatingsAsync(_ => 5, new CancellationToken(true));
            throw new Exception("Cancelled rating calculation published a result");
        }
        catch (OperationCanceledException) { }
    }
    Console.WriteLine("Passed chart grouping and cached native metadata");

    using var cts = new CancellationTokenSource();
    cts.Cancel();
    try
    {
        await MapIndex.ScanAsync(MapSource.Stable, songs, cache, cts.Token);
        throw new Exception("Cancellation ignored");
    }
    catch (OperationCanceledException) { }
    Console.WriteLine("Passed cancellation");
}
finally
{
    Directory.Delete(root, true);
}

static void Check(bool condition, string description)
{
    if (!condition)
        throw new Exception($"Failed: {description}");
}

static void Verify(MapEntry map)
{
    Check(map.Title == "Test: Title" && map.Artist == "Artist" && map.Creator == "Mapper" && map.Version == "Hard", "metadata");
    Check(map is { ApproachRate: 9.3, CircleSize: 4.25, OverallDifficulty: 8, DrainRate: 6.7,
        SliderMultiplier: 1.65, SliderTickRate: 2, PreviewTime: 12345 }, "all six difficulty fields and preview");
    Check(map.Filename == "Test.osu" && map.AudioFilename == "audio.ogg" && map.BackgroundFilename == "bg, wide.jpg", "filenames");
    using var audio = new StreamReader(map.OpenFile(map.AudioFilename)!);
    using var bg = new StreamReader(map.OpenFile(map.BackgroundFilename!)!);
    using var osu = new StreamReader(map.OpenMap());
    using var board = new StreamReader(map.OpenStoryboard()!);
    Check(board.ReadToEnd() == "storyboard", "resolve a storyboard in the selected set only");
    Check(audio.ReadToEnd() == "audio fixture" && bg.ReadToEnd() == "image fixture" && osu.ReadToEnd() == sample, "map resources");
}
