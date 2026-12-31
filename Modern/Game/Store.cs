using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenTK;
using OpenTK.Graphics;
using Osuld;
using Osuld.Library;
using osum.Audio;
using osum.GameModes.Play;
using osum.Graphics.Sprites;
using osum.Helpers;
using static Osuld.SongLibrary;

namespace osum.GameModes.Store;

// The original store, including its expandable pack list, scrolling, header,
// action buttons and back animation. Sources replace the old server response.
public partial class StoreMode
{
    private PackPanel ExpandedPack;
    internal string CurrentFolder => directory;
    private MapSource? browsing;
    private string directory;
    private CancellationTokenSource operation;
    private const int FolderPageSize = 24;
    private int focusedPack, focusedItem = -1;

    private void ClearPacks()
    {
        ExpandedPack = null;
        focusedPack = 0;
        focusedItem = -1;
        scrollableSpriteManager.Clear();
        scrollableSpriteManager.ResetScroll();
        totalHeight = HEADER_PADDING;
        packs.Clear();
    }

    private static string UseLabel(MapSource source) =>
        source != MapSource.Local && !Directory.Exists(PathFor(source))
            ? T("Find", "Найти") : T("Play", "Играть");

    private void ShowSources()
    {
        ClearPacks();
        browsing = null;
        directory = null;
        foreach (var source in Enum.GetValues<MapSource>())
        {
            string root = PathFor(source);
            var pack = new PackPanel(Label(source), source.ToString(), true);
            pack.Use = () => UseSource(source);
            pack.SetPrice(UseLabel(source));
            if (source == MapSource.Local)
            {
                pack.AddItem(new PackItem(T("Import", "Импорт"), ".osz", () => Browse(source)));
                if (GameHost.Mobile)
                    pack.AddItem(new PackItem(T("Copy folder", "Копировать папку"), "Songs", () => Browse(source, true)));
            }
            else
            {
                string hint = source == MapSource.Lazer ? "client.realm + files" : "Songs";
                pack.AddItem(new PackItem(T("Choose folder", "Выбрать папку"), hint, () => Browse(source)));
            }

            if (!string.IsNullOrEmpty(root))
                pack.AddItem(new PackItem(T("Refresh", "Обновить"), root, () => UseSource(source)));
            AddPack(pack);
        }
        scrollableSpriteManager.FitContent(totalHeight);
    }

    private void UseSource(MapSource source)
    {
        string root = PathFor(source);
        if (!Directory.Exists(root)) Browse(source);
        else Run(async token => await Select(source, root, token), true);
    }

    private void Browse(MapSource source, bool localFolder = false)
    {
        if (GameHost.Mobile)
        {
            Run(token => GameApp.ChooseMobileFiles(source, localFolder, token), true);
            return;
        }

        string root = PathFor(source);
        if (source == MapSource.Local || !Directory.Exists(root))
            root = InitialDirectory(source);
        ReadFolder(source, root);
    }

    private static string InitialDirectory(MapSource source)
    {
        if (source == MapSource.Local && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OSULD_HOME")))
            return Local;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string preferred = source switch
        {
            MapSource.Lazer when OperatingSystem.IsMacOS() => Path.Combine(home, "Library", "Application Support", "osu"),
            MapSource.Lazer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osu"),
            MapSource.Stable => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "osu!"),
            _ => Path.Combine(home, "Downloads")
        };
        return Directory.Exists(preferred) ? preferred : home;
    }

    // Desktop directory navigation uses the same pack and item controls as a
    // normal Store selection. Never recursively scan until the player chooses.
    private void ReadFolder(MapSource source, string root)
    {
        Run(async token =>
        {
            string[] contents = await Task.Run(() =>
            {
                if (root == null) return Directory.GetLogicalDrives();
                var names = new List<string>();
                foreach (string path in Directory.EnumerateFileSystemEntries(root))
                {
                    token.ThrowIfCancellationRequested();
                    if (Directory.Exists(path) || (source == MapSource.Local &&
                        path.EndsWith(".osz", StringComparison.OrdinalIgnoreCase))) names.Add(path);
                }
                names.Sort(StringComparer.OrdinalIgnoreCase);
                return names.ToArray();
            }, token);
            token.ThrowIfCancellationRequested();
            ShowFolder(source, root, contents, 0);
            return true;
        }, false);
    }

    private void ShowFolder(MapSource source, string root, string[] paths, int start)
    {
        ClearPacks();
        browsing = source;
        directory = root;
        bool import = source == MapSource.Local;
        string heading = root == null ? T("Drives", "Диски") : root;
        var pack = new PackPanel(heading, source.ToString(), true);
        pack.s_Text.TextAlignment = Graphics.Renderers.TextAlignment.Path;
        pack.s_Text.TextBounds.X = 385;
        pack.s_Text.TextSize = 29;
        pack.Use = !import && root != null
            ? () => Run(token => Select(source, root, token), true) : () => BackToSources();
        pack.SetPrice(!import && root != null ? T("Use", "Выбрать") : T("Back", "Назад"));
        pack.s_Price.TextSize = 29;
        pack.AddItem(new PackItem(T("Up", "Вверх"), "..", UpDirectory));
        if (start > 0) Page(-1);
        for (int i = start; i < Math.Min(paths.Length, start + FolderPageSize); i++)
        {
            string path = paths[i];
            bool file = import && File.Exists(path);
            string label = Path.GetFileName(path);
            pack.AddItem(new PackItem(file ? ".osz" : "/", label.Length == 0 ? path : label, () =>
            {
                if (file) ImportFile(path);
                else ReadFolder(source, path);
            }));
        }
        if (start + FolderPageSize < paths.Length) Page(1);
        AddPack(pack);
        pack.Expanded = true;
        ExpandedPack = pack;
        scrollableSpriteManager.FitContent(HEADER_PADDING + pack.Height);

        void Page(int direction)
        {
            int next = start + direction * FolderPageSize;
            pack.AddItem(new PackItem(direction < 0 ? T("Previous", "Назад") : T("Next", "Далее"),
                $"{next + 1}–{Math.Min(next + FolderPageSize, paths.Length)} / {paths.Length}", () =>
                GameBase.Scheduler.Add(() =>
                {
                    if (ExpandedPack == pack) ShowFolder(source, root, paths, next);
                }, true)));
        }
    }

    internal void UpDirectory()
    {
        if (browsing is not { } source) return;
        if (directory == null) { BackToSources(); return; }
        string parent = Directory.GetParent(directory)?.FullName;
        if (parent == null && !OperatingSystem.IsWindows()) BackToSources();
        else ReadFolder(source, parent);
    }

    internal void PastePath(string path)
    {
        if (browsing is not { } source || string.IsNullOrWhiteSpace(path)) return;
        path = path.Trim().Trim('"');
        if (path.StartsWith("~/", StringComparison.Ordinal))
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..]);
        if (Path.IsPathFullyQualified(path) && Directory.Exists(path))
            ReadFolder(source, path);
        else if (source == MapSource.Local && File.Exists(path) && path.EndsWith(".osz", StringComparison.OrdinalIgnoreCase))
            ImportFile(path);
        else
            GameBase.Notify(T("Folder not found.", "Папка не найдена."));
    }

    private void ImportFile(string path)
    {
        Run(async token =>
        {
            await using var input = File.OpenRead(path);
            await Import(input, Path.GetFileName(path), token);
            return await Select(MapSource.Local, Local, token);
        }, true);
    }

    private async void Run(Func<CancellationToken, Task<bool>> work, bool play)
    {
        if (operation != null || Director.CurrentMode != this || Director.IsTransitioning) return;
        using var request = new CancellationTokenSource();
        operation = request;
        var pack = ExpandedPack;
        string price = pack?.s_Price.Text;
        if (pack != null) pack.s_Price.Text = "…";
        try
        {
            // Finish dispatching the current click before changing the sprite list.
            await Task.Yield();
            request.Token.ThrowIfCancellationRequested();
            if (await work(request.Token) && play && !request.IsCancellationRequested && Director.CurrentMode == this)
            {
                Player.Beatmap = null;
                AudioEngine.PlaySample(OsuSamples.MenuHit);
                Director.ChangeMode(OsuMode.SongSelect);
            }
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException)
        {
            if (!request.IsCancellationRequested)
                GameBase.Notify(T("This archive has no osu!standard songs with audio.",
                    "В архиве нет карт osu!standard с аудиофайлами."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                   or ArgumentException or NotSupportedException)
        {
            if (!request.IsCancellationRequested)
                GameBase.Notify(T("Can't open this location.", "Не удалось открыть выбранное расположение."));
        }
        finally
        {
            if (pack != null && ExpandedPack == pack) pack.s_Price.Text = price;
            if (operation == request) operation = null;
        }
    }

    private void CancelBrowse() => operation?.Cancel();

    private bool BackToSources()
    {
        if (operation != null) { CancelBrowse(); return true; }
        if (browsing == null) return false;
        GameBase.Scheduler.Add(() => { if (Director.CurrentMode == this) ShowSources(); }, true);
        return true;
    }

    internal void GoBack() => HandleBack(null, EventArgs.Empty);
    internal void Resize() =>
        scrollableSpriteManager.FitContent(HEADER_PADDING + packs.Sum(p => p.Height));

    internal void Scroll(float delta) => scrollableSpriteManager.ScrollBy(delta * PackPanel.ITEM_HEIGHT);

    internal void Navigate(int delta)
    {
        if (operation != null || packs.Count == 0) return;
        if (ExpandedPack == null)
        {
            focusedPack = delta < 0 ? packs.Count - 1 : 0;
            ShowPack(packs[focusedPack]);
            return;
        }

        var pack = ExpandedPack;
        int next = focusedItem + delta;
        if (browsing == null && (next < -1 || next >= pack.BeatmapCount))
        {
            focusedPack = (packs.IndexOf(pack) + Math.Sign(delta) + packs.Count) % packs.Count;
            ShowPack(packs[focusedPack]);
            return;
        }
        FocusItem(Math.Clamp(next, -1, pack.BeatmapCount - 1));
    }

    private void FocusItem(int index)
    {
        focusedItem = index;
        for (int i = 0; i < ExpandedPack.PackItems.Count; i++)
            ExpandedPack.PackItems[i].Backing.FadeColour(i == index ? new Color4(40, 40, 40, 255) : Color4.Transparent, 80);
        if (index >= 0)
            scrollableSpriteManager.ScrollTo(-(ExpandedPack.s_BackingPlate.Position.Y - HEADER_PADDING + (index - 2) * PackPanel.ITEM_HEIGHT));
    }

    internal void Confirm()
    {
        if (operation != null) return;
        if (ExpandedPack == null) Navigate(1);
        else if (focusedItem == -1) ExpandedPack.Use();
        else ExpandedPack.PackItems[focusedItem].Activate();
    }
}
