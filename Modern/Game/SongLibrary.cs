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
        : Path.TrimEndingDirectorySeparator(GameHost.Root);
    internal static readonly string Cache = Path.Combine(GameHost.Root, "cache");
    internal static MapSource Active { get; private set; }
    internal static string ActivePath { get; private set; }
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
        GameBase.Config.GetOptional("Path" + kind, kind == MapSource.Local ? Local : "");

    internal static void Initialize()
    {
        exiting = false;
        if (GameHost.Mobile) MobileFolders.CleanSnapshots();
        Active = (MapSource)Math.Clamp(GameBase.Config.GetValue("MapSource", 0), 0, 2);
        _ = Restore();
    }

    private static async Task Restore()
    {
        var saved = PathFor(Active);
        if (await Select(Active, saved, remember: false) || exiting || Busy || Revision != 0 ||
            Active == MapSource.Local && saved == Local) return;
        // A disconnected disk or locked Realm shouldn't leave an empty picker.
        // Preserve the saved choice so the next launch can reconnect to it.
        await Select(MapSource.Local, Local, remember: false);
    }

    internal static void Cancel()
    {
        exiting = true;
        scan?.Cancel();
    }

    internal static Task<bool> Refresh(CancellationToken token = default) =>
        Select(Active, ActivePath ?? PathFor(Active), token, remember: false);

    internal static async Task<bool> Select(MapSource source, string root, CancellationToken cancellation = default,
                                             bool remember = true)
    {
        scan?.Cancel();
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        scan = operation;
        try
        {
            var token = operation.Token;
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) || root.IndexOfAny(['\n', '\r']) >= 0)
                throw new DirectoryNotFoundException();
            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            if (source != MapSource.Lazer && await Task.Run(() =>
                    File.Exists(Path.Combine(root, "client.realm")) && Directory.Exists(Path.Combine(root, "files")), token))
            {
                if (!token.IsCancellationRequested)
                    GameBase.Notify(T("This is an osu!lazer data folder. Choose osu!lazer as the source.",
                                      "Это папка данных osu!lazer. Выберите источник osu!lazer."));
                return false;
            }
            token.ThrowIfCancellationRequested();
            var entries = await MapIndex.ScanAsync(source, root, Cache, token);
            bool easy = GameBase.Config.GetValue("EasyMode", false);
            var songs = await Task.Run(() => Collect(source, root, entries, easy, token), token);
            token.ThrowIfCancellationRequested();

            if (songs.Count == 0)
            {
                GameBase.Notify(source == MapSource.Stable
                    ? T("No osu!standard beatmaps with audio found. Choose osu!stable or its Songs folder.",
                        "Нет карт osu!standard со звуком. Выберите папку osu!stable или Songs.")
                    : T("No playable maps found. Choose a folder with beatmaps and audio.",
                        "Нет доступных карт. Выберите папку с картами и звуком."));
                return false;
            }

            Active = source;
            ActivePath = root;
            Songs = songs;
            Revision++;
            if (remember)
            {
                GameBase.Config.SetValue("MapSource", (int)source);
                GameBase.Config.SetValue("Path" + source, root);
                GameBase.Config.SaveConfig();
                if (GameHost.Mobile) MobileFolders.CleanSnapshots();
            }
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                  or ArgumentException or NotSupportedException or DllNotFoundException
                                  or System.Security.SecurityException)
        {
            if (!operation.IsCancellationRequested)
                GameBase.Notify(source == MapSource.Lazer
                    ? T("Close osu!lazer and choose the data folder containing client.realm and files.",
                        "Закройте osu!lazer и выберите папку данных с client.realm и files.")
                    : T("Can't read this folder. Check access or choose another folder.",
                        "Не удалось прочитать папку. Проверьте права доступа или выберите другую."));
            return false;
        }
        finally
        {
            if (scan == operation) scan = null;
        }
    }

    private static List<Song> Collect(MapSource source, string root, IReadOnlyList<MapEntry> entries, bool easy, CancellationToken token)
    {
        var result = new List<Song>();
        if (source == MapSource.Local)
        {
            var classic = new List<Beatmap>();
            try
            {
                void AddPack(string path)
                {
                    token.ThrowIfCancellationRequested();
                    var map = new Beatmap(path);
                    if (map.Package != null) classic.Add(map);
                }
                foreach (var path in Directory.EnumerateFiles(root, "*.osf2")) AddPack(path);
                // Bundled tracks make the default usable on first launch, but
                // they must not disguise an empty or incorrect custom folder.
                if (root != Local && classic.Count == 0 && entries.Count == 0) return result;
                foreach (var path in Assets.BundledMaps()) AddPack(path);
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
