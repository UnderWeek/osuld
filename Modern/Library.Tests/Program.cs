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
    Artist: Artist
    Creator: Mapper
    Version: Hard

    [Difficulty]
    ApproachRate: 9.3
    OverallDifficulty: 8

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
    foreach (var (name, value) in new[] { ("Test.osu", sample), ("audio.ogg", "audio fixture"), ("BG, Wide.JPG", "image fixture") })
    {
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        string dir = Path.Join(root, "files", hash[..1], hash[..2]);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Join(dir, hash), value);
        set.Files.Add(new RealmNamedFileUsage { Filename = name, File = new RealmFile { Hash = hash } });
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
    Console.WriteLine("Passed lazer");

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
    File.WriteAllText(Path.Join(setDir, "Test.osu"), sample.Replace("ApproachRate: 9.3", ""));
    Check((await MapIndex.ScanAsync(MapSource.Local, local, localCache)).Single().ApproachRate == 8,
        "cache invalidation and missing AR fallback");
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
        foreach (var (name, value) in new[] { ("Test.osu", sample), ("audio.ogg", "audio fixture"), ("BG, Wide.JPG", "image fixture"), ("../unsafe.osu", sample.Replace("Hard", "Unsafe")) })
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
    Check(map.ApproachRate == 9.3 && map.PreviewTime == 12345, "AR and preview");
    Check(map.Filename == "Test.osu" && map.AudioFilename == "audio.ogg" && map.BackgroundFilename == "bg, wide.jpg", "filenames");
    using var audio = new StreamReader(map.OpenFile(map.AudioFilename)!);
    using var bg = new StreamReader(map.OpenFile(map.BackgroundFilename!)!);
    using var osu = new StreamReader(map.OpenMap());
    Check(audio.ReadToEnd() == "audio fixture" && bg.ReadToEnd() == "image fixture" && osu.ReadToEnd() == sample, "map resources");
}
