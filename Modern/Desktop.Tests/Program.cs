using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Osuld;
using Osuld.Library;
using osum;
using osum.GameModes;
using osum.GameModes.Play;
using osum.GameModes.SongSelect;
using osum.GameModes.Store;
using osum.GameplayElements;
using osum.Helpers;
using SkiaSharp;

var root = Directory.CreateTempSubdirectory("osuld-desktop-").FullName;
Environment.SetEnvironmentVariable("OSULD_HOME", root);
File.WriteAllText(Path.Join(root, "osum.cfg"), "firstrun = 0\nVolumeEffect = 0\nVolumeMusic = 0\n");
string frames = Environment.GetEnvironmentVariable("OSULD_TEST_FRAMES");
if (!string.IsNullOrEmpty(frames)) Directory.CreateDirectory(frames);
CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(args.Contains("--ru") ? "ru-RU" : "en-US");
using var lifetime = new ClassicDesktopStyleApplicationLifetime();
AppBuilder.Configure<GameApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions
{
    UseHeadlessDrawing = false
}).SetupWithLifetime(lifetime);
Window window = lifetime.MainWindow;
window.Width = 1136;
window.Height = 640;

try
{
    window.Show();
    Until(() => Director.CurrentOsuMode == OsuMode.MainMenu && SongLibrary.Songs.Count >= 4, "initial load");
    Check(window.GetVisualDescendants().OfType<Control>().All(c => c is GameView), "only the game draws UI");
    Settle(4600);
    Capture("menu");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "Play");
    Settle(900);
    Capture("songs");
    Check(Picker().VisiblePanelCount == 5, "four original songs plus the Store row");
    Click(345, 214);
    Until(() => Player.Beatmap != null && !Picker().Browsing, "select song");
    Settle(1150);
    Capture("modes");
    KeyTap(PhysicalKey.Escape);
    Settle(600);
    Click(335, 603);
    Until(() => Director.CurrentMode is StoreMode && !Director.IsTransitioning, "original download row");
    Capture("store");
    Click(360, 365);
    Settle(550);
    Capture("packs");
    Console.WriteLine("Desktop tests passed.");
}
finally
{
    window.Close();
    GameApp.Shutdown();
    Directory.Delete(root, true);
}

SongSelectMode Picker() => Director.CurrentMode as SongSelectMode;
static void Check(bool success, string name)
{
    if (!success) throw new InvalidOperationException(name);
}

void Tick()
{
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
    Dispatcher.UIThread.RunJobs();
    Thread.Sleep(8);
}

void Until(Func<bool> done, string reason)
{
    var t = Stopwatch.StartNew();
    while (!done())
    {
        if (t.ElapsedMilliseconds > 7000)
        {
            Capture("failure");
            throw new TimeoutException($"{reason}, mode {Director.CurrentOsuMode}, pending {Director.PendingOsuMode}, time {Clock.ModeTime}");
        }
        Tick();
    }
}

void Settle(int ms)
{
    var watch = Stopwatch.StartNew();
    while (watch.ElapsedMilliseconds < ms) Tick();
}

void Capture(string name)
{
    using var image = window.CaptureRenderedFrame();
    Check(image != null, "renderer produced a frame");
    if (string.IsNullOrEmpty(frames)) return;
    image.Save(Path.Join(frames, name + ".png"));
    Console.WriteLine($"{name} {image.PixelSize} {Director.CurrentOsuMode}");
}

void KeyTap(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
{
    window.KeyPressQwerty(key, modifiers);
    window.KeyReleaseQwerty(key, modifiers);
    Tick();
}

void Click(double x, double y)
{
    var point = new Point(x, y);
    window.MouseMove(point);
    window.MouseDown(point, MouseButton.Left);
    Tick();
    window.MouseUp(point, MouseButton.Left);
    Tick();
}
