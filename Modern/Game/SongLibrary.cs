using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osum;
using osum.GameplayElements.Beatmaps;
using Osuld.Library;
using SkiaSharp;

namespace Osuld;

// UI state is owned by the original game modes. The library only publishes
// complete snapshots. A failed or cancelled rescan leaves the old one usable.
internal static class SongLibrary
{
    internal static readonly string Local = OperatingSystem.IsIOS()
        ? Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Songs")).FullName
        : GameHost.Root;
    internal static readonly string Cache = Path.Combine(GameHost.Root, "cache");
    internal static MapSource Active { get; private set; }
    internal static IReadOnlyList<Song> Songs { get; private set; } = Array.Empty<Song>();
    internal static int Revision { get; private set; }
    internal static bool Busy => scan != null;
    private static CancellationTokenSource scan;
    private static bool exiting;

    internal static string T(string english, string russian) =>
        GameHost.Language.TwoLetterISOLanguageName == "ru" ? russian : english;

    internal static string Label(MapSource source) => source switch
    {
        MapSource.Local => T("Local songs", "Локальные карты"),
        MapSource.Stable => "osu!stable",
        _ => "osu!lazer"
    };

    internal static string PathFor(MapSource kind) =>
        kind == MapSource.Local ? Local : GameBase.Config.GetValue("Path" + kind, "");

    internal static void Initialize()
    {
        exiting = false;
        Active = (MapSource)Math.Clamp(GameBase.Config.GetValue("MapSource", 0), 0, 2);
        _ = Restore();
    }

    private static async Task Restore()
    {
        if (await Refresh() || exiting || Busy || Revision != 0 || Active == MapSource.Local) return;
        // A disconnected disk or locked Realm shouldn't leave an empty picker.
        // Preserve the saved choice so the next launch can reconnect to it.
        await Select(MapSource.Local, Local, remember: false);
    }

    internal static void Cancel()
    {
        exiting = true;
        scan?.Cancel();
    }

    internal static Task<bool> Refresh() => Select(Active, PathFor(Active), remember: false);

    internal static async Task<bool> Select(MapSource source, string root, CancellationToken cancellation = default,
                                             bool remember = true)
    {
        scan?.Cancel();
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        scan = operation;
        try
        {
            if (source == MapSource.Local) root = Local;
            if (string.IsNullOrWhiteSpace(root)) throw new DirectoryNotFoundException();

            var token = operation.Token;
            var entries = await MapIndex.ScanAsync(source, root, Cache, token);
            bool easy = GameBase.Config.GetValue("EasyMode", false);
            var songs = await Task.Run(() => Collect(source, entries, easy, token), token);
            token.ThrowIfCancellationRequested();

            if (songs.Count == 0)
            {
                GameBase.Notify(T("No osu!standard songs with audio in this folder.",
                    "В папке нет карт osu!standard с аудиофайлами."));
                return false;
            }

            Active = source;
            Songs = songs;
            Revision++;
            if (remember)
            {
                GameBase.Config.SetValue("MapSource", (int)source);
                if (source != MapSource.Local) GameBase.Config.SetValue("Path" + source, root);
                GameBase.Config.SaveConfig();
            }
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                  or ArgumentException or NotSupportedException or DllNotFoundException)
        {
            if (!operation.IsCancellationRequested)
                GameBase.Notify(source == MapSource.Lazer
                    ? T("Close osu!lazer and choose its data folder with client.realm and files in Store.",
                        "Закройте osu!lazer. В Store выберите папку с client.realm и files.")
                    : T("Can't read this folder. Choose a different folder in Store.",
                        "Не удалось открыть папку. Выберите другую папку в Store."));
            return false;
        }
        finally
        {
            if (scan == operation) scan = null;
        }
    }

    private static List<Song> Collect(MapSource source, IReadOnlyList<MapEntry> entries, bool easy, CancellationToken token)
    {
        var result = new List<Song>();
        if (source == MapSource.Local)
        {
            var classic = new List<Beatmap>();
            try
            {
                foreach (var path in Assets.BundledMaps().Concat(Directory.EnumerateFiles(Local, "*.osf2")))
                {
                    token.ThrowIfCancellationRequested();
                    var map = new Beatmap(path);
                    if (map.Package != null) classic.Add(map);
                }
                classic.Sort(new BeatmapPackComparer());
                foreach (var map in classic) result.Add(new Song(map));
            }
            finally
            {
                // Keep no file handles open for off-screen packs.
                foreach (var map in classic) map.Dispose();
            }
        }
        foreach (var set in MapSet.Group(entries))
        {
            token.ThrowIfCancellationRequested();
            result.Add(new Song(set, easy));
        }
        return result;
    }

    internal static Task Import(Stream input, string filename, CancellationToken token) =>
        MapIndex.ImportAsync(input, filename, Local, token);
}

// One row per track. Reordering the difficulties must not change the
// selected chart or the identifier of the shared preview audio.
internal sealed class Song
{
    internal MapSet Set { get; private set; }
    private readonly string audioId;
    private readonly Beatmap classic;
    private Beatmap selected;
    private readonly string search;
    internal string PackId { get; }
    internal int Index { get; private set; }
    internal int Count => Set?.Difficulties.Count ?? 1;
    internal bool IsStandard => Set != null;
    internal bool NeedsRatings { get; private set; }
    private SKColor[] colours;
    internal SKColor[] Colours => colours ??= Set.Difficulties.Select(chart => DifficultyColours.Ring(chart.StarRating)).ToArray();
    internal Beatmap Current => classic ?? (selected ??= new Beatmap(Set.Difficulties[Index]) { AudioIdentifier = audioId });

    internal Song(Beatmap map)
    {
        classic = map;
        PackId = map.PackId;
        search = string.Join('\n', map.Artist, map.Title, map.Creator);
    }

    internal Song(MapSet maps, bool easy)
    {
        Set = maps;
        NeedsRatings = maps.Difficulties.Any(chart => !chart.StarRating.HasValue);
        Index = easy ? 0 : (Count - 1) / 2;
        PackId = "standard";
        var first = maps.Difficulties[0];
        audioId = first.Id;
        search = string.Join('\n', first.Artist, first.Title, first.ArtistUnicode, first.TitleUnicode, first.Source);
    }

    internal void UpdateRatings(MapSet rated)
    {
        NeedsRatings = false;
        if (Set == rated) return;
        var current = Current;
        Set = rated;
        colours = null;
        selected = null;
        SelectReturning(current);
    }

    internal void Choose(int index)
    {
        if (index == Index || index < 0 || index >= Count) return;
        Index = index;
        selected = null;
    }

    internal bool SelectReturning(Beatmap map)
    {
        if (classic != null) return classic.ContainerFilename == map.ContainerFilename;
        if (!map.IsStandard) return false;
        for (int i = 0; i < Count; i++)
        {
            if (Set.Difficulties[i].Id != map.Entry.Id) continue;
            Choose(i);
            return true;
        }
        return false;
    }

    internal bool Matches(string[] words, out int difficulty)
    {
        difficulty = Index;
        if (words.Length == 0) return true;
        for (int n = 0; n < Count; n++)
        {
            int i = (Index + n) % Count;
            var chart = Set?.Difficulties[i];
            bool matches = true;
            foreach (var word in words)
            {
                if (search.Contains(word, StringComparison.OrdinalIgnoreCase)) continue;
                if (chart != null && (chart.Version.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                    chart.Creator.Contains(word, StringComparison.OrdinalIgnoreCase))) continue;
                matches = false;
                break;
            }
            if (!matches) continue;
            difficulty = i;
            return true;
        }
        return false;
    }
}
