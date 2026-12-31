using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using osum;
using osum.GameModes.SongSelect;
using osum.GameplayElements.Beatmaps;
using Osuld.Library;

namespace Osuld;

internal sealed class LibraryBar : StackPanel
{
    private static readonly string local = OperatingSystem.IsIOS()
        ? Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Songs")).FullName
        : GameHost.Root;
    private static readonly string cache = Path.Combine(GameHost.Root, "cache");
    private const int PageSize = 32;
    internal static bool OpenOnEntry;
    private static Beatmap[] all = [], results = [];
    private static int page;
    private string appliedQuery = "";
    internal static IEnumerable<Beatmap> VisibleMaps() => results.Skip(page * PageSize).Take(PageSize);
    private static bool Russian => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    private static string T(string en, string ru) => Russian ? ru : en;
    private readonly TextBox search = new() { Width = 165, Watermark = T("Search maps", "Поиск карт") };
    private readonly TextBlock status = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 415, Foreground = Brushes.White };
    private readonly Button source = new();
    private readonly Button previous = new() { Content = "‹" }, next = new() { Content = "›" };
    private readonly Border options;
    private readonly Viewbox toolbar;
    private Rect viewport;
    private readonly Button folder = new();
    private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private CancellationTokenSource scanning;
    private MapSource active;
    internal static long PageRevision { get; private set; }
    private bool busy;

    internal bool OptionsOpen => IsVisible && options.IsVisible;

    internal bool DismissOptions()
    {
        if (!OptionsOpen) return false;
        ShowOptions(false);
        (Parent as Control)?.Focus();
        return true;
    }

    // The rendered field can be letterboxed on 4:3 and ultrawide displays.
    // Position controls relative to that field, in logical window units.
    internal void AlignTo(Rect field)
    {
        if (field == viewport || field.Width <= 0 || field.Height <= 0) return;
        viewport = field;
        Margin = new Thickness(0, field.Y + 4, field.X + 9, 0);
        toolbar.MaxWidth = field.Width * .54;
        toolbar.MaxHeight = Math.Min(44, field.Height * .078);
    }

    public LibraryBar()
    {
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 4, 9, 0);
        Spacing = 4;
        var tools = Row();
        source.Background = new SolidColorBrush(Color.Parse("#DB206A"));
        source.FontWeight = FontWeight.Bold;
        tools.Children.Add(source);
        tools.Children.Add(search);
        tools.Children.Add(previous);
        tools.Children.Add(status);
        tools.Children.Add(next);
        toolbar = new Viewbox
        {
            Child = PanelFor(tools), StretchDirection = Avalonia.Media.StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Right, MaxHeight = 42
        };
        Children.Add(toolbar);
        source.Click += (_, _) => ShowOptions(!options.IsVisible);
        previous.Click += (_, _) => ChangePage(-1);
        next.Click += (_, _) => ChangePage(1);
        search.TextChanged += (_, _) => { debounce.Stop(); debounce.Start(); };
        debounce.Tick += (_, _) => { debounce.Stop(); Filter(); };

        var body = new StackPanel { Spacing = 10, Margin = new Thickness(6) };
        var choices = Row();
        foreach (var kind in Enum.GetValues<MapSource>())
        {
            var button = new Button { Content = Label(kind) };
            button.Click += async (_, _) => await Select(kind, kind != MapSource.Local && !Directory.Exists(PathFor(kind)));
            choices.Children.Add(button);
        }
        var actions = Row();
        var refresh = new Button { Content = T("Refresh", "Обновить") };
        var import = new Button { Content = T("Import .osz", "Импорт .osz") };

        var cancel = new Button { Content = T("Cancel", "Отмена") };
        refresh.Click += async (_, _) => await Select(active);
        folder.Click += async (_, _) => await Select(active, true);
        import.Click += async (_, _) => await Import();
        cancel.Click += (_, _) => { scanning?.Cancel(); ShowOptions(false); };
        actions.Children.Add(refresh);
        actions.Children.Add(folder);
        actions.Children.Add(import);
        actions.Children.Add(cancel);
        body.Children.Add(choices);
        body.Children.Add(message);
        body.Children.Add(actions);
        options = PanelFor(body);
        options.IsVisible = false;
        Children.Add(options);
    }

    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal, Spacing = 5 };
    private static Border PanelFor(Control content) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(238, 35, 29, 48)),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(6), Child = content,
        HorizontalAlignment = HorizontalAlignment.Right
    };
    private static string Label(MapSource kind) => kind switch
    {
        MapSource.Local => T("Local", "Локальные"), MapSource.Stable => "osu!stable", _ => "osu!lazer"
    };
    private static string PathFor(MapSource kind) => kind == MapSource.Local ? local :
        GameBase.Config.GetValue("Path" + kind, "");

    internal async void Initialize()
    {
        active = (MapSource)Math.Clamp(GameBase.Config.GetValue("MapSource", 0), 0, 2);
        source.Content = Label(active) + " ▾";
        await Select(active);
    }

    internal void Sync(SongSelectMode picker)
    {
        IsVisible = picker?.Browsing == true && GameBase.ActiveNotification == null;
        if (IsVisible && OpenOnEntry)
        {
            ShowOptions(true);
            OpenOnEntry = false;
        }
        if (IsVisible && picker.LoadedRevision != PageRevision)
        {
            picker.RefreshPage();
            if (!options.IsVisible && !search.IsFocused) (Parent as Control)?.Focus();
        }
    }

    private void ShowOptions(bool show)
    {
        options.IsVisible = show;
        folder.Content = active == MapSource.Local && !GameHost.Mobile
            ? T("Open folder", "Открыть папку") : T("Choose folder…", "Папка…");
        if (!show || busy) return;
        message.Text = PathFor(active) + "\n" +
            T("Stable • Songs folder or installation\nLazer • folder with client.realm and files",
              "Stable • папка Songs или папка игры\nLazer • папка с client.realm и files") +
            (GameHost.Mobile ? T("\nSelected folders are copied into the app.", "\nВыбранные папки копируются в приложение.") : "");
    }

    private void ChangePage(int delta)
    {
        page = Math.Clamp(page + delta, 0, Math.Max(0, (results.Length - 1) / PageSize));
        UpdateCount();
        PageRevision++;
    }

    private void Filter()
    {
        string query = (search.Text ?? "").Trim();
        if (string.Equals(query, appliedQuery, StringComparison.OrdinalIgnoreCase)) return;
        appliedQuery = query;
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        results = words.Length == 0 ? all : all.Where(m => words.All(word =>
            m.Title.Contains(word, StringComparison.OrdinalIgnoreCase) || m.Artist.Contains(word, StringComparison.OrdinalIgnoreCase) ||
            m.Creator.Contains(word, StringComparison.OrdinalIgnoreCase) || (m.Entry?.Version.Contains(word, StringComparison.OrdinalIgnoreCase) ?? false))).ToArray();
        page = 0;
        ChangePage(0);
    }

    private void UpdateCount()
    {
        status.Text = busy ? "…" : results.Length == 0 ? T("No maps", "Нет карт") :
            results.Length <= PageSize ? results.Length.ToString() : $"{page * PageSize + 1}–{Math.Min(results.Length, (page + 1)*PageSize)} / {results.Length}";
        previous.IsVisible = next.IsVisible = results.Length > PageSize;
        previous.IsEnabled = page > 0;
        next.IsEnabled = results.Length > (page + 1) * PageSize;
    }

    public bool HandleKey(KeyEventArgs e)
    {
        if (!IsVisible) return false;
        if (e.Key == Key.Escape && DismissOptions()) return true;
        if (e.Key == Key.F && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)))
        {
            DismissOptions();
            search.Focus(); search.SelectAll();
            return true;
        }
        if (e.Key == Key.Escape && search.IsFocused)
        {
            search.Clear();
            (Parent as Control)?.Focus();
            return true;
        }
        if (e.Key == Key.Enter && search.IsFocused)
        {
            debounce.Stop();
            Filter();
            (Parent as Control)?.Focus();
            return true;
        }
        // The freshly filtered page is installed on the next animation frame.
        // Ignore a second Enter until the visible rows match the active query.
        if (e.Key == Key.Enter && Director.CurrentMode is SongSelectMode picker && picker.LoadedRevision != PageRevision)
            return true;
        if (e.Key == Key.F5) { _ = Select(active); return true; }
        if (!OptionsOpen && (e.Key is Key.PageDown or Key.PageUp))
        {
            if (e.Key == Key.PageDown && next.IsEnabled) ChangePage(1);
            if (e.Key == Key.PageUp && previous.IsEnabled) ChangePage(-1);
            return true;
        }
        return false;
    }

    private async Task Select(MapSource kind, bool choose = false)
    {
        if (busy) return;
        string root = PathFor(kind);
        using var operation = new CancellationTokenSource();
        scanning = operation;
        var token = operation.Token;
        busy = true;
        UpdateCount();
        try
        {
            if (choose || string.IsNullOrEmpty(root))
            {
                if (kind == MapSource.Local && !GameHost.Mobile)
                {
                    await TopLevel.GetTopLevel(this).Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(local));
                    return;
                }
                var storage = TopLevel.GetTopLevel(this).StorageProvider;
                using var selected = (await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = kind == MapSource.Lazer ? "osu!lazer • client.realm + files" : kind == MapSource.Stable ? "osu!stable • Songs" : "osu! • Songs"
                })).FirstOrDefault();
                if (selected == null) return;
                message.Text = T("Reading folder…", "Чтение папки…");
                root = GameHost.Mobile
                    ? await MobileFolders.Copy(selected, kind, local, cache, token)
                    : selected.TryGetLocalPath() ?? throw new IOException("A local folder is required.");
            }

            message.Text = T("Indexing maps…", "Поиск карт…");
            var entries = await MapIndex.ScanAsync(kind, root, cache, token);
            var maps = entries.Select(entry => new Beatmap(entry)).ToList();
            if (kind == MapSource.Local)
            {
                foreach (var file in Assets.BundledMaps().Concat(Directory.EnumerateFiles(local, "*.osf2")))
                {
                    var map = new Beatmap(file);
                    if (map.Package != null) maps.Add(map);
                }
            }
            token.ThrowIfCancellationRequested();
            active = kind;
            GameBase.Config.SetValue("MapSource", (int)kind);
            if (kind != MapSource.Local) GameBase.Config.SetValue("Path" + kind, root);
            GameBase.Config.SaveConfig();
            source.Content = Label(kind) + " ▾";
            all = maps.ToArray();
            appliedQuery = null;
            search.Clear();
            debounce.Stop();
            Filter();
            if (maps.Count > 0) ShowOptions(false);
            else Error(new IOException(T("No supported osu!standard maps found. Check the folder and audio files.", "Карт osu!standard нет. Проверьте папку и наличие аудиофайлов.")));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Error(ex); }
        finally { busy = false; scanning = null; UpdateCount(); }
    }

    private async Task Import()
    {
        if (busy) return;
        try
        {
            var files = await TopLevel.GetTopLevel(this).StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = true, Title = "Import .osz",
                FileTypeFilter = [new FilePickerFileType("osu! beatmaps") { Patterns = ["*.osz"], AppleUniformTypeIdentifiers = ["public.data"] }]
            });
            foreach (var file in files)
            {
                using var item = file;
                if (!file.Name.EndsWith(".osz", StringComparison.OrdinalIgnoreCase)) continue;
                string path = Path.Combine(local, Guid.NewGuid().ToString("N") + ".osz");
                try
                {
                    await using var input = await item.OpenReadAsync();
                    await using (var output = File.Create(path + ".tmp")) await input.CopyToAsync(output);
                    File.Move(path + ".tmp", path);
                }
                finally { File.Delete(path + ".tmp"); }
            }
            if (files.Count > 0) await Select(MapSource.Local);
        }
        catch (Exception ex) { Error(ex); }
    }

    private void Error(Exception ex)
    {
        ShowOptions(true);
        message.Text = ex.Message;
    }
}
