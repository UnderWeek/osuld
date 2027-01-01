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
using osum.GameModes.Options;
using osum.GameplayElements;
using osum.Helpers;
using osum.Input;
using SkiaSharp;

GameApp.OpenVideo = VideoDecoder.Open;
if (args is ["--verify-cinema", var directory])
{
    await CinemaTests.VerifyLibrary(directory);
    return;
}
if (args.Contains("--cinema-fixture"))
{
    await CinemaTests.VerifyFixture(args.Length == 2 ? args[1] : null);
    return;
}
if (args is ["--video", var clip])
{
    using var input = File.OpenRead(clip);
    using var decoder = VideoDecoder.Open(input, clip, CancellationToken.None);
    int last = -1, count = 0;
    while (true)
    {
        using var image = decoder.NextFrame(out int ms);
        if (image == null) break;
        if (image.Width <= 0 || image.Height <= 0 || ms < last) throw new Exception("Invalid video frame");
        last = ms;
        count++;
    }
    if (count < 2) throw new Exception("Video produced no animation");
    Console.WriteLine($"Decoded {count} video frames through {last} ms.");
    return;
}

if (args.Contains("--mod-audio"))
{
    ModAudioTests.Run();
    return;
}

var root = Directory.CreateTempSubdirectory("osuld-desktop-").FullName;
Environment.SetEnvironmentVariable("OSULD_HOME", root);
bool devices = args.Contains("--input");
bool mods = args.Contains("--mods");
bool modPlays = args.Contains("--mod-plays");
bool footerLayout = args.Contains("--footer");
if (mods) ModResultTests.LegacyFile(root);
string stable = LibraryFixture.Write(Path.Join(root, "cache", "fixtures"), includeSlider: devices || mods || modPlays);
if (modPlays) CinemaTests.WriteScene(stable);
bool menus = args.Contains("--menus");
bool setup = args.Contains("--setup");
var dialogs = new PickerFixture();
MapFolders.StorageOverride = dialogs;
int inspect = Array.IndexOf(args, "--inspect-lazer");
bool remapped = args.Contains("--remapped");
PhysicalKey firstHit = remapped ? PhysicalKey.D : PhysicalKey.Z;
PhysicalKey secondHit = remapped ? PhysicalKey.F : PhysicalKey.X;
PhysicalKey pin = remapped ? PhysicalKey.G : PhysicalKey.Space;
File.WriteAllText(Path.Join(root, "osum.cfg"), "VolumeEffect = 0\nVolumeMusic = 0\n");
if (!setup)
    File.AppendAllText(Path.Join(root, "osum.cfg"), $"SetupComplete = 1\nPathStable = {stable}\n");
if (remapped)
    File.AppendAllText(Path.Join(root, "osum.cfg"), "KeyHit1 = D\nKeyHit2 = F\nKeyAnchor = G\nMouseButtons = 0\n");
if (devices || mods || modPlays || footerLayout)
    File.AppendAllText(Path.Join(root, "osum.cfg"), "MapSource = 1\nKeyHit1 = D\nKeyHit2 = F\nMouseButtons = 0\nGameCursor = 1\nFpsLimit = 0\n");
if (inspect >= 0 && !setup)
    File.AppendAllText(Path.Join(root, "osum.cfg"), $"MapSource = 2\nPathLazer = {Path.GetFullPath(args[inspect + 1])}\n");
if (args.Contains("--mod-motion")) File.AppendAllText(Path.Join(root, "osum.cfg"), "ShowFps = 0\n");
if (args.Contains("--missing"))
    File.AppendAllText(Path.Join(root, "osum.cfg"), $"MapSource = 2\nPathLazer = {Path.Join(root, "offline")}\n");
string frames = Environment.GetEnvironmentVariable("OSULD_TEST_FRAMES");
if (!string.IsNullOrEmpty(frames)) Directory.CreateDirectory(frames);
CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(args.Contains("--ru") ? "ru-RU" : "en-US");
using var lifetime = new ClassicDesktopStyleApplicationLifetime();
GameApp.CalculateStars = DesktopRatings.Calculate;
GameApp.CalculateModStars = DesktopRatings.Calculate;
var frameLimits = new FrameLimitTests();
GameApp.FrameScheduler = frameLimits;
if (args.Contains("--circles") || args.Contains("--desktop"))
{
    LibraryFixture.WriteCircleSets(root);
    GameApp.CalculateStars = LibraryFixture.Stars;
}
AppBuilder.Configure<GameApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions
{
    UseHeadlessDrawing = false
}).SetupWithLifetime(lifetime);
Window window = lifetime.MainWindow;
using var timedMouse = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
window.Width = 1136;
window.Height = 640;

try
{
    window.Show();
    if (setup)
    {
        SetupFlow();
        Console.WriteLine("Initial setup passed.");
        return;
    }
    Until(() => Director.CurrentOsuMode == OsuMode.MainMenu && SongLibrary.Songs.Count > 0, "initial load", inspect >= 0 ? 60000 : 7000);
    Check(window.GetVisualDescendants().OfType<Control>().All(c => c is GameView), "only the game draws UI");
    if (footerLayout && inspect < 0)
    {
        Until(() => !Director.IsTransitioning, "initial load");
        KeyTap(PhysicalKey.Enter);
        Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "open picker");
        window.KeyTextInput("shoreline");
        Settle(300);
        KeyTap(PhysicalKey.Enter);
        Until(() => Picker()?.VisibleCircles > 0, "standard chart");
        Settle(950);
        VerifyFooter();
        return;
    }
    if (modPlays)
    {
        ModPlayTests.Run(window, Tick, Capture);
        Console.WriteLine("Desktop modifier playthroughs passed.");
        return;
    }
    if (mods)
    {
        ModFlow();
        Console.WriteLine("Desktop mods passed.");
        return;
    }
    if (devices)
    {
        InputFlow();
        Console.WriteLine("Desktop mouse, pen and keyboard tests passed.");
        return;
    }
    if (args.Contains("--sections"))
    {
        SectionsFlow();
        Console.WriteLine("Settings navigation passed.");
        return;
    }
    if (args.Contains("--language"))
    {
        LanguageFlow();
        Console.WriteLine("Desktop language tests passed.");
        return;
    }
    if (args.Contains("--controls"))
    {
        ControlsFlow();
        Console.WriteLine("Desktop control tests passed.");
        return;
    }
    if (args.Contains("--desktop"))
    {
        DesktopShortcuts();
        Console.WriteLine("Desktop shortcut and indicator tests passed.");
        return;
    }
    if (inspect >= 0)
    {
        Check(SongLibrary.Active == MapSource.Lazer, "read the requested lazer folder");
        Until(() => !Director.IsTransitioning, "initial animation");
        KeyTap(PhysicalKey.Enter);
        Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "open picker");
        Settle(850);
        Capture("lazer-songs");
        window.Width = 1470;
        window.Height = 920;
        Settle(320);
        Capture("lazer-songs-mac");
        window.Width = 800;
        window.Height = 600;
        Settle(320);
        Capture("lazer-songs-narrow");
        window.Width = 1136;
        window.Height = 640;
        Settle(230);
        window.KeyTextInput(args[inspect + 2]);
        Settle(250);
        KeyTap(PhysicalKey.Enter);
        Until(() => Picker()?.VisibleCircles > 0, "show matching difficulty");
        Settle(1250);
        Capture("lazer-difficulties");
        Console.WriteLine($"Visible {Picker().VisibleCircles} / {DifficultyCircles.Parameters(Player.Beatmap.Entry)} / stars {Player.Beatmap.Entry.StarRating:F2}");
        if (Player.Beatmap.Entry != null && Picker().VisibleCircles > 1)
        {
            KeyTap(PhysicalKey.ArrowRight);
            Settle(320);
            Capture("lazer-next");
            Console.WriteLine($"Next / {DifficultyCircles.Parameters(Player.Beatmap.Entry)} / stars {Player.Beatmap.Entry.StarRating:F2}");
        }
        if (footerLayout) { VerifyFooter(); return; }
        if (args.Contains("--mod-motion"))
        {
            ModAnimation.Record(Picker(), frames ?? root);
            return;
        }
        if (args.Contains("--mod-preview"))
        {
            var original = Player.Beatmap.Entry;
            KeyTap(PhysicalKey.F1);
            foreach (var key in new[] { PhysicalKey.A, PhysicalKey.D, PhysicalKey.F, PhysicalKey.G }) KeyTap(key);
            Capture("lazer-mods");
            Click(930, 590);
            Settle(600);
            Check(!Picker().ModsOpen && Player.Beatmap.Entry == original &&
                SongSelectMode.SelectedMods == (PlayMods.HR | PlayMods.DT | PlayMods.HD | PlayMods.FL),
                "preserve map metadata while changing the active difficulty");
            Capture("lazer-modded");
            Console.WriteLine($"Modded / {DifficultyCircles.Parameters(original)} / {SongSelectMode.SelectedMods.Multiplier():F2}x");
        }
        Click(1080, 40);
        Settle(860);
        Capture("lazer-info");
        window.Width = 800;
        window.Height = 600;
        Settle(320);
        Capture("lazer-info-narrow");
        return;
    }
    if (args.Contains("--circles"))
    {
        CircleFlow();
        Console.WriteLine("Desktop difficulty circle tests passed.");
        return;
    }
    if (args.Contains("--missing"))
    {
        MissingSource();
        Console.WriteLine("Desktop missing library tests passed.");
        return;
    }
    if (menus)
    {
        MenuFlow();
        Console.WriteLine("Desktop menu tests passed.");
        return;
    }
    if (args.Contains("--import"))
    {
        ImportFlow();
        Console.WriteLine("Desktop import tests passed.");
        return;
    }
    if (frames != null && !args.Contains("--fast")) Settle(5300);
    Capture("menu");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "Play");
    Settle(900);
    Capture("songs");
    Check(Picker().VisiblePanelCount == 5, "four original songs plus the library settings row");
    Check(BeatmapDatabase.BeatmapInfo.Count == 0, "opening a library creates no scores");
    window.MouseDown(new Point(345, 255), MouseButton.Left);
    Settle(1200);
    Check(Picker().Browsing && osum.Audio.AudioEngine.Music.IsElapsing &&
          osum.Audio.AudioEngine.Music.DimmableVolume > .1f, "a held preview recovers after ducking");
    window.MouseUp(new Point(345, 255), MouseButton.Left);
    Tick();
    Click(345, 255);
    Until(() => Player.Beatmap != null && !Picker().Browsing, "select song");
    Settle(1150);
    Capture("modes");
    if (args.Contains("--classic"))
    {
        Click(969, 605);
        Until(() => Director.CurrentOsuMode == OsuMode.Play && Player.Autoplay && !Director.IsTransitioning, "Autoplay");
        Until(() => ((Player)Director.CurrentMode).CurrentScore.totalSuccessfulHits >= 15, "first stream patterns", 30000);
        Check(((Player)Director.CurrentMode).CurrentScore.countMiss == 0, "stream autoplay has no misses");
        Capture("stream");
        KeyTap(PhysicalKey.Escape);
        Settle(450);
        Click(889, 80);
        Until(() => Picker() != null && !Director.IsTransitioning && !Player.Autoplay, "leave stream autoplay");
        Check(LocalScores.Load(Player.Beatmap, Player.Difficulty).Count == 0, "autoplay creates no scores");
        Console.WriteLine("Desktop stream autoplay passed.");
        return;
    }
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentOsuMode == OsuMode.Play && !Director.IsTransitioning, "Play a stream pack");
    Check(Player.Beatmap is { IsStandard: false }, "original stream chart");
    PointerPair(true);
    KeyTap(PhysicalKey.Escape);
    Settle(450);
    Click(889, 80);
    Until(() => Picker() != null && !Director.IsTransitioning, "quit through original pause menu");
    Settle(700);
    KeyTap(PhysicalKey.Escape);
    Settle(600);
    Click(335, 603);
    AtSettingsSection(2);
    Capture("sources");
    Click(568, 219);
    Until(() => SongLibrary.Active == MapSource.Stable && !SongLibrary.Busy, "use the saved stable folder");
    Capture("stable");
    ExitSettings();
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "return to stable songs");
    Settle(450);
    Check(SongLibrary.Songs.Count == LibraryFixture.SongCount, "all tracks grouped on one list");
    Check(SongLibrary.Songs[0].Count == 5, "a five-chart set");
    Check(Picker().VisiblePanelCount < 13, "virtualization at top");
    Until(() => SongLibrary.Songs[0].Set.Difficulties.All(d => d.StarRating.HasValue),
        "rate visible stable charts before opening a song");
    Check(SongLibrary.Songs[^1].Set.Difficulties[0].StarRating == null, "skip ratings far outside the viewport");
    Capture("stable-songs");
    int recordCount = BeatmapDatabase.BeatmapInfo.Count;
    window.MouseWheel(new Point(888, 320), new Vector(0, -50));
    Settle(300);
    Check(Picker().VisiblePanelCount < 13, "virtualization during wheel scrolling");
    KeyTap(PhysicalKey.End);
    Settle(100);
    Check(Picker().VisiblePanelCount < 13, "virtualization near end");
    Check(BeatmapDatabase.BeatmapInfo.Count == recordCount, "scrolling creates no scores");
    Capture("end");
    KeyTap(PhysicalKey.Home);
    KeyTap(PhysicalKey.F, RawInputModifiers.Control);
    window.KeyTextInput("shoreline");
    Settle(170);
    Check(Picker().VisiblePanelCount == 3, "search keeps only matching rows and navigation");
    Capture("search");
    KeyTap(PhysicalKey.Enter);
    Until(() => Player.Beatmap?.Entry != null && !Picker().Browsing, "select imported song");
    Settle(1100);
    Capture("variants");
    Check(Thumbnail() is { Red: > 235, Green: < 30 }, "first difficulty cover");
    Check(Player.Beatmap.Title == LibraryFixture.Featured && Player.Beatmap.Entry.ApproachRate == 7.5, "median difficulty");
    Check(Player.Beatmap.Entry.StarRating is >= 0 and < 4, "calculate local stars independently of AR");
    string id = Player.Beatmap.ContainerFilename;
    KeyTap(PhysicalKey.ArrowRight);
    Check(Player.Beatmap.Entry.ApproachRate == 9.5 && Player.Beatmap.ContainerFilename != id, "right changes chart");
    KeyTap(PhysicalKey.ArrowRight);
    Settle(350);
    Capture("hardest");
    Check(Thumbnail() is { Green: > 235, Red: < 30 }, "updated difficulty cover");
    Check(Player.Beatmap.Entry.ApproachRate == 10, "hardest difficulty");
    KeyTap(PhysicalKey.ArrowLeft);
    Settle(330);
    Click(1080, 40);
    Settle(700);
    Capture("info");
    window.Width = 800;
    window.Height = 600;
    Settle(320);
    using (var info = ReadFrame())
    {
        Check(info.GetPixel(20, 10).Green > 45 && info.GetPixel(750, 590).Green > 45,
            "Song Info cover fills a resized 4:3 window");
        int detailPixels = 0;
        for (int y = 365; y < 455; y++)
            for (int x = 70; x < 730; x++)
                if (info.GetPixel(x, y).Red > 160) detailPixels++;
        Check(detailPixels > 900, "object and slider details remain visible on Song Info");
    }
    Capture("info-narrow");
    window.Width = 1136;
    window.Height = 640;
    Settle(250);
    KeyTap(PhysicalKey.Escape);
    Settle(800);
    Check(Player.Beatmap.Entry.ApproachRate == 9.5 && Picker()?.VisibleCircles == 5,
        "closing Song Info retains the chosen difficulty");
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentOsuMode == OsuMode.Play && !Director.IsTransitioning, "Play a standard chart");
    Check(DifficultyManager.PreEmpt == 525, "selected AR 9.5");
    PointerPair(false);
    KeyTap(PhysicalKey.Escape);
    Check(((Player)Director.CurrentMode).IsPaused, "pause");
    Settle(520);
    Capture("pause");
    KeyTap(PhysicalKey.Escape);
    Until(() => Clock.AudioTime >= 1530, "approach circle");
    Capture("playing");
    foreach (var (time, x, y) in new[] { (1800, 32, 358), (2500, 256, 192), (3600, 489, 32) })
    {
        AimMouse(new Point(568 + (x - 256) * 640d / 480, 320 + (y - 192) * 640d / 480));
        Until(() => Clock.AudioTime >= time - 12, "first judgement");
        TapOnBeat(time == 2500 ? secondHit : firstHit);
    }
    var score = ((Player)Director.CurrentMode).CurrentScore;
    Check(score.totalSuccessfulHits == 3 && score.countMiss == 0, $"{firstHit}/{secondHit} hit at cursor");
    Until(() => Director.CurrentOsuMode == OsuMode.Results && !Director.IsTransitioning, "results");
    Settle(2550);
    Capture("results");
    KeyTap(PhysicalKey.Escape);
    Until(() => Picker() != null && !Director.IsTransitioning, "return to selected song");
    Settle(500);
    Check(Player.Beatmap?.Entry?.ApproachRate == 9.5, "preserve selected chart");
    Capture("returned");
    var history = LocalScores.Load(Player.Beatmap, Player.Difficulty);
    Check(history.Count == 1 && history.Single().totalScore == score.totalScore && history.Single().date != default,
        "offline ranking survives reload");
    Click(644, 605);
    Settle(450);
    Capture("ranking");
    Click(460, 199);
    Until(() => Director.CurrentOsuMode == OsuMode.Results && !Director.IsTransitioning, "view local score");
    Settle(550);
    Check(LocalScores.Load(Player.Beatmap, Player.Difficulty).Count == 1, "viewing scores doesn't record another play");
    KeyTap(PhysicalKey.Escape);
    Until(() => Picker() != null && !Director.IsTransitioning, "return to ranking");
    Settle(650);
    Capture("back-to-ranking");
    KeyTap(PhysicalKey.Escape);
    Settle(520);
    KeyTap(PhysicalKey.ArrowLeft);
    Settle(350);
    Check(Player.Beatmap.Entry.ApproachRate == 7.5 && LocalScores.Load(Player.Beatmap, Player.Difficulty).Count == 0,
        "per-chart ranking");
    KeyTap(PhysicalKey.Escape);
    Settle(550);
    KeyTap(PhysicalKey.Escape);
    Settle(150);
    Check(Picker()?.VisiblePanelCount is > 4 and < 13, "Esc exits search");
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

void Until(Func<bool> done, string reason, int timeout = 7000)
{
    var t = Stopwatch.StartNew();
    while (!done())
    {
        if (t.ElapsedMilliseconds > timeout)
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

SKBitmap ReadFrame()
{
    using var image = window.CaptureRenderedFrame();
    using var data = new MemoryStream();
    image.Save(data);
    data.Position = 0;
    return SKBitmap.Decode(data);
}

SKColor Thumbnail()
{
    using var frame = ReadFrame();
    return frame.GetPixel(70, 50);
}

void KeyTap(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
{
    window.KeyPressQwerty(key, modifiers);
    window.KeyReleaseQwerty(key, modifiers);
    Tick();
}

// The headless window helpers render up to ten frames before AND after
// each event. Use Avalonia's routed events for time-sensitive gestures,
// otherwise an intended click can become a 400 ms preview on a busy host.
GameView Surface() => window.GetVisualDescendants().OfType<GameView>().Single();

void AimMouse(Point point)
{
    var view = Surface();
    view.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, view, timedMouse, window, point,
        (ulong)Clock.Time, new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other), KeyModifiers.None));
}

void TapOnBeat(PhysicalKey key)
{
    var view = Surface();
    view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key.ToQwertyKey(), PhysicalKey = key });
    view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key.ToQwertyKey(), PhysicalKey = key });
    Tick();
}

void Click(double x, double y)
{
    var point = new Point(x, y);
    if (Picker()?.Browsing == true || (Director.CurrentMode is Options && args.Contains("--sections")))
    {
        var view = Surface();
        AimMouse(point);
        view.RaiseEvent(new PointerPressedEventArgs(view, timedMouse, window, point, (ulong)Clock.Time,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
        Tick();
        view.RaiseEvent(new PointerReleasedEventArgs(view, timedMouse, window, point, (ulong)Clock.Time,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
        Tick();
        return;
    }
    window.MouseMove(point);
    window.MouseDown(point, MouseButton.Left);
    Tick();
    window.MouseUp(point, MouseButton.Left);
    Tick();
}

void VerifyFooter()
{
    foreach (var (w, h) in new[] { (1136, 640), (800, 600), (1001, 701), (960, 540), (1120, 630), (1280, 720),
        (1440, 900), (1470, 920), (1920, 1080), (2240, 1260), (2560, 1080), (2940, 1840), (1024, 840) })
    {
        window.Width = w;
        window.Height = h;
        Settle(220);
        using var frame = ReadFrame();
        if (frame.Width != w || frame.Height != h) throw new InvalidOperationException($"Unexpected client size {frame.Width}x{frame.Height}");
        Capture($"footer-{w}x{h}");
        var area = Surface().Target;
        FooterLayoutTests.Verify(frame, area, area.Width / GameBase.BaseSize.X);
    }
    if (inspect < 0)
    {
        // Check the neighbours on both sides of each angled boundary
        // while the viewport is letterboxed.
        var area = Surface().Target;
        double unit = area.Width / GameBase.BaseSize.X;
        void FooterClick(double right, double up = 26) => Click(area.Right - right * unit, area.Bottom - up * unit);
        FooterClick(448, 55);
        Check(!Picker().ModsOpen && Picker().VisibleCircles == 5, "a click above the slope is ignored");
        FooterClick(439);
        Check(Picker().ModsOpen, "green side of the Mods/Ranking joint");
        Settle(400);
        KeyTap(PhysicalKey.Escape);
        Settle(320);
        foreach (var right in new[] { 431, 223 })
        {
            FooterClick(right);
            Check(Picker() is { ModsOpen: false, VisibleCircles: 0 } && !Player.Autoplay,
                "gold side of each Ranking joint");
            Settle(550);
            KeyTap(PhysicalKey.Escape);
            Until(() => Picker()?.VisibleCircles == 5, "return from ranking");
            Settle(760);
        }
        FooterClick(216);
        Until(() => Director.CurrentMode is Player { Watching: true } && !Director.IsTransitioning,
            "blue side of the Ranking/Autoplay joint");
    }
    Console.WriteLine("Desktop footer alignment passed.");
}

void ModFlow()
{
    Until(() => !Director.IsTransitioning, "initial load");
    ModAnimation.Verify();
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "open picker");
    KeyTap(PhysicalKey.F1);
    Check(Picker().ModsOpen, "F1 from the song list");
    Settle(450);
    Capture("mods");
    KeyTap(PhysicalKey.Q);
    KeyTap(PhysicalKey.A);
    KeyTap(PhysicalKey.D);
    KeyTap(PhysicalKey.D);
    KeyTap(PhysicalKey.F);
    KeyTap(PhysicalKey.C);
    Check(SongSelectMode.SelectedMods == (PlayMods.HR | PlayMods.NC | PlayMods.HD | PlayMods.SO), "toggle HR/NC/HD/SO");
    Capture("active");
    window.Width = 800;
    window.Height = 600;
    Settle(380);
    Capture("narrow");
    window.Width = 1136;
    window.Height = 640;
    Settle(300);
    KeyTap(PhysicalKey.Escape);
    Check(Picker().Browsing, "close without leaving the song list");
    window.KeyTextInput("shoreline");
    Settle(300);
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.VisibleCircles > 0, "select standard chart");
    Settle(950);
    Capture("mod-chart");
    ModResultTests.Verify(root, Player.Beatmap);
    Click(568, 222);
    Check(Picker().ModsOpen, "active icons reopen the selector");
    Settle(450);
    Click(627, 594);
    Check(SongSelectMode.SelectedMods == PlayMods.None, "reset ribbon clears the active set");
    KeyTap(PhysicalKey.Escape);
    Settle(320);
    Click(260, 608);
    Check(Picker().ModsOpen, "open mods in the native footer");
    Settle(450);
    KeyTap(PhysicalKey.S, RawInputModifiers.Shift);
    Check(SongSelectMode.SelectedMods.Has(PlayMods.PF), "shift selects perfect");
    KeyTap(PhysicalKey.Digit1);
    Check(SongSelectMode.SelectedMods == PlayMods.None, "reset");
    Click(210, 166);
    Check(SongSelectMode.SelectedMods == PlayMods.EZ, "mouse selects Easy");
    Click(930, 590);
    Settle(320);
    Capture("done");
    Check(!Picker().ModsOpen && Picker().VisibleCircles == 5, $"Done preserves the chart {Picker().ModsOpen} / {Picker().VisibleCircles}");
    KeyTap(PhysicalKey.F1);
    KeyTap(PhysicalKey.Digit1);
    KeyTap(PhysicalKey.A);
    KeyTap(PhysicalKey.D);
    KeyTap(PhysicalKey.Enter);
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentMode is Player && !Director.IsTransitioning, "play HRDT");
    var play = (Player)Director.CurrentMode;
    Check(play.Mods == (PlayMods.HR | PlayMods.DT) && DifficultyManager.Standard.ApproachRate == 10,
        "snapshot the selected mods at launch");
    Check(Math.Abs(play.HitObjectManager.ActiveStreamObjects[0].Position.Y - 26) < .01, "reflected first note");
    KeyTap(PhysicalKey.Escape);
    Settle(500);
    Click(889, 80);
    Until(() => Picker()?.VisibleCircles == 5 && !Director.IsTransitioning, "quit to the same song");
    KeyTap(PhysicalKey.Escape);
    Until(() => Picker()?.Browsing == true, "return to list for Cinema shortcut");
    Settle(620);
    KeyTap(PhysicalKey.Enter, RawInputModifiers.Control | RawInputModifiers.Shift);
    Until(() => Director.CurrentMode is Player { Cinema: true } && !Director.IsTransitioning, "start Cinema from song list");
    Check(SongSelectMode.SelectedMods == (PlayMods.HR | PlayMods.DT), "one-shot Cinema does not replace selected mods");
    KeyTap(PhysicalKey.Escape);
    Until(() => Picker()?.VisibleCircles == 5 && !Director.IsTransitioning, "leave Cinema to the same chart");
    KeyTap(PhysicalKey.Enter, RawInputModifiers.Meta);
    Until(() => Director.CurrentMode is Player { Watching: true, Cinema: false } && !Director.IsTransitioning,
        "command-enter starts Auto");
}

void InputFlow()
{
    var view = window.GetVisualDescendants().OfType<GameView>().Single();
    using var pen = new Pointer(Pointer.GetNextFreeId(), PointerType.Pen, true);
    void Hover(Point point) => view.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, view, pen,
        window, point, (ulong)Clock.Time, new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other),
        KeyModifiers.None));
    void Tip(Point point, bool down)
    {
        var properties = new PointerPointProperties(RawInputModifiers.None, down
            ? PointerUpdateKind.LeftButtonPressed : PointerUpdateKind.LeftButtonReleased);
        view.RaiseEvent(down
            ? new PointerPressedEventArgs(view, pen, window, point, (ulong)Clock.Time, properties, KeyModifiers.None)
            : new PointerReleasedEventArgs(view, pen, window, point, (ulong)Clock.Time, properties,
                KeyModifiers.None, MouseButton.Left));
    }
    void Aim(Point expected, string message)
    {
        var target = view.ToGame(expected);
        Check(InputManager.TrackingPoints.Count > 0, message + " produced no keyboard contact");
        foreach (var contact in InputManager.TrackingPoints)
            Check(Math.Abs(contact.Location.X - target.X) < .1 && Math.Abs(contact.Location.Y - target.Y) < .1,
                $"{message}: expected {target}, got {contact.Location}");
    }

    Until(() => !Director.IsTransitioning, "initial load");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "open picker");
    window.KeyTextInput("shoreline");
    Settle(300);
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.VisibleCircles > 0, "open a test chart");
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentOsuMode == OsuMode.Play && !Director.IsTransitioning, "enter gameplay");
    window.MouseMove(new Point(130, 180));
    Hover(new Point(797, 380));
    Check(!InputManager.IsPressed, "hovering the pen is not a tap");
    window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
    Aim(new Point(797, 380), "D follows pen hover after using a trackpad");
    Hover(new Point(215, 511));
    window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.None);
    Check(InputManager.TrackingPoints.Count == 2, "independent D/F holds");
    Aim(new Point(215, 511), "held D and new F follow the pen");
    window.MouseMove(new Point(876, 98));
    Aim(new Point(876, 98), "switch back to the mouse during a hold");
    window.KeyReleaseQwerty(PhysicalKey.F, RawInputModifiers.None);
    window.KeyReleaseQwerty(PhysicalKey.D, RawInputModifiers.None);
    Check(!InputManager.IsPressed, "release both keys");
    // Absolute positioning can move the native cursor between the last
    // routed pointer event and a key press.
    var cursor = new Point(283, 381);
    GameApp.CursorPosition = _ => cursor;
    window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
    Aim(cursor, "D samples the window cursor on key-down");
    cursor = new Point(958, 501);
    window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.None);
    Aim(cursor, "F samples the new cursor even without a mouse move");
    window.KeyReleaseQwerty(PhysicalKey.F, RawInputModifiers.None);
    window.KeyReleaseQwerty(PhysicalKey.D, RawInputModifiers.None);
    cursor = new Point(-10, 55);
    window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
    Check(!InputManager.IsPressed, "do not tap at the last in-window position after exiting");
    window.KeyReleaseQwerty(PhysicalKey.D, RawInputModifiers.None);
    GameApp.CursorPosition = null;
    var config = GameHost.Controls;
    Check(!config.MouseButtons, "start with taps disabled");
    Tip(new Point(391, 354), true);
    Check(!InputManager.IsPressed, "disabled pen tip must not create a hit");
    window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.None);
    Aim(new Point(391, 354), "pen down still aims F");
    Tip(new Point(391, 354), false);
    Check(InputManager.TrackingPoints.Count == 1, "pen release must not lift F");
    window.KeyReleaseQwerty(PhysicalKey.F, RawInputModifiers.None);
    window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.None);
    window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.None);
    window.KeyReleaseQwerty(PhysicalKey.F10, RawInputModifiers.None);
    Check(config.MouseButtons, "F10 toggles once including key repeat");
    Tip(new Point(708, 176), true);
    Aim(new Point(708, 176), "pen tip");
    Hover(new Point(651, 220));
    Aim(new Point(651, 220), "pen drag");
    KeyTap(PhysicalKey.F10);
    Check(!InputManager.IsPressed && !config.MouseButtons, "F10 releases the pen");
    Tip(new Point(651, 220), false);
    KeyTap(PhysicalKey.F10);
    var here = new Point(313, 238);
    window.MouseDown(here, MouseButton.Left);
    Aim(here, "mouse click at its own position");
    window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
    Check(InputManager.TrackingPoints.Count == 2, "independent mouse and keyboard");
    KeyTap(PhysicalKey.F10);
    Check(!config.MouseButtons && InputManager.TrackingPoints.Count == 1, "F10 keeps D held");
    KeyTap(PhysicalKey.F10);
    window.MouseMove(new Point(500, 306), RawInputModifiers.LeftMouseButton);
    Check(InputManager.TrackingPoints.Count == 1, "reenabling while dragging must not create a new click");
    Aim(new Point(500, 306), "D follows a mouse drag");
    window.MouseUp(new Point(500, 306), MouseButton.Left);
    window.KeyReleaseQwerty(PhysicalKey.D, RawInputModifiers.None);
    KeyTap(PhysicalKey.F10);
    Check(!config.MouseButtons && !InputManager.IsPressed, "buttons released before the chart");
    Capture("clicks-off");
    // Start the timing test on its own playback clock. Exercising key
    // repeat and capture above can take longer than the first approach.
    var before = Director.CurrentMode;
    Director.ChangeMode(OsuMode.Play);
    Until(() => Director.CurrentMode is Player && Director.CurrentMode != before && !Director.IsTransitioning,
        "restart for the timed input test");
    // Resizing mid-song preserves the original 1136x640 playfield. Aim
    // using the visible field, independently of the game's inverse transform.
    window.Width = 800;
    window.Height = 600;
    Until(() => view.Bounds.Width == 800 && view.Bounds.Height == 600, "resize during play");
    Check(view.Target.Top > 70, "letterbox the wide playfield");
    GameApp.CursorPosition = _ => new Point(400, 40);
    window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
    Check(!InputManager.IsPressed, "pressing in the black border must not reuse a previous aim");
    window.KeyReleaseQwerty(PhysicalKey.D, RawInputModifiers.None);
    GameApp.CursorPosition = null;
    Check(Clock.AudioTime < 1800, "test started before the first note");
    const double scale = 800d / 1136 * 640 / 480;
    Point Field(double x, double y) => new(400 + (x - 256) * scale, 300 + (y - 192) * scale);
    foreach (var (time, x, y) in new[] { (1800, 32, 358), (2500, 256, 192), (3600, 489, 32) })
    {
        var target = Field(x, y);
        if (time == 2500) window.MouseMove(target);
        else Hover(target);
        Until(() => Clock.AudioTime >= time - 12, "in-time D/F input");
        TapOnBeat(time == 2500 ? PhysicalKey.F : PhysicalKey.D);
    }
    var score = ((Player)Director.CurrentMode).CurrentScore;
    Check(score.totalSuccessfulHits == 3 && score.countMiss == 0, $"D/F in three positions: {score.totalSuccessfulHits}/3");

    // Keep F down for a full slider with clicks disabled. The OS cursor
    // can move without any pointer event reaching the game window.
    Until(() => Clock.AudioTime >= 4490, "slider head");
    cursor = Field(116, 192);
    GameApp.CursorPosition = _ => cursor;
    // KeyPressQwerty renders up to ten frames before dispatch. Send the
    // routed key event now to avoid skipping the start of the slider.
    view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F, PhysicalKey = PhysicalKey.F });
    Until(() =>
    {
        double progress = Math.Clamp((Clock.AudioTime - 4500) / 1000d, 0, 1);
        cursor = Field(116 + 280 * progress, 192);
        return Clock.AudioTime >= 5540;
    }, "slider tail");
    Aim(Field(396, 192), "held F at the slider tail");
    view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.F, PhysicalKey = PhysicalKey.F });
    GameApp.CursorPosition = null;
    Check(score.maxCombo == 6 && score.totalSuccessfulHits == 4 && score.countMiss == 0 && !InputManager.IsPressed,
        $"F follows the live cursor through the slider tick and tail, combo {score.maxCombo}/6");
}

void PointerPair(bool stream)
{
    window.MouseMove(new Point(221, 280));
    window.KeyPressQwerty(pin, RawInputModifiers.None);
    Tick();
    Check(!InputManager.IsPressed, "pinning never scores a hit");
    window.MouseMove(new Point(811, 320));
    window.KeyPressQwerty(firstHit, RawInputModifiers.None);
    window.KeyPressQwerty(secondHit, RawInputModifiers.None);
    Tick();
    Check(InputManager.TrackingPoints.Count == 2, "independent key contacts");
    var z = InputManager.TrackingPoints[0];
    var x = InputManager.TrackingPoints[1];
    Check((z.Location.X - x.Location.X > 500) == stream, "secondary aim only in original stream maps");
    window.MouseMove(new Point(907, 320));
    Check((z.Location.X - x.Location.X > 500) == stream, "independent hold follows its own pointer");
    window.KeyReleaseQwerty(secondHit, RawInputModifiers.None);
    window.KeyReleaseQwerty(firstHit, RawInputModifiers.None);
    window.KeyReleaseQwerty(pin, RawInputModifiers.None);
    Tick();
    Check(InputManager.TrackingPoints.Count == 0 && !InputManager.IsPressed, "no stuck contacts");
}


void AtSettingsSection(int section)
{
    Until(() => Director.CurrentMode is Options options && !Director.IsTransitioning &&
        options.SectionIndex == section && !options.SwitchingSection, $"show settings section {section}");
    Tick();
}

void ExitSettings()
{
    Check(Director.CurrentMode is Options { SectionIndex: > 0, SwitchingSection: false },
        "leave a settled settings page");
    KeyTap(PhysicalKey.Escape);
    AtSettingsSection(0);
    KeyTap(PhysicalKey.Escape);
}

void SectionsFlow()
{
    Until(() => !Director.IsTransitioning, "initial load");
    KeyTap(PhysicalKey.Comma, RawInputModifiers.Control);
    AtSettingsSection(6);
    Click(820, 24);
    AtSettingsSection(0);
    Capture("index");
    string[] names = ["general", "beatmaps", "gameplay", "audio", "keyboard", "mouse", "window", "fps"];
    for (int i = 0; i < names.Length; i++)
    {
        Click(i % 2 == 0 ? 390 : 747, 213 + i / 2 * 93);
        int section = i < 4 ? i + 1 : i + 2;
        if (i == 0)
        {
            Check(Director.CurrentMode is Options { SectionIndex: 1, SwitchingSection: true },
                "selecting General starts a transition");
            // This would start the setup wizard if the incoming controls were active.
            Click(568, 312);
            Settle(125);
            Capture("section-opening");
        }
        AtSettingsSection(section);
        if (i == 0)
        {
            // Wheeling and dragging in blank space must not reveal other pages.
            window.MouseWheel(new Point(230, 360), new Vector(0, -5));
            window.MouseDown(new Point(160, 430), MouseButton.Left);
            window.MouseMove(new Point(160, 155));
            window.MouseUp(new Point(160, 155), MouseButton.Left);
            Settle(400);
            Check(Director.CurrentMode is Options { SectionIndex: 1, SwitchingSection: false },
                "wheel and drag do not move away from General");
            using var frame = ReadFrame();
            Check(frame.GetPixel(360, 333).Blue > 160, "the setup button stays in its original row");
        }
        Capture(names[i]);
        if (i == 3)
        {
            Check(((Options)Director.CurrentMode).MasterVisible, "audio jump");
            Click(568, 590);
            AtSettingsSection(5);
            Check(!((Options)Director.CurrentMode).MasterVisible, "inactive mixer is hidden");
            Capture("volume");
        }
        Click(40, 610);
        if (i == 0)
        {
            Settle(80);
            Capture("section-closing");
        }
        AtSettingsSection(0);
    }

    Click(747, 306);
    TapOnBeat(PhysicalKey.Escape);
    AtSettingsSection(0);
    KeyTap(PhysicalKey.PageDown);
    AtSettingsSection(1);
    KeyTap(PhysicalKey.PageUp);
    AtSettingsSection(0);
    window.Width = 800;
    window.Height = 600;
    Settle(380);
    Capture("index-narrow");
    KeyTap(PhysicalKey.Tab, RawInputModifiers.Shift);
    AtSettingsSection(9);
    Capture("fps-narrow");
    KeyTap(PhysicalKey.Tab);
    AtSettingsSection(0);
    Capture("index-return");
    Click(539, 361);
    AtSettingsSection(7);
    Click(400, 313);
    Check(GameHost.Controls.ScrollSpeed == 125, "resized slider matches pointer");
    Capture("mouse-narrow");
    window.Width = 1470;
    window.Height = 920;
    Settle(350);
    AtSettingsSection(7);
    Capture("mouse-wide");
    window.MouseDown(new Point(700, 400), MouseButton.XButton1);
    window.MouseUp(new Point(700, 400), MouseButton.XButton1);
    AtSettingsSection(0);
    Click(45, 865);
    Until(() => Director.CurrentOsuMode == OsuMode.MainMenu && !Director.IsTransitioning,
        "back from the section chooser closes Options");
}

void LanguageFlow()
{
    Until(() => !Director.IsTransitioning, "initial load");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "song select");
    string system = GameHost.Language.Name;
    KeyTap(PhysicalKey.Comma, RawInputModifiers.Control);
    AtSettingsSection(6);
    KeyTap(PhysicalKey.Home);
    AtSettingsSection(0);
    Click(390, 213);
    AtSettingsSection(1);
    Capture("language");
    foreach (string language in new[] { system == "ru" ? "en" : "ru", system })
    {
        var old = Director.CurrentMode;
        Click(language == "ru" ? 695 : 441, 219);
        Until(() => Director.CurrentMode != old && !Director.IsTransitioning, "reopen settings in " + language);
        AtSettingsSection(1);
        Capture("language-" + language);
        Check(GameHost.Language.Name == language, "language selection");
        Check(GameBase.Config.GetValue("language", "") == language, "stored language");
        bool ru = GameHost.Language.TwoLetterISOLanguageName == "ru";
        Check(SongLibrary.Label(MapSource.Local) == (ru ? "Локальные карты" : "Local songs"), "library labels");
        string guide = osum.Localisation.LocalisationManager.GetString(osum.Localisation.OsuString.HitCircle1);
        Check(guide.StartsWith(ru ? "Наведите" : "Aim") && guide.Contains("Z"), "reload desktop tutorial strings");
    }
    RepeatSetup();
    ExitSettings();
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "return to picker after repeating setup");
}

void RepeatSetup()
{
    bool ru = GameHost.Language.Name == "ru";
    var config = GameHost.Controls;
    config.Bind(PlayAction.Hit1, PhysicalKey.D);
    int revision = SongLibrary.Revision;
    string rootBefore = SongLibrary.ActivePath;
    void Open()
    {
        Click(568, 312);
        Until(() => Director.CurrentMode is InitialSetup { Step: InitialSetup.Page.Language } &&
            !Director.IsTransitioning, "repeat setup from language selection");
        Check(!InitialSetup.Required, "optional setup does not reset first launch");
    }

    Open();
    Capture("repeat-language");
    if (!ru)
    {
        window.Width = 800;
        window.Height = 600;
        Settle(300);
    }
    if (ru) Click(40, 610);
    else KeyTap(PhysicalKey.Escape);
    AtSettingsSection(1);
    Check(SongLibrary.Revision == revision && !InitialSetup.Required, "back leaves the library and startup intact");
    if (!ru)
    {
        Capture("general-restored");
        window.Width = 1136;
        window.Height = 640;
    }
    Settle(300);
    Open();
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentMode is InitialSetup { Step: InitialSetup.Page.Gameplay }, "repeat controls");
    Check(config[PlayAction.Hit1] == PhysicalKey.D && GameHost.Language.Name == (ru ? "ru" : "en"),
        "repeat starts with the current language and bindings");
    Settle(240);
    Click(568, 380);
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentMode is InitialSetup { Step: InitialSetup.Page.Beatmaps }, "repeat library");
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentMode is InitialSetup { Step: InitialSetup.Page.Audio }, "repeat audio");
    KeyTap(PhysicalKey.Enter);
    AtSettingsSection(1);
    Check(SongLibrary.ActivePath == rootBefore && !InitialSetup.Required, "repeat keeps the current source");
    using var saved = new pConfigManager(Path.Join(root, "osum.cfg"));
    Check(saved.GetOptional("SetupComplete", false) && saved.GetOptional("KeyHit1", "") == "D" &&
        saved.GetOptional("BackgroundDim", -1) == 50, "repeat saves changes and keeps existing bindings");
}

void DesktopShortcuts()
{
    FrameLimitTests.Run(root);
    var config = GameHost.Controls;
    var centre = new Point(568, 320);
    void Wheel(double delta, RawInputModifiers modifiers = RawInputModifiers.Alt)
    {
        window.MouseWheel(centre, new Vector(0, delta), modifiers);
        Tick();
    }

    const RawInputModifiers cmd = RawInputModifiers.Meta;
    const RawInputModifiers ctrl = RawInputModifiers.Control;
    const RawInputModifiers shift = RawInputModifiers.Shift;
    const RawInputModifiers alt = RawInputModifiers.Alt;
    static bool HasFps()
    {
        return GameBase.MainSpriteManager.Sprites.OfType<osum.Graphics.Sprites.pText>()
            .Any(s => s.Text == "FPS" && s.Alpha > 0);
    }

    Until(() => !Director.IsTransitioning, "initial load");
    Settle(600);
    Until(HasFps, "compositor supplies the counter");
    Capture("menu-fps");
    Wheel(-1);
    Check(config.MasterVolume == 98, $"Alt+wheel in menu, got {config.MasterVolume}");
    Settle(120);
    Capture("menu-volume");
    Wheel(-.25);
    Wheel(-.25);
    Check(config.MasterVolume == 97, "accumulate small touchpad deltas");
    Wheel(1, RawInputModifiers.Shift | RawInputModifiers.Alt);
    Check(config.MasterVolume == 98, "fine volume step");
    Wheel(40);
    Check(config.MasterVolume == 100, "volume upper bound");
    Wheel(-100);
    Check(config.MasterVolume == 0, "volume lower bound");
    KeyTap(PhysicalKey.M, cmd | shift);
    Check(config.MasterVolume == 100, "restore last positive volume");
    KeyTap(PhysicalKey.ArrowDown, alt);
    KeyTap(PhysicalKey.ArrowDown, alt | shift);
    Check(config.MasterVolume == 97, "volume shortcuts from keyboard");
    KeyTap(PhysicalKey.M, ctrl | shift);
    Check(config.MasterVolume == 0, "mute without changing the mix");
    Capture("mute");
    KeyTap(PhysicalKey.M, cmd | shift);
    Check(config.MasterVolume == 97, "restore the mix");
    KeyTap(PhysicalKey.F, cmd | shift);
    Check(!config.ShowFps && !HasFps(), "hide counter");
    KeyTap(PhysicalKey.F, ctrl | shift);
    Check(config.ShowFps && HasFps(), "restore counter");

    KeyTap(PhysicalKey.Comma, cmd);
    AtSettingsSection(6);
    void PreviousSection(int target)
    {
        KeyTap(PhysicalKey.Tab, shift);
        AtSettingsSection(target);
    }
    PreviousSection(5);
    Capture("volume-options");
    Click(725, 282);
    Check(config.VolumeStep == 8, $"volume step slider ({config.VolumeStep})");
    Click(568, 372);
    Check(config.BackgroundVolume == 50, "inactive volume slider");
    Click(568, 195);
    Check(config.MasterVolume == 0, "mute button");
    Click(568, 195);
    Check(config.MasterVolume == 97, "unmute button");
    Wheel(-2);
    Check(config.MasterVolume == 81, "configured wheel step in options");
    Click(568, 459);
    Check(!config.ShowVolume, "wheel shortcuts keep options in place");
    Click(568, 459);
    Check(config.ShowVolume, "enable volume display");
    GameApp.Suspend();
    Check(config.EffectiveVolume == 41 && config.MasterVolume == 81, "inactive gain leaves master unchanged");
    GameApp.Resume();
    Check(config.EffectiveVolume == 81, "restore focus volume");

    KeyTap(PhysicalKey.End);
    AtSettingsSection(9);
    Capture("counter-options");
    Check(config.FrameLimit == 60 && frameLimits.Limit == 60, "default cap");
    foreach (var (x, expected) in new[] { (430, 120), (516, 144), (601, 240), (739, 0), (344, 60) })
    {
        Click(x, 219);
        Check(config.FrameLimit == expected && frameLimits.Limit == expected, $"clicked {expected}, got {config.FrameLimit}");
    }
    Click(568, 306);
    Check(!config.ShowFps && !HasFps(), "native FPS toggle");
    Click(745, 219);
    Check(config.FrameLimit == 0 && !HasFps(), "uncapped with counter hidden");
    window.WindowState = WindowState.Minimized;
    Check(frameLimits.Limit == 15 && config.FrameLimit == 0, "minimize without replacing the selected limit");
    window.WindowState = WindowState.Normal;
    Check(frameLimits.Limit == 0, "restore uncapped rendering");
    Settle(450);
    Capture("unlimited");
    window.Width = 800;
    window.Height = 600;
    Settle(300);
    Click(426, 190);
    Check(config.FrameLimit == 240 && frameLimits.Limit == 240, "240 FPS at 4:3 after resizing");
    Settle(400);
    Capture("frame-limit-narrow");
    window.Width = 1136;
    window.Height = 640;
    Settle(300);
    Click(502, 219);
    Check(config.FrameLimit == 144 && frameLimits.Limit == 144, "144 FPS after restoring widescreen");
    KeyTap(PhysicalKey.F, cmd | shift);
    Click(568, 395);
    Check(config.ShowFps && config.ShowFrameTime, "counter detail toggle");
    Click(568, 483);
    Check(config.CounterSize is >= 112 and <= 113, $"counter size slider ({config.CounterSize})");
    Click(568, 572);
    Check(config.CounterCorner == CounterPosition.BottomRight, "counter anchor button");
    Settle(420);
    Capture("counter-detail");
    using (var frame = ReadFrame())
    {
        var status = frame.GetPixel(340, 306);
        Check(status.Green > status.Red, $"quick FPS toggle left an incorrect status light: {status}");
    }
    PreviousSection(8);
    Capture("window-controls");
    Click(568, 312);
    Check(!config.RememberWindowSize, "disable window size restore");
    Click(568, 312);
    PreviousSection(7);
    Capture("mouse-controls");
    Click(568, 272);
    Check(config.RememberWindowSize && !config.MouseBack, "remember size and disable mouse back");
    Click(568, 272);
    Click(568, 578);
    Check(config.MouseBack && config.CursorColour == CursorTint.Pink, "select pink game cursor");
    Click(568, 348);
    PreviousSection(6);
    Capture("shortcuts");
    Click(568, 491);
    Check(config.ScrollSpeed == 125 && config.RetryDelay == 800, "scroll speed and retry hold time");
    KeyTap(PhysicalKey.End);
    AtSettingsSection(9);
    for (int i = 0; i < 4; i++) Click(568, 572);
    Check(config.CounterCorner == CounterPosition.Automatic, "all corners cycle back to Auto");
    KeyTap(PhysicalKey.Home);
    AtSettingsSection(0);
    Click(747, 306);
    AtSettingsSection(4);
    Wheel(-2);
    Settle(150);
    Capture("master-sync");
    Check(config.MasterVolume == 65, "master volume changed over its live slider");
    KeyTap(PhysicalKey.ArrowRight, shift);
    Check(Clock.USER_OFFSET == 5, "coarse offset adjustment");
    KeyTap(PhysicalKey.ArrowLeft, shift);
    ExitSettings();
    Until(() => Director.CurrentOsuMode == OsuMode.MainMenu && !Director.IsTransitioning, "close settings");
    using (var saved = new pConfigManager(Path.Join(root, "osum.cfg")))
    {
        var restored = new DesktopSettings(saved);
        Check(restored.FrameLimit == 144 && restored.ShowFps && restored.ShowFrameTime && restored.CounterSize == config.CounterSize &&
            restored.BackgroundVolume == 50 && restored.VolumeStep == 8 && restored.MasterVolume == 65 &&
            restored.RetryDelay == 800 && restored.ScrollSpeed == 125 && restored.CursorColour == CursorTint.Pink &&
            restored.MouseBack && restored.RememberWindowSize, "desktop preferences persist");
    }
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "open picker");
    window.KeyTextInput("Chart");
    Settle(400);
    KeyTap(PhysicalKey.Home);
    var matches = SongLibrary.Songs.Where(s => s.IsStandard && s.Matches(["Chart"], out _)).ToList();
    Check(matches.Count > 1, "random song fixture");
    KeyTap(PhysicalKey.F2);
    Check(Picker().Browsing, "random highlights a song without starting it");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.VisibleCircles > 0, "open random match");
    Check(matches.Skip(1).Any(s => s.Current.Title == Player.Beatmap.Title), "F2 respects filter and avoids the current song");
    Settle(850);
    var id = Player.Beatmap.Entry.Id;
    Wheel(-1);
    Check(config.MasterVolume == 57 && Player.Beatmap.Entry.Id == id, "Alt+wheel must not switch difficulty");
    Capture("difficulty-volume");
    Wheel(-1, RawInputModifiers.None);
    Check(Player.Beatmap.Entry.Id != id && config.MasterVolume == 57, "unmodified wheel still changes chart");
    window.MouseDown(centre, MouseButton.XButton1);
    window.MouseUp(centre, MouseButton.XButton1);
    Settle(550);
    Check(Picker().Browsing && !InputManager.IsPressed, "mouse back returns to the list without a click");
    KeyTap(PhysicalKey.Backspace, cmd);
    Settle(220);
    Check(Picker().Browsing && Picker().VisiblePanelCount > matches.Count + 2, "clear filter in place");
    window.Width = 800;
    window.Height = 600;
    Settle(450);
    Capture("narrow-counter");
    GameBase.Config.SaveConfig();
    using (var saved = new pConfigManager(Path.Join(root, "osum.cfg")))
    {
        var restored = new DesktopSettings(saved);
        Check(restored.WindowSize(1920, 1000) == (800, 600), $"restore last window size: {restored.WindowSize(1920, 1000)}");
        Check(restored.WindowSize(770, 520) == (770, 520), "fit a smaller working area");
    }
    KeyTap(PhysicalKey.Digit0, cmd);
    Settle(300);
    Check(window.Width == DesktopSettings.DefaultWidth && window.Height == DesktopSettings.DefaultHeight,
        $"reset window dimensions: {window.Width} x {window.Height}");
}

void ControlsFlow()
{
    var config = GameHost.Controls;
    var none = RawInputModifiers.None;
    Until(() => !Director.IsTransitioning, "initial animation");
    KeyTap(PhysicalKey.Comma, RawInputModifiers.Meta);
    AtSettingsSection(6);
    Capture("keys");
    Check(config[PlayAction.Hit1] == PhysicalKey.Z && config[PlayAction.Hit2] == PhysicalKey.X, "default keys");
    Click(434, 190);
    Settle(150);
    Capture("listening");
    KeyTap(PhysicalKey.F);
    Check(config[PlayAction.Hit1] == PhysicalKey.F, "rebind K1 using native button");
    Click(702, 190);
    KeyTap(PhysicalKey.Escape);
    Check(Director.CurrentMode is Options { SectionIndex: 6, SwitchingSection: false } && config[PlayAction.Hit2] == PhysicalKey.X,
        "Escape cancels key capture");
    Click(702, 190);
    KeyTap(PhysicalKey.F);
    Check(config[PlayAction.Hit1] == PhysicalKey.X && config[PlayAction.Hit2] == PhysicalKey.F, "swap duplicate keys");
    Click(434, 190);
    KeyTap(PhysicalKey.D);
    Check(config[PlayAction.Hit1] == PhysicalKey.D, "rebind K1 to D");
    Check(!config.Bind(PlayAction.Anchor, PhysicalKey.Escape) && !config.Bind(PlayAction.Hit2, PhysicalKey.F10),
        "reserved shortcuts");
    KeyTap(PhysicalKey.F10);
    Check(!config.MouseButtons, "toggle mouse buttons");
    using (var saved = new pConfigManager(Path.Join(root, "osum.cfg")))
    {
        var restored = new DesktopSettings(saved);
        Check(restored[PlayAction.Hit1] == PhysicalKey.D && restored[PlayAction.Hit2] == PhysicalKey.F &&
            !restored.MouseButtons, "control settings survive relaunch");
    }
    string guide = osum.Localisation.LocalisationManager.GetString(osum.Localisation.OsuString.HitCircle1);
    Check(guide.Contains("D") && guide.Contains("F") && !guide.Contains('<'), "tutorial uses bound keys");
    Capture("remapped");
    KeyTap(PhysicalKey.Home);
    AtSettingsSection(0);
    Click(747, 306);
    AtSettingsSection(4);
    Capture("audio-levels");
    Click(568, 195);
    Check(config.MasterVolume == 50, $"master volume slider, got {config.MasterVolume}");
    Check(osum.Audio.AudioEngine.Music.MaxVolume == 0 && osum.Audio.AudioEngine.Effect.Volume == 0,
        "master volume preserves the two channel gains");
    KeyTap(PhysicalKey.ArrowLeft);
    Check(Clock.USER_OFFSET == -1, "negative 1 ms fine adjustment");
    KeyTap(PhysicalKey.ArrowRight);
    Check(Clock.USER_OFFSET == 0, "positive 1 ms fine adjustment");
    config.ToggleWheel();
    KeyTap(PhysicalKey.End);
    AtSettingsSection(9);
    KeyTap(PhysicalKey.Tab, RawInputModifiers.Shift);
    AtSettingsSection(8);
    Capture("last-options");
    Click(568, 219);
    Check(config.Fullscreen && window.WindowState == WindowState.FullScreen, "native fullscreen toggle");
    KeyTap(PhysicalKey.F11);
    Check(!config.Fullscreen && window.WindowState == WindowState.Normal, "F11 and fullscreen button share state");
    Click(820, 24);
    AtSettingsSection(0);
    Click(390, 306);
    AtSettingsSection(3);
    Click(568, 195);
    Click(568, 272);
    Click(568, 348);
    Check(!config.ShowHud && !config.BackgroundPulse && config.BackgroundDim == 50,
        "toggle HUD, pulse and background dim");
    Click(820, 24);
    AtSettingsSection(0);
    Click(747, 399);
    AtSettingsSection(7);
    Capture("mouse-options");
    Click(568, 195);
    Check(config.MouseButtons, "re-enable clicks from the options button");
    Click(340, 195);
    Check(!config.MouseButtons, "disable clicks from the native status square");
    var keyTarget = window.GetVisualDescendants().OfType<GameView>().Single();
    keyTarget.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.None, PhysicalKey = PhysicalKey.F10 });
    keyTarget.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.None, PhysicalKey = PhysicalKey.F10 });
    Check(config.MouseButtons, "physical F10 works with no logical key");
    KeyTap(PhysicalKey.F10);
    Check(!config.MouseButtons, "restore keyboard-only play");
    Click(568, 425);
    Click(568, 501);
    Check(config.GameCursor && config.CursorSize == 125, $"native cursor controls {config.GameCursor}, {config.CursorSize}");
    var playView = window.GetVisualDescendants().OfType<GameView>().Single();
    var menuCursor = playView.Cursor;
    ExitSettings();
    Until(() => Director.CurrentOsuMode == OsuMode.MainMenu && !Director.IsTransitioning, "leave key bindings");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "open picker");
    Settle(600);
    Click(330, 255);
    Until(() => Picker()?.Browsing == false, "clicks remain enabled in menus");
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentOsuMode == OsuMode.Play && !Director.IsTransitioning, "play with custom bindings");
    Settle(1600);
    Check(playView.Cursor != menuCursor, "custom native cursor in play");
    var defaultCursor = playView.Cursor;
    config.CycleCursorColour();
    Tick();
    Check(config.CursorColour == CursorTint.Pink && playView.Cursor != defaultCursor &&
          playView.Cursor != menuCursor, "refresh native play cursor after a colour change");
    Capture("no-hud");
    KeyTap(PhysicalKey.Tab, RawInputModifiers.Shift);
    Check(config.ShowHud, "Shift+Tab restores HUD");
    Capture("with-hud");
    window.MouseWheel(new Point(568, 320), new Vector(0, 1));
    Tick();
    Check(config.MasterVolume == 52, "gameplay wheel controls master volume when enabled");
    config.ToggleWheel();
    window.MouseWheel(new Point(568, 320), new Vector(0, 1));
    Tick();
    Check(config.MasterVolume == 52, "gameplay wheel can be disabled");
    var playPoint = new Point(568, 320);
    window.MouseWheel(playPoint, new Vector(0, -3), RawInputModifiers.Alt);
    Tick();
    Check(config.MasterVolume == 46, "Alt+wheel works even when plain wheel in play is disabled");
    window.MouseWheel(playPoint, new Vector(1, 0), RawInputModifiers.Alt | RawInputModifiers.Shift);
    Tick();
    Check(config.MasterVolume == 47, "Shift+wheel mapped to the horizontal axis adjusts by 1%");
    window.MouseDown(playPoint, MouseButton.XButton1);
    window.MouseUp(playPoint, MouseButton.XButton1);
    Tick();
    Check(!InputManager.IsPressed && Director.CurrentMode is Player { IsPaused: false },
        "mouse back never hits or pauses a note");
    Capture("game-volume");
    window.MouseDown(new Point(568, 320), MouseButton.Left);
    Tick();
    Check(!InputManager.IsPressed, "mouse presses disabled on the playfield");
    window.MouseUp(new Point(568, 320), MouseButton.Left);
    window.KeyPressQwerty(PhysicalKey.Z, none);
    Check(!InputManager.IsPressed, "old binding inactive");
    window.KeyReleaseQwerty(PhysicalKey.Z, none);
    window.KeyPressQwerty(PhysicalKey.D, none);
    window.KeyPressQwerty(PhysicalKey.D, none);
    window.KeyPressQwerty(PhysicalKey.F, none);
    Check(InputManager.TrackingPoints.Count == 2, "two contacts with no key repeat");
    window.KeyReleaseQwerty(PhysicalKey.D, none);
    window.KeyReleaseQwerty(PhysicalKey.F, none);
    Check(!InputManager.IsPressed, "release remapped keys");
    Click(1107, 26);
    Check(((Player)Director.CurrentMode).IsPaused, "mouse can still pause");
    Settle(510);
    Check(playView.Cursor == menuCursor, "system cursor restored on pause");
    KeyTap(PhysicalKey.P);
    Settle(480);
    Check(!((Player)Director.CurrentMode).IsPaused, "custom pause key");
    KeyTap(PhysicalKey.F10);
    window.MouseDown(new Point(568, 320), MouseButton.Right);
    Tick();
    Check(InputManager.IsPressed, "right button re-enabled");
    GameApp.Suspend();
    Check(!InputManager.IsPressed && ((Player)Director.CurrentMode).IsPaused, "focus loss releases and pauses");
    window.MouseUp(new Point(568, 320), MouseButton.Right);
    Settle(470);
    KeyTap(PhysicalKey.Escape);
    Settle(450);
    var before = Director.CurrentMode;
    KeyTap(PhysicalKey.Backquote);
    Settle(580);
    Check(before == Director.CurrentMode && !Director.IsTransitioning, "quick tap does not restart");
    window.KeyPressQwerty(PhysicalKey.Backquote, none);
    Until(() => Director.CurrentMode != before && !Director.IsTransitioning, "hold to retry");
    window.KeyReleaseQwerty(PhysicalKey.Backquote, none);
    Check(Director.CurrentOsuMode == OsuMode.Play && Player.Beatmap != null, "retry same chart");
    config.ResetKeys();
    Check(config[PlayAction.Hit1] == PhysicalKey.Z && config[PlayAction.Hit2] == PhysicalKey.X, "reset bindings");
}

void CircleFlow()
{
    Until(() => !Director.IsTransitioning, "initial animation");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "open picker");
    void Filter(string title)
    {
        if (!Picker().Browsing)
        {
            KeyTap(PhysicalKey.Escape);
            Settle(500);
        }
        KeyTap(PhysicalKey.F, RawInputModifiers.Control);
        window.KeyTextInput(title);
        Settle(350);
        Check(Picker() is { Browsing: true, VisibleCircles: 0 }, "list indicators are separate from the chart selector");
    }

    // On the first search result, sample dot centres and the gaps inside
    // each ring. The same 12-unit spacing must work for every chart count.
    void CheckIndicators(string title, int columns, int topCount, int bottomCount = 0)
    {
        var song = SongLibrary.Songs.Single(s => s.IsStandard && s.Current.Title == title);
        Until(() => !song.NeedsRatings, "rate visible local charts", 1800);
        Tick();
        using var frame = ReadFrame();
        float unit = frame.Width / GameBase.BaseSize.X;
        int index = 0;
        void CheckLine(int count, float y)
        {
            for (int i = 0; i < count; i++, index++)
            {
                var colour = DifficultyColours.Ring(song.Set.Difficulties[index].StarRating);
                float x = frame.Width - (14 + 12 * (columns - 1 - i)) * unit;
                var dot = frame.GetPixel((int)x, (int)(y * unit));
                Check(Math.Abs(dot.Red - colour.Red) + Math.Abs(dot.Green - colour.Green) +
                      Math.Abs(dot.Blue - colour.Blue) < 14, $"{title} indicator {index + 1}: {dot}, expected {colour}");
                // High-star black rings also need a visible gap on a black row.
                var gap = frame.GetPixel((int)(x + 3.1f * unit), (int)(y * unit));
                Check(Math.Abs(dot.Red - gap.Red) + Math.Abs(dot.Green - gap.Green) + Math.Abs(dot.Blue - gap.Blue) > 40,
                    $"{title} indicator {index + 1} has no visible gap: {dot}, {gap}");
            }
        }
        CheckLine(topCount, bottomCount == 0 ? 189 : 182.5f);
        if (bottomCount != 0) CheckLine(bottomCount, 195.5f);
    }
    void Open(string title)
    {
        Filter(title);
        KeyTap(PhysicalKey.Enter);
        Until(() => Player.Beatmap?.Title == title && !Picker().Browsing, "choose " + title);
        Settle(1150);
    }
    Filter("Arches");
    CheckIndicators("Arches", 2, 2);
    window.MouseMove(new Point(1114, 282));
    Settle(100);
    Capture("song-two");
    Click(1114, 282);
    Until(() => Picker()?.VisibleCircles == 2, "open a song over its difficulty indicators");
    Check(Player.Beatmap.Entry.Version == "Arles", "the list opens the song without changing difficulty");
    Settle(250);
    Filter("Solstice");
    CheckIndicators("Solstice", 1, 1);
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.VisibleCircles == 1, "open one");
    Settle(750);
    Check(Picker().VisibleCircles == 1 && Player.Beatmap.Entry.StarRating == null, "one chart with unknown rating");
    Capture("one");
    Open("Arches");
    Check(Picker().VisibleCircles == 2 && Player.Beatmap.Entry.StarRating == 8.51, "two distinct circles");
    Capture("two");
    // Sample only the line below the name. The two test charts share AR
    // but their CS, OD and HP have different widths.
    int ParameterPixels()
    {
        using var bitmap = ReadFrame();
        int count = 0;
        for (int y = 467; y < 500; y++)
            for (int x = 200; x < 936; x++)
            {
                var colour = bitmap.GetPixel(x, y);
                if (colour is { Red: > 180, Green: > 190, Blue: > 210 }) count++;
            }
        return count;
    }
    int initial = ParameterPixels();
    Check(initial > 300, "show all four ratings below the difficulty");
    Click(624, 320);
    Settle(350);
    Check(Player.Beatmap.Entry.Version == "Midnight" && Player.Beatmap.Entry.ApproachRate == 9.3, "direct click changes chart");
    Check(DifficultyCircles.Parameters(Player.Beatmap.Entry) == "AR 9.3    CS 3.75    OD 9.25    HP 5.5"
        && ParameterPixels() > initial + 100, "repaint CS/OD/HP even when AR is unchanged");
    Capture("two-changed");
    window.MouseWheel(new Point(568, 320), new Vector(0, 1));
    Settle(320);
    Check(Player.Beatmap.Entry.Version == "Arles", "wheel returns to previous chart");
    Check(ParameterPixels() == initial, "wheel restores the original difficulty caption");
    Open("Liquid Future");
    Check(Picker().VisibleCircles == 0 && !Player.Beatmap.IsStandard, "original mode carousel restored");
    Capture("classic-return");
    KeyTap(PhysicalKey.ArrowRight);
    Check(Player.Difficulty == Difficulty.Expert, "classic mode buttons still work");
    Filter("Spectrum");
    CheckIndicators("Spectrum", 15, 15);
    Capture("song-fifteen");
    window.Width = 800;
    window.Height = 600;
    Settle(300);
    CheckIndicators("Spectrum", 15, 15);
    window.Width = 1136;
    window.Height = 640;
    Settle(300);
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.VisibleCircles == 15, "open fifteen");
    Settle(750);
    Check(Picker().VisibleCircles == 15, "all 15 circles visible at 16:9");
    Capture("fifteen");
    Click(130, 320);
    Settle(240);
    Check(Player.Beatmap.Entry.Version == "Chart 1", "pick first");
    Click(1006, 320);
    Settle(240);
    Check(Player.Beatmap.Entry.Version == "Chart 15", "pick last");
    window.MouseDown(new Point(1006, 320), MouseButton.Left);
    window.MouseMove(new Point(1123, 320), RawInputModifiers.LeftMouseButton);
    window.MouseUp(new Point(1123, 320), MouseButton.Left);
    Settle(420);
    Check(Player.Beatmap.Entry.Version == "Chart 13", $"drag skips two positions without playing, got {Player.Beatmap?.Entry?.Version}");
    Filter("Parade");
    CheckIndicators("Parade", 20, 20, 17);
    Capture("song-overflow");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.VisibleCircles > 0, "open large set");
    KeyTap(PhysicalKey.End);
    Settle(300);
    Check(Picker().FirstCircle + Picker().VisibleCircles == 57 && Player.Beatmap.Entry.Version == "Chart 57",
        "overflow must not limit the charts on the next screen");
    Capture("overflow-last");
    Filter("Marathon");
    CheckIndicators("Marathon", 20, 20, 20);
    Capture("song-forty");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.VisibleCircles > 0, "open forty");
    Settle(750);
    KeyTap(PhysicalKey.End);
    Settle(300);
    Check(Picker().FirstCircle + Picker().VisibleCircles == 40 && Player.Beatmap.Entry.Version == "Chart 40", "reveal last");
    Capture("forty");
    window.Width = 800;
    window.Height = 600;
    Settle(350);
    Check(Picker().FirstCircle + Picker().VisibleCircles == 40, "preserve current chart after resize");
    Capture("forty-narrow");
    KeyTap(PhysicalKey.Home);
    Settle(250);
    Check(Picker().FirstCircle == 0 && Player.Beatmap.Entry.Version == "Chart 1", "return to first");
    Click(100, 300);
    Until(() => Director.CurrentOsuMode == OsuMode.Play && !Director.IsTransitioning, "click selected circle to play");
    Check(DifficultyManager.PreEmpt == 1680, "play the chosen chart with AR 1");
}

void MissingSource()
{
    Until(() => GameBase.ActiveNotification != null, "unavailable Realm notification");
    Check(SongLibrary.Active == MapSource.Local && SongLibrary.Songs.Count == 4, "offline bundled library");
    Check(GameBase.Config.GetValue("MapSource", 0) == 2 && SongLibrary.PathFor(MapSource.Lazer) == Path.Join(root, "offline"),
        "preserve the preferred installation");
    Settle(750);
    KeyTap(PhysicalKey.Enter);
    Until(() => !Director.IsTransitioning && GameBase.ActiveNotification == null, "return to menu");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "open local tracks");
    var select = SongLibrary.Select(MapSource.Stable, stable);
    Until(() => select.IsCompleted, "select an available source");
    Check(select.Result && SongLibrary.Songs.Count == LibraryFixture.SongCount, "stable selection after fallback");
    int revision = SongLibrary.Revision;
    Directory.Move(stable, stable + ".unplugged");
    KeyTap(PhysicalKey.F5);
    Until(() => GameBase.ActiveNotification != null && !SongLibrary.Busy, "disconnected drive");
    Check(SongLibrary.Revision == revision && SongLibrary.Active == MapSource.Stable &&
          SongLibrary.Songs.Count == LibraryFixture.SongCount, "failed refresh leaves the open list intact");
    Directory.Move(stable + ".unplugged", stable);
    Settle(750);
    KeyTap(PhysicalKey.Enter);
    Until(() => GameBase.ActiveNotification == null, "dismiss drive warning");
    KeyTap(PhysicalKey.F5);
    Until(() => SongLibrary.Revision > revision && !SongLibrary.Busy, "recover after reconnect");
}

void ImportFlow()
{
    Until(() => !Director.IsTransitioning, "initial animation");
    var file = Path.Join(root, "cache", "fixtures", "import.osz");
    for (int pass = 0; pass < 2; pass++)
    {
        KeyTap(PhysicalKey.O, RawInputModifiers.Control);
        AtSettingsSection(2);
        int revisionBefore = SongLibrary.Revision;
        dialogs.Archive = file;
        Click(698, 453);
        Until(() => !SongLibrary.Busy && SongLibrary.Revision > revisionBefore, "import archive via system picker");
        Check(dialogs.FileRequests == pass + 1, "one file picker per click");
        ExitSettings();
        Until(() => Director.CurrentMode is not Options && !Director.IsTransitioning, "return from import");
        if (pass == 0) KeyTap(PhysicalKey.Enter);
        Until(() => Picker()?.Browsing == true && !Director.IsTransitioning, "show imported songs");
        Check(SongLibrary.Active == MapSource.Local && SongLibrary.Songs.Count == 5,
            "four original songs plus imported archive");
        Check(Directory.GetFiles(root, "*.osz").Length == 1, "a repeat import uses the existing archive");
    }
    window.KeyTextInput("Archive only");
    Settle(180);
    KeyTap(PhysicalKey.ArrowDown);
    int revision = SongLibrary.Revision;
    KeyTap(PhysicalKey.F5);
    Until(() => SongLibrary.Revision > revision && !SongLibrary.Busy, "refresh library");
    Settle(100);
    Check(Picker().VisiblePanelCount == 3, "refresh preserves the active search");
    Picker().StartSelected();
    Picker().StartSelected();
    Picker().GoBack();
    Settle(500);
    Check(Picker()?.Browsing == true, "Escape cancels the queued start while loading");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.VisibleCircles > 0, "archive difficulty ready");
    Settle(450);
    KeyTap(PhysicalKey.Enter);
    KeyTap(PhysicalKey.Escape);
    Settle(900);
    Check(Picker()?.Browsing == true && !Director.IsTransitioning && !Player.Autoplay,
        $"Escape cancels the start animation without a late transition ({Director.CurrentOsuMode}, {Director.PendingOsuMode}, {Picker()?.VisibleCircles}, {Player.Autoplay})");
    KeyTap(PhysicalKey.Enter);
    Settle(600);
    var archive = Directory.GetFiles(root, "*.osz").Single();
    File.Move(archive, archive + ".hidden");
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker()?.Browsing == true && GameBase.ActiveNotification != null, "missing chart returns to the list");
    File.Move(archive + ".hidden", archive);
    Settle(750);
    KeyTap(PhysicalKey.Enter);
    Until(() => GameBase.ActiveNotification == null, "dismiss missing chart notification");
    KeyTap(PhysicalKey.Enter);
    Until(() => Player.Beatmap?.Entry != null && !Picker().Browsing, "select imported archive");
    Check(Player.Beatmap.Title == "Archive only" && Player.Beatmap.Entry.ApproachRate == 6,
        "read the expected difficulty from a nested archive");
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentOsuMode == OsuMode.Play && !Director.IsTransitioning, "play imported archive");
    Check(DifficultyManager.PreEmpt == 1050, "archive AR 6");
    CheckPlayfield();
}

void CheckPlayfield()
{
    var upperLeft = GameBase.GamefieldToStandard(OpenTK.Vector2.Zero);
    var bottomRight = GameBase.GamefieldToStandard(GameBase.GamefieldBaseSize);
    float height = GameBase.BaseSizeFixedWidth.Y;
    Check(Math.Abs(upperLeft.Y - height * .1f) < .01f && Math.Abs(bottomRight.Y - height * .9f) < .01f,
        $"vertical playfield margins: {upperLeft.Y} and {height - bottomRight.Y} in {height}");
    Check((GameBase.StandardToGamefield(bottomRight) - GameBase.GamefieldBaseSize).Length < .01f,
        "pointer at lower right converts back to (512,384)");
    var surface = window.GetVisualDescendants().OfType<GameView>().Single();
    var rect = surface.Target;
    foreach (var (x, y) in new[] { (0, 0), (512, 0), (256, 192), (0, 384), (512, 384) })
    {
        var pixel = new Point(rect.Center.X + (x - 256) * rect.Height / 480,
                              rect.Center.Y + (y - 192) * rect.Height / 480);
        var point = new osum.Input.TrackingPoint(surface.ToGame(pixel));
        Check((point.GamefieldPosition - new OpenTK.Vector2(x, y)).Length < .01f,
            $"cursor on playfield point ({x},{y}) in {rect}");
    }
}

void SetupFlow()
{
    Until(() => Director.CurrentMode is InitialSetup && !Director.IsTransitioning, "first launch");
    var wizard = (InitialSetup)Director.CurrentMode;
    var kind = inspect >= 0 ? MapSource.Lazer : args.Contains("--local") ? MapSource.Local : MapSource.Stable;
    string folder = kind switch
    {
        MapSource.Local => SongLibrary.Local,
        MapSource.Lazer => Path.GetFullPath(args[inspect + 1]),
        _ => stable
    };
    void CheckSlider(int y)
    {
        using var image = ReadFrame();
        int white = Enumerable.Range(339, 453).Count(x => image.GetPixel(x, y) is { Red: > 200, Blue: > 200, Green: > 200 });
        Check(white > 10, $"visible slider text at {y}");
    }
    bool ru = args.Contains("--ru");
    void Page(InitialSetup.Page step)
    {
        Until(() => wizard.Step == step && !wizard.Busy, $"setup page {step}", inspect < 0 ? 7000 : 60000);
        Settle(360);
        Check(InitialSetup.Required, "incomplete setup must resume");
        Capture("setup-" + step);
    }

    Page(InitialSetup.Page.Language);
    Check(SongLibrary.Revision == 0, "avoid scanning before a library is chosen");
    Click(568, ru ? 284 : 383);
    Until(() => wizard.Step == InitialSetup.Page.Gameplay, "preview alternate language");
    Check(GameHost.Language.Name == (ru ? "en" : "ru"), "alternate language applied immediately");
    KeyTap(PhysicalKey.Escape);
    Page(InitialSetup.Page.Language);
    Click(568, ru ? 383 : 284);
    Page(InitialSetup.Page.Gameplay);
    Check(GameHost.Language.Name == (ru ? "ru" : "en"), "language selected");
    Click(433, 204);
    KeyTap(PhysicalKey.D);
    Click(702, 204);
    KeyTap(PhysicalKey.F);
    KeyTap(PhysicalKey.F10);
    Click(568, 380);
    Check(GameHost.Controls.BackgroundDim == 50, "setup background dim");
    CheckSlider(380);
    Click(568, 463);
    Settle(280);
    Check(GameHost.Controls.FrameLimit == 120, "setup FPS limit");
    Capture("setup-controls");
    Click(568, 575);
    Page(InitialSetup.Page.Beatmaps);
    Click(847, 214);
    Settle(300);
    Check(dialogs.FolderRequests == 1 && dialogs.LastTitle.Contains("osu!lazer") && SongLibrary.Revision == 0,
        "cancel the system lazer picker without activating a library");
    KeyTap(PhysicalKey.Escape);
    Page(InitialSetup.Page.Gameplay);
    KeyTap(PhysicalKey.Enter);
    Page(InitialSetup.Page.Beatmaps);
    if (kind == MapSource.Local)
    {
        dialogs.Folder = Directory.CreateDirectory(Path.Join(root, "empty")).FullName;
        Click(568, 440);
        Settle(300);
        KeyTap(PhysicalKey.Enter);
        Until(() => GameBase.ActiveNotification != null, "reject empty custom folder");
        Check(InitialSetup.Required && SongLibrary.Revision == 0, "invalid folder cannot complete setup");
        Settle(700);
        Capture("setup-invalid");
        KeyTap(PhysicalKey.Enter);
        Until(() => GameBase.ActiveNotification == null, "dismiss empty directory notice");
        Settle(400);
        Click(288, 214);
    }
    else
    {
        dialogs.Folder = folder;
        Click(kind == MapSource.Stable ? 568 : 847, 214);
        Settle(320);
        Check(dialogs.FolderRequests == 2 && dialogs.LastTitle.Contains(kind == MapSource.Stable ? "Songs" : "client.realm"),
            "request native source picker");
    }
    Settle(250);
    Capture("setup-" + kind);
    window.Width = 800;
    window.Height = 600;
    Settle(450);
    Capture("setup-narrow");
    window.Width = 1136;
    window.Height = 640;
    Settle(320);
    KeyTap(PhysicalKey.Enter);
    Page(InitialSetup.Page.Audio);
    Check(SongLibrary.Active == kind && SongLibrary.Songs.Count > 0 &&
          (kind != MapSource.Stable || SongLibrary.Songs.Count == LibraryFixture.SongCount), "setup published library");
    CheckSlider(221);
    CheckSlider(312);
    CheckSlider(404);
    Click(568, 221);
    KeyTap(PhysicalKey.Enter);
    Until(() => Director.CurrentMode is osum.GameModes.MainMenu.MainMenu && !Director.IsTransitioning, "finish setup");
    Check(!InitialSetup.Required, "do not re-open completed setup");
    using var config = new pConfigManager(Path.Join(root, "osum.cfg"));
    var restored = new DesktopSettings(config);
    Check(config.GetOptional("SetupComplete", false) && config.GetOptional("language", "") == (ru ? "ru" : "en") &&
        config.GetOptional("Path" + kind, "") == folder && config.GetOptional("MapSource", -1) == (int)kind &&
        restored[PlayAction.Hit1] == PhysicalKey.D && restored[PlayAction.Hit2] == PhysicalKey.F && !restored.MouseButtons &&
        restored.MasterVolume == 50 && restored.BackgroundDim == 50 && restored.FrameLimit == 120, "setup persists");
    Settle(5400);
    Check(GameBase.ActiveNotification == null, "no tutorial prompt");
    Click(568, 285);
    Settle(2300);
    Capture("first-menu");
    if (kind != MapSource.Local) return;
    KeyTap(PhysicalKey.O, RawInputModifiers.Control);
    AtSettingsSection(2);
    Capture("sources-local");
    int requests = dialogs.FolderRequests;
    dialogs.Folder = null;
    Click(568, 363);
    Settle(300);
    Check(dialogs.FolderRequests == requests + 1 && SongLibrary.ActivePath == folder, "keep current source on cancel");
    dialogs.Folder = stable;
    Click(568, 219);
    Until(() => SongLibrary.Active == MapSource.Stable && !SongLibrary.Busy, "switch source in Options");
    Settle(360);
    Capture("sources-stable");
    Check(SongLibrary.ActivePath == stable && SongLibrary.Songs.Count == LibraryFixture.SongCount,
        "the system folder picker supplied the new library");
    Click(568, 543);
    Until(() => SongLibrary.Active == MapSource.Local && !SongLibrary.Busy, "restore default library");
    Check(SongLibrary.ActivePath == folder && SongLibrary.PathFor(MapSource.Stable) == stable,
        "saved roots are independent");
    ExitSettings();
    Until(() => Director.CurrentOsuMode == OsuMode.MainMenu && !Director.IsTransitioning,
        "leave sources after setup");
}

void MenuFlow()
{
    Settle(5300);
    Capture("logo");
    Click(568, 285);
    Settle(2300);
    Capture("menu-open");
    foreach (var (name, x, y) in new[] { ("account", 670, 100), ("multiplayer", 660, 404) })
    {
        Click(x, y);
        Until(() => GameBase.ActiveNotification != null, name + " notice");
        Settle(820);
        Capture(name);
        KeyTap(PhysicalKey.Enter);
        Until(() => GameBase.ActiveNotification == null && !Director.IsTransitioning, "dismiss " + name);
        Check(Director.CurrentOsuMode == OsuMode.MainMenu, name + " stays in menu");
        Settle(380);
    }
    Click(590, 530);
    AtSettingsSection(0);
    Capture("options");
    Click(747, 306);
    AtSettingsSection(4);
    Capture("audio");
    ExitSettings();
    Until(() => Director.CurrentOsuMode == OsuMode.MainMenu && !Director.IsTransitioning, "back to menu");
    Settle(2000);
    Click(565, 280);
    Settle(2300);
    var menu = Director.CurrentMode;
    KeyTap(PhysicalKey.Escape);
    Until(() => Director.CurrentMode != menu && !Director.IsTransitioning, "Escape returns to the logo");
    Check(Director.CurrentOsuMode == OsuMode.MainMenu, "still on main menu");
    window.WindowState = WindowState.Maximized;
    KeyTap(PhysicalKey.Enter, RawInputModifiers.Alt);
    Check(window.WindowState == WindowState.FullScreen, "Alt+Enter enters fullscreen");
    KeyTap(PhysicalKey.F11);
    Check(window.WindowState == WindowState.Maximized, "F11 restores maximized window");
    window.WindowState = WindowState.Normal;
    KeyTap(PhysicalKey.Enter);
    Until(() => Picker() != null && !Director.IsTransitioning, "resize while browsing");
    var surface = window.GetVisualDescendants().OfType<GameView>().Single();
    foreach (var size in new[] { new Size(800, 600), new Size(1536, 648), new Size(960, 600) })
    {
        window.Width = size.Width;
        window.Height = size.Height;
        Settle(250);
        var centre = surface.ToGame(surface.Target.Center);
        Check(Math.Abs(centre.X - GameBase.NativeSize.Width / 2f) < .1 &&
              Math.Abs(centre.Y - GameBase.NativeSize.Height / 2f) < .1, "input transform on resize");
        Check(Math.Abs(surface.Target.Height - size.Height) < 1, "no horizontal bars at native ratio");
        if (size.Width < 1000)
            Check(Math.Abs(surface.Target.Width - size.Width) < 1, "original 4:3 and 16:10 layouts fill the window");
        var original = GameBase.GamefieldOffsetVector1;
        DifficultyManager.Standard = new(9.5f, 6, 4, 5);
        CheckPlayfield();
        DifficultyManager.Standard = null;
        Check(GameBase.GamefieldOffsetVector1 == original && GameBase.PlayfieldScale == 1, "restore stream geometry");
        Capture($"size-{size.Width}");
    }
}
