using System.Globalization;
using Osuld;
using Osuld.Library;
using osum;
using osum.Audio;
using osum.GameModes.Play;
using osum.GameModes.Play.Components;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects.Osu;
using osum.Graphics;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.Input;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;

if (args.Contains("--verify-lazer"))
{
    bool checkMods = args.Contains("--mod-check");
    if (checkMods) args = args.Where(s => s != "--mod-check").ToArray();
    bool renderSliders = args[^1] == "--render-sliders";
    if (renderSliders) args = args[..^1];
    int step = 16;
    if (args is not ["--verify-lazer", var folder, ..] || !File.Exists(Path.Join(folder, "client.realm")) ||
        args.Length != 2 && (args.Length != 4 || args[2] != "--step-ms" || !int.TryParse(args[3], out step) || step is < 1 or > 1000))
        throw new ArgumentException("Usage: --verify-lazer <folder containing client.realm and files> [--step-ms 1..1000] [--mod-check] [--render-sliders]");
    await LazerCheck.Run(Path.GetFullPath(folder), step, renderSliders, checkMods);
    return;
}

if (args.Contains("--benchmark"))
{
    await Benchmark.Run();
    return;
}

static void Check(bool success, string name)
{
    if (!success) throw new Exception(name);
}

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");

foreach (int hz in new[] { 30, 59, 60, 120, 144, 240 })
{
    var meter = new FrameMeter();
    long second = System.Diagnostics.Stopwatch.Frequency;
    for (int i = 0; i <= hz * 2; i++) meter.Present(i * second / hz);
    Check(Math.Abs(meter.Rate - hz) < .001, $"presentation rate at {hz} Hz");
    meter.Present(10 * second);
    Check(meter.Rate == 0, "discard samples after a long presentation gap");
    for (int i = 1; i <= 30; i++) meter.Present(10 * second + i * second / 60);
    Check(Math.Abs(meter.Rate - 60) < .001, "counter recovers at a different rate");
}

foreach (int hz in new[] { 10, 30, 60, 120, 144, 240 })
{
    float position = 0, speed = -15, overscroll = 100;
    for (int frame = 0; frame < hz / 2; frame++)
    {
        ScrollMotion.Advance(ref position, ref speed, position, 60f / hz);
        overscroll = ScrollMotion.Approach(overscroll, 0, 60f / hz);
        Check(speed <= 0 && overscroll >= 0, $"scroll direction at {hz} Hz");
    }
    Check(Math.Abs(position + 50) < .05f && Math.Abs(overscroll - .12379f) < .01f,
        $"consistent drag distance and spring return at {hz} Hz");
}

foreach (var (ar, expected) in new (float, int)[]
         { (0, 1800), (2.5f, 1500), (5, 1200), (9, 600), (9.5f, 525), (10, 450) })
{
    var profile = new StandardDifficulty(ar, 5, 5, 5);
    Check(profile.Preempt == expected && profile.FadeIn == 400, $"AR {ar}");
}

const string mapText = """
    osu file format v14

    [General]
    AudioFilename: silence.ogg
    Mode: 0

    [Metadata]
    Title: Test
    Version: Test

    [Difficulty]
    ApproachRate:9.5
    OverallDifficulty:7.5
    CircleSize:4.5
    HPDrainRate:5.5
    SliderMultiplier:1.4
    SliderTickRate:2

    [TimingPoints]
    0,500,4,1,0,85,1,0
    500,-50,4,2,0,60,0,0
    2000,400,4,1,0,85,1,0
    3000,NaN,4,2,0,60,0,0

    [HitObjects]
    256,192,0,1,0,0:0:0:0:
    100,200,500,6,0,L|380:200,2,280,2|8,1:2|2:1,0:0:0:0:
    100,200,2000,2,0,P|170:150|240:200,1,140
    100,200,3000,2,0,B|170:150|240:200,1,140
    256,192,4000,8,0,5000
    """;

static StandardBeatmap Read(string text) => StandardBeatmap.Read(new StringReader(text));
var map = Read(mapText);
Check(ChartStatistics.From(map) is { Duration: 5000, MinBpm: 120, MaxBpm: 150,
    Circles: 1, Sliders: 3, Spinners: 1, MaxCombo: 12 }, "song info counts slider repeats and ticks and excludes SV from BPM");
var single = Read(mapText[..mapText.IndexOf("[HitObjects]", StringComparison.Ordinal)] +
    "[HitObjects]\n256,192,2100,1,0");
Check(ChartStatistics.From(single) is { Duration: 0, MinBpm: 150, MaxBpm: 150, MaxCombo: 1 },
    "ignore tempo changes before the first note");
Check(Read(mapText.Replace("0,500,4", "0,0.1,4")).Timing[0].beatLength == 6, "Minimum red beat length");
Check(map.Difficulty is { ApproachRate: 9.5f, OverallDifficulty: 7.5f, DrainRate: 5.5f, CircleSize: 4.5f }, "Decimal settings");
Check(map.Difficulty is { Great: 35, Ok: 80, Meh: 125 }, "OD hit windows");
Check(Read(mapText.Replace("ApproachRate:9.5", "")).Difficulty.Preempt == 825, "Fallback to OD");
Check(map.Notes[1].Slider is { Velocity: 560, TickDistance: 140, Spans: 2 } && map.Notes[1].EndTime == 1500, "Inherited SV");
Check(map.Notes[1].Slider.Sounds.Count == 3 && map.Notes[1].Slider.Samples.Count == 3, "Missing slider edges");
Check(map.Notes[2].Slider is { Velocity: 350, TickDistance: 70 }, "Timing point resets SV");
Check(double.IsPositiveInfinity(map.Notes[3].Slider.TickDistance), "Disabled ticks");
// A large but valid segmented curve must survive next to individual records
// that the osu! legacy decoder ignores for out-of-range declared lengths.
string manyPoints = string.Concat(Enumerable.Repeat("|117:150|120:200|120:200|118:150|100:200|100:200", 2400));
var large = Read(mapText + "\n100,200,6000,2,0,B" + manyPoints + ",1,12500\n" +
                    "100,200,7200,2,0,L|170:150,1,700000000000\n" +
                    "256,192,8000,1,0");
Check(large.Notes.Count == 7 && large.Notes[5].Slider.Points.Count == 14400 &&
    large.Notes[^1].Time == 8000, "Large path with invalid sibling");
var legacy = Read(mapText.Replace("format v14", "format v4"));
Check(legacy.Notes[0].Time == 24 && legacy.Timing[0].offset == 24 && legacy.Notes[1].Slider.TickDistance == 70,
    "Pre-v5 offset and pre-v8 tick spacing");

var track = new MockTrack();
var clock = new BeatmapClock(track, 500);
clock.Play();
clock.Advance(0.25);
clock.Pause();
clock.Advance(1);
Check(clock.CurrentTime == -0.25 && !track.IsElapsing, "Lead-in pause");
clock.Play();
clock.Advance(0.25);
Check(track.IsElapsing && clock.CurrentTime == 0, "Lead-in start");
track.Position = 1.5;
clock.Advance(1.5);
clock.Pause();
clock.Advance(1);
Check(clock.CurrentTime == 1.5 && !track.IsElapsing, "Playback pause");
clock.Play();
track.Stop();
clock.Advance(0.25);
Check(clock.IsElapsing && clock.CurrentTime == 1.75, "Final judgement past EOF");

// Exercise the actual index -> Beatmap -> hit object -> approach animation path.
string dir = Directory.CreateTempSubdirectory("osuld-gameplay-").FullName;
try
{
    string configPath = Path.Join(dir, "osum.cfg");
    File.WriteAllText(configPath, "MapSource = 2\n# custom profile\nnot a setting\nEasyMode = \noffset = invalid\nPathLazer = A=B\n");
    File.SetLastWriteTimeUtc(configPath, DateTime.UnixEpoch);
    using (var config = new pConfigManager(configPath))
    {
        Check(config.GetValue("PathLazer", "") == "A=B", "keep reading after comments and malformed lines");
        Check(config.GetValue("EasyMode", false) == false && config.GetValue("offset", 0) == 0, "safe defaults");
        config.SetValue("MapSource", 2);
        config.GetValue<string>("username", null);
        config.SaveConfig();
        Check(File.GetLastWriteTimeUtc(configPath) == DateTime.UnixEpoch, "unchanged profile is not rewritten");
        config.SetValue("offset", -23);
        config.SaveConfig();
    }
    using (var saved = new pConfigManager(configPath))
        Check(saved.GetValue("offset", 0) == -23 && saved.GetValue("PathLazer", "") == "A=B" &&
            !Directory.EnumerateFiles(dir, "*.tmp").Any(), "save changed profile atomically");

    File.WriteAllText(Path.Join(dir, "test.osu"), mapText);
    File.WriteAllBytes(Path.Join(dir, "silence.ogg"), [0]); // No decoder or audio device needed.
    var entry = (await MapIndex.ScanAsync(MapSource.Local, dir, Path.Join(dir, "cache"))).Single();
    _ = new Assets();
    GameBase.SpriteResolution = GameBase.SpriteSheetResolution = 960;
    GameBase.SpriteToBaseRatio = 2f / 3;
    TextureManager.Initialize();
    ModTests.Run(entry);
    using var beatmap = new Beatmap(entry);
    using var manager = new HitObjectManager(beatmap);
    Player.Difficulty = Difficulty.Normal;
    beatmap.PreparedChart = await Task.Run(beatmap.ReadChart);
    string chartPath = Path.Join(dir, "test.osu");
    File.Move(chartPath, chartPath + ".hidden");
    manager.LoadFile();
    Check(beatmap.PreparedChart == null, "consume prepared chart without rereading the file");
    File.Move(chartPath + ".hidden", chartPath);
    manager.SetActiveStream();
    Check(manager.IsLowestStream && manager.IsHighestStream, "Fixed difficulty");
    Check(entry.ApproachRate == map.Difficulty.ApproachRate && manager.AudioLeadIn == 525, "Picker AR and lead-in");
    var objects = manager.ActiveStreamObjects;
    Check(objects.Count == 5 && objects[4] is Spinner { EndTime: 5000 }, "Object count and spinner");
    Check(objects[1] is Slider { EndTime: 1500 } and not HoldCircle, "Repeating slider");
    var repeating = (Slider)objects[1];
    Check(repeating.snakingBegin == -25 && repeating.snakingEnd == 150,
        "standard slider reveals over the first third of approach time");
    var circle = (HitCircle)objects[0];
    var approach = circle.SpriteApproachCircle.Transformations.Single(t => t.Type == TransformationType.Scale);
    Check(approach.StartTime == -525 && approach.EndTime == 0, "Approach animation");
    Check(Math.Abs(DifficultyManager.HitObjectRadiusSolidGamefieldHittable - map.Difficulty.Radius) < 0.001, "Hit radius");
    manager.sliderTrackRenderer = new osum.Graphics.Renderers.SliderTrackRenderer();
    GameBase.NativeSize = new System.Drawing.Size(640, 480);
    GameBase.BaseSizeFixedWidth.Y = 480;
    GameBase.SpriteToNativeRatio = 2f / 3;
    GameBase.BaseToNativeRatio = GameBase.BaseToNativeRatioAligned = 1;
    using var bitmap = new SKBitmap(640, 480);
    using var canvas = new SKCanvas(bitmap);
    GL.Canvas = canvas;
    TrackTests.Run(bitmap, canvas);
    if (args.Contains("--gpu")) MacTrackTests.Run(bitmap);
    Player.Autoplay = true;
    track.Play();
    Clock.AudioTimeSource = track;
    int judged = 0;
    manager.OnScoreChanged += (change, _) =>
    {
        if ((change & ScoreChange.HitValuesOnly) != 0) judged++;
    };
    for (int ms = -525; ms <= 5300; ms += 5)
    {
        track.Position = ms / 1000d;
        Clock.UpdateCustom(0.005);
        manager.Update();
        if (ms is -100 or 50 or 750 or 1250 or 2200 or 3200 or 4500)
        {
            canvas.Clear(SKColors.Transparent);
            manager.Draw();
            if (ms == -100) Check(bitmap.GetPixel(256, 192).Alpha > 0, "Rendered hit circle");
            if (ms == 50)
                Check(Math.Abs(repeating.SnakingEndPosition.X - 220) < .1 &&
                      bitmap.GetPixel(160, 200).Alpha > 0 && bitmap.GetPixel(340, 200).Alpha == 0,
                      "only the revealed portion of the path is visible on approach");
            if (ms == 750) Check(bitmap.GetPixel(300, 200).Alpha > 0 && bitmap.GetPixel(130, 200).Alpha > 0,
                "the full path remains until the final span");
            if (ms == 1250)
                Check(Math.Abs(repeating.TrackingPosition.X - 240) < .1 && bitmap.GetPixel(140, 200).Alpha > 0
                    && bitmap.GetPixel(370, 200).Alpha == 0, "return consumes the track from the tail");
            if (ms is 2200 or 3200)
            {
                var active = ms == 2200 ? (Slider)objects[2] : (Slider)objects[3];
                canvas.Clear(SKColors.Transparent);
                active.spriteSliderBody.Draw();
                Check(bitmap.GetPixel(100, 200).Alpha == 0 &&
                      bitmap.GetPixel((int)active.TrackingPosition.X, (int)active.TrackingPosition.Y).Alpha > 0,
                      "forward path starts at the ball on curved sliders");
            }
        }
    }
    Check(manager.AllNotesHit && judged == objects.Count, "Autoplay completes every object");
    // The same one-second spinner must grant the same bonus when the game
    // renders more often, including multiple updates per audio millisecond.
    var bonuses = new List<int>();
    foreach (int hz in new[] { 60, 120, 144, 240, 1000, 1440, 30, 1 })
    {
        using var chart = new Beatmap(entry);
        using var run = new HitObjectManager(chart);
        run.LoadFile();
        run.SetActiveStream();
        int bonus = 0, spins = 0;
        run.OnScoreChanged += (value, obj) =>
        {
            if (value == ScoreChange.SpinnerBonus) bonus += (int)obj.HpMultiplier;
            if (value == ScoreChange.SpinnerSpinPoints) spins++;
        };
        for (int i = -1; i <= hz; i++)
        {
            track.Position = 4 + (double)i / hz;
            Clock.UpdateCustom(1d / hz);
            run.Update();
        }
        bonuses.Add(bonus);
        Check(spins == 15, $"spinner rotation points at {hz} Hz: {spins}");
    }
    Check(bonuses.All(value => value == 90), "spinner bonus by FPS: " + string.Join(", ", bonuses));
    var hudSamples = new List<(int Score, string Accuracy, int Combo)>();
    foreach (int hz in new[] { 60, 120, 144, 240, 1000 })
    {
        using var display = new ScoreDisplay();
        using var counter = new ComboCounter { displayCombo = 100 };
        display.SetAccuracy(98.5f);
        display.SetScore(100000);
        counter.SetCombo(0);
        for (int i = 0; i < hz / 4; i++)
        {
            Clock.UpdateCustom(1d / hz);
            display.Update();
            counter.Update();
        }
        hudSamples.Add((display.s_Score.LastInt, new string(display.s_Accuracy.TextArray), counter.displayCombo));
    }
    Check(hudSamples[0].Combo == 85 && hudSamples[0].Score is > 90000 and < 99000 &&
        hudSamples.Distinct().Count() == 1, "HUD after 250 ms: " + string.Join(", ", hudSamples));
    // The test spinner runs from 4 to 5 seconds. Frames crossing either
    // boundary may only contribute time inside that interval.
    foreach (bool sampleDuringSpin in new[] { false, true })
    {
        using var chart = new Beatmap(entry);
        using var skipped = new HitObjectManager(chart);
        skipped.LoadFile();
        skipped.SetActiveStream();
        var spinner = (Spinner)skipped.ActiveStreamObjects[4];
        ScoreChange result = ScoreChange.Ignore;
        skipped.OnScoreChanged += (value, obj) =>
        {
            if (obj == spinner && (value & ScoreChange.HitValuesOnly) != 0)
                result = value & ~ScoreChange.ComboAddition;
        };
        void AdvanceTo(int ms)
        {
            track.Position = ms / 1000d;
            Clock.UpdateCustom(.016);
            skipped.Update();
        }
        AdvanceTo(3900);
        if (sampleDuringSpin)
        {
            AdvanceTo(4600);
            Check(Math.Abs(spinner.currentRotationCount - 18 * Spinner.sensitivity_modifier / Math.Tau) < .001,
                "Autoplay must exclude time before spinner start");
        }
        AdvanceTo(5300);
        Check(result == ScoreChange.Hit300 &&
              Math.Abs(spinner.currentRotationCount - 30 * Spinner.sensitivity_modifier / Math.Tau) < .001,
              "Autoplay integrates the whole spinner exactly once, even across a skipped frame");
    }
    // Retired judgement markers must remain visible, without keeping a
    // rectangle and its input handlers alive for every hit in a long song.
    using (var hud = new osum.GameModes.Play.Components.ProgressDisplay())
    {
        for (int i = 1; i <= 800; i++)
        {
            Clock.UpdateCustom(0.04);
            hud.SetProgress(i / 1000f, i % 2 == 0 ? ScoreChange.Hit100 : ScoreChange.Hit300);
            hud.Update();
        }
        Clock.UpdateCustom(1.1);
        hud.Update();
        Check(hud.Sprites.Count == 2, "Bounded judgement history");
        canvas.Clear(SKColors.Transparent);
        hud.Draw();
        var retired = bitmap.GetPixel(75, 478);
        Check(retired.Red > 0 || retired.Green > 0, "Retired judgement stays visible");
    }
    GL.Canvas = null;

    // Check an actual hit near the edge of the OD window and the CS hitbox.
    Player.Autoplay = false;
    using var manual = new HitObjectManager(beatmap);
    manual.LoadFile();
    manual.SetActiveStream();
    track.Position = 0.034;
    Clock.UpdateCustom(0.005);
    manual.Update();
    Check(!manual.HandlePressAt(new TrackingPoint(new System.Drawing.PointF(291, 192))), "Outside CS radius");
    Check(manual.HandlePressAt(new TrackingPoint(new System.Drawing.PointF(290, 192))), "Inside CS radius");
    Check(manual.ActiveStreamObjects[0].hitValue == ScoreChange.Hit300, "OD 7.5 gives a 300 at +34 ms");
    SliderJudgementTests.Run(entry, track);
    ModEffectsTests.Run(entry, track, canvas, bitmap);
    SliderPathTests.Run(entry, track);
    var assembly = typeof(Assets).Assembly;
    int bundles = 0;
    foreach (string resource in assembly.GetManifestResourceNames().Where(s => s.EndsWith(".osf2")))
    {
        string file = Path.Join(dir, Path.GetFileName(resource));
        using (var raw = assembly.GetManifestResourceStream(resource))
        using (var target = File.Create(file))
            raw.CopyTo(target);
        using var classic = new Beatmap(file);
        // Reading a child entry must not close the archive shared with the
        // preview, decoder and subsequent visits to Song Info.
        Check(classic.GetFileBytes("thumb-128.jpg") is { Length: > 0 }, "Pack thumbnail");
        Check(classic.GetFileBytes(classic.AudioFilename) is { Length: > 0 }, "Audio after thumbnail");
        using var classicManager = new HitObjectManager(classic);
        classicManager.LoadFile();
        classicManager.SetActiveStream();
        Check(classicManager.ActiveStreamObjects.Count > 0, "Stream difficulty: " + resource);
        Check(classic.GetFileBytes("thumb-128.jpg") is { Length: > 0 }, "Thumbnail after playing");
        bundles++;
    }
    Check(bundles > 0, "Packaged beatmaps");
    Check(DifficultyManager.PreEmpt == 1000 && DifficultyManager.HitWindow300 == 44, "Stream defaults restored");
}
finally
{
    Directory.Delete(dir, true);
}

Console.WriteLine("Gameplay tests passed.");

sealed class MockTrack : BackgroundAudioPlayer
{
    public double Position;
    private bool playing;
    public override double CurrentTime => Position;
    public override bool IsElapsing => playing;
    public override float CurrentPower => 0;
    public override bool Play() => playing = true;
    public override bool Pause() { playing = false; return true; }
    public override bool Stop(bool reset = true) => Pause();
    public override bool Unload() => true;
    public override void Update() { }
    protected override void updateVolume() { }
}
