using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using Osuld;
using Osuld.Library;
using osum;
using osum.GameModes.Play;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects.Osu;
using osum.GameplayElements.Scoring;
using osum.Graphics;
using osum.Graphics.Renderers;
using osum.Helpers;
using Realms;
using SkiaSharp;

// Explicit, local-only integration test. Compare the picker's metadata and
// playable objects against the independent values already stored by lazer.
// Never play a track, write scores, or print filenames and song metadata.
internal static class LazerCheck
{
    internal static async Task Run(string root, int step, bool renderSliders, bool checkMods)
    {
        var cache = Directory.CreateTempSubdirectory("osuld-verify-");
        try
        {
            string database = Path.Join(root, "client.realm");
            var before = File.GetLastWriteTimeUtc(database);
            var expected = ReadDifficulties(database);
            var entries = await MapIndex.ScanAsync(MapSource.Lazer, root, cache.FullName);
            if (expected.Count == 0) throw new InvalidDataException("No osu!standard charts in this installation.");
            Console.WriteLine($"{MapSet.Group(entries).Count()} tracks, {entries.Count} indexed, {expected.Count} in lazer.");

            _ = new Assets();
            GameBase.NativeSize = new System.Drawing.Size(1136, 640);
            GameBase.SpriteResolution = 1136;
            GameBase.SpriteSheetResolution = 1920;
            GameBase.SpriteToBaseRatio = 2f / 3;
            GameBase.SpriteToNativeRatio = 1;
            GameBase.BaseSizeFixedWidth.Y = 640f * 640 / 1136;
            GameBase.BaseToNativeRatio = 1136f / 640;
            GameBase.InputToFixedWidthAlign = 960f / 1136;
            GameBase.BaseToNativeRatioAligned = GameBase.BaseToNativeRatio * GameBase.InputToFixedWidthAlign;
            GameBase.BaseSize = new Vector2(1136, 640) / GameBase.BaseToNativeRatioAligned;
            GameBase.IsHandheld = false;
            TextureManager.Initialize();
            Player.Autoplay = true;
            Player.Difficulty = Difficulty.Normal;
            using var bitmap = new SKBitmap(1136, 640);
            using var canvas = new SKCanvas(bitmap);
            GL.Canvas = canvas;
            var clock = new MockTrack();
            Clock.AudioTimeSource = clock;
            clock.Play();

            int passed = 0, matched = 0, rendered = 0;
            var mods = checkMods ? PlayMods.HR | PlayMods.DT | PlayMods.HD | PlayMods.FL | PlayMods.AT | PlayMods.V2 : PlayMods.None;
            int mapStep = (int)Math.Round(step * mods.Rate());
            if (checkMods) Console.WriteLine($"Testing {mods.Codes()} at {mods.Rate():F2}x.");
            using var light = checkMods ? new Flashlight() : null;
            long objects = 0, sliders = 0, steps = 0;
            long ticks = 0, repeats = 0, heads = 0;
            long centreSamples = 0;
            foreach (var entry in entries)
            {
                try
                {
                    if (!expected.TryGetValue(entry.Id, out var saved))
                        throw new InvalidDataException("Missing difficulty in Realm.");
                    using var beatmap = new Beatmap(entry) { Mods = mods };
                    beatmap.PreparedChart = beatmap.ReadChart();
                    var stats = ChartStatistics.From(beatmap.PreparedChart);
                    using var manager = new HitObjectManager(beatmap) { sliderTrackRenderer = new SliderTrackRenderer() };
                    manager.LoadFile();
                    GameBase.LayoutPlayfield();
                    manager.SetActiveStream();
                    var picker = new StandardDifficulty((float)entry.ApproachRate, (float)entry.OverallDifficulty,
                        (float)entry.CircleSize, (float)entry.DrainRate);
                    if (picker != saved.Profile || DifficultyManager.Standard != mods.Apply(saved.Profile))
                        throw new InvalidDataException($"AR/OD/CS/HP mismatch. Picker {picker}, game {DifficultyManager.Standard}, lazer {saved.Profile}.");
                    if (entry.SliderMultiplier != saved.Multiplier || entry.SliderTickRate != saved.TickRate ||
                        beatmap.DifficultySliderMultiplier != saved.Multiplier || beatmap.DifficultySliderTickRate != saved.TickRate)
                        throw new InvalidDataException($"Slider settings mismatch. Picker {entry.SliderMultiplier}/{entry.SliderTickRate}, lazer {saved.Multiplier}/{saved.TickRate}.");
                    if (entry.StarRating != saved.Stars)
                        throw new InvalidDataException("Star rating mismatch.");
                    matched++;
                    var notes = manager.ActiveStreamObjects;
                    if (notes.Count != saved.Count)
                        throw new InvalidDataException($"Expected {saved.Count} objects, got {notes.Count}.");

                    int judged = 0, missed = 0;
                    var score = new Score { Mods = mods };
                    var v2 = checkMods ? new ScoreV2(notes) : null;
                    int chartTicks = 0, chartRepeats = 0, chartHeads = 0, imperfect = 0;
                    manager.OnScoreChanged += (value, obj) =>
                    {
                        if ((value & ScoreChange.Hit300) != 0) score.count300++;
                        v2?.Judge(score, value);
                        if (obj is Slider)
                        {
                            if (value == ScoreChange.SliderTick) chartTicks++;
                            if (value == ScoreChange.SliderRepeat) chartRepeats++;
                            if (value == ScoreChange.SliderEnd) chartHeads++;
                            if (value == ScoreChange.MissMinor || (value & (ScoreChange.Hit50 | ScoreChange.Hit100)) != 0) imperfect++;
                        }
                        if ((value & ScoreChange.HitValuesOnly) == 0) return;
                        judged++;
                        if ((value & ScoreChange.Miss) != 0) missed++;
                    };
                    int start = notes[0].StartTime - 2000;
                    int end = notes.Max(note => note.EndTime) + Math.Max(600, mapStep);
                    int sample = 1;
                    for (int time = start; time <= end; time += mapStep)
                    {
                        clock.Position = time / 1000d;
                        Clock.UpdateCustom(step / 1000d);
                        manager.Update();
                        steps++;
                        if (sample >= 6 || (time - start) * 6 < (end - start) * sample) continue;
                        canvas.Clear(SKColors.Transparent);
                        manager.Draw();
                        light?.Update(judged, manager.ActiveObject is Slider, step);
                        light?.Draw(manager.CursorAt(time));
                        sample++;
                        rendered++;
                    }
                    if (!manager.AllNotesHit || judged != notes.Count || missed != 0)
                        throw new InvalidDataException($"{judged}/{notes.Count} judgements, {missed} misses.");
                    if (checkMods && (score.count300 != judged || score.comboBonusScore + score.accuracyBonusScore != 1000000))
                        throw new InvalidDataException($"ScoreV2 perfect run: {score.count300}/{judged} great, {score.comboBonusScore + score.accuracyBonusScore} points.");
                    var paths = notes.OfType<Slider>().ToList();
                    int expectedTicks = paths.Sum(s => s.TickCount);
                    int expectedRepeats = paths.Sum(s => s.RepeatCount - 1);
                    if (stats.Sliders != paths.Count || stats.Spinners != notes.Count(n => n is Spinner) ||
                        stats.MaxCombo != notes.Count + paths.Count + expectedTicks + expectedRepeats)
                        throw new InvalidDataException("Song Info object counts or maximum combo differ from gameplay.");
                    if (imperfect != 0 || chartHeads != paths.Count || chartTicks != expectedTicks || chartRepeats != expectedRepeats)
                        throw new InvalidDataException($"Sliders: {imperfect} partial, {chartHeads}/{paths.Count} heads, " +
                            $"{chartTicks}/{expectedTicks} ticks, {chartRepeats}/{expectedRepeats} repeats.");
                    if (renderSliders)
                        foreach (var slider in paths)
                            centreSamples += CheckTrack(slider, manager.sliderTrackRenderer, canvas, bitmap);
                    heads += chartHeads;
                    ticks += chartTicks;
                    repeats += chartRepeats;
                    objects += judged;
                    sliders += paths.Count;
                    passed++;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"{entry.Id[..12]}: {ex.GetType().Name}" +
                        (ex is InvalidDataException ? $" ({ex.Message})" : ""));
                }
            }

            Console.WriteLine($"Matched AR, CS, OD, HP, slider multiplier, tick rate and stars {matched}/{expected.Count}. Completed {passed}/{expected.Count} charts.");
            Console.WriteLine($"{objects} objects, {sliders} sliders, {steps} simulated frames at {step} ms, {rendered} rendered.");
            Console.WriteLine($"Verified {heads} heads, {ticks} slider ticks and {repeats} repeats.");
            if (renderSliders)
                Console.WriteLine($"Rendered {sliders} complete slider bodies, checked {centreSamples} visible centreline samples.");
            if (before != File.GetLastWriteTimeUtc(database))
                throw new IOException("The lazer database changed during this run. Close lazer and run the test again.");
            if (passed != expected.Count || passed != entries.Count)
                throw new InvalidDataException("Some difficulties are missing or failed verification.");
        }
        finally
        {
            GL.Canvas = null;
            cache.Delete(true);
        }
    }

    // Sample complete paths in isolation. During regular play other notes,
    // the follow ball and judgement sprites can hide a hole or a seam.
    private static int CheckTrack(Slider slider, SliderTrackRenderer renderer, SKCanvas canvas, SKBitmap bitmap)
    {
        var path = slider.drawableSegments;
        var bounds = new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height);
        float radius = DifficultyManager.HitObjectRadiusGamefield;
        using var texture = new TextureGl(bitmap.Width, bitmap.Height);
        renderer.Draw(texture, path, path.Count - 1, path[^1].p2, bounds, radius, slider.ColourIndex);
        canvas.Clear(SKColors.Transparent);
        texture.Draw(Vector2.Zero, Vector2.Zero, Color4.White, Vector2.One, 0, new Box2(0, 0, bitmap.Width, bitmap.Height));
        int samples = 0;
        Check(path[0].p1);
        foreach (var line in path)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(line.rho / (radius * .25f)));
            for (int i = 1; i < steps; i++)
                Check(Vector2.Lerp(line.p1, line.p2, (float)i / steps));
            Check(line.p2);
        }
        return samples;

        void Check(Vector2 p)
        {
            var pixel = (p + GameBase.GamefieldOffsetVector1) * GameBase.PlayfieldToNativeRatio;
            if (!float.IsFinite(pixel.X) || !float.IsFinite(pixel.Y))
                throw new InvalidDataException($"Non-finite path at {slider.StartTime} ms.");
            if (pixel.X < 0 || pixel.Y < 0 || pixel.X >= bitmap.Width || pixel.Y >= bitmap.Height) return;
            var colour = bitmap.GetPixel((int)pixel.X, (int)pixel.Y);
            // All four original skin rows have a translucent centre (200).
            // Holes lower its alpha, internal borders and overdraw raise it.
            if (colour.Alpha is < 190 or > 210)
                throw new InvalidDataException($"Slider at {slider.StartTime} ms, centreline {p} has alpha {colour.Alpha}.");
            samples++;
        }
    }

    private sealed record SavedChart(StandardDifficulty Profile, double Multiplier, double TickRate, int Count, double? Stars);

    private static Dictionary<string, SavedChart> ReadDifficulties(string database)
    {
        var results = new Dictionary<string, SavedChart>(StringComparer.OrdinalIgnoreCase);
        using var realm = Realm.GetInstance(new RealmConfiguration(database) { IsReadOnly = true, IsDynamic = true });
        foreach (IRealmObjectBase set in realm.DynamicApi.All("BeatmapSet"))
        {
            if (set.DynamicApi.Get<bool>("DeletePending")) continue;
            foreach (var chart in set.DynamicApi.GetList<IRealmObjectBase>("Beatmaps"))
            {
                var ruleset = chart.DynamicApi.Get<IRealmObjectBase>("Ruleset");
                if (ruleset.DynamicApi.Get<string>("ShortName") != "osu") continue;
                var difficulty = chart.DynamicApi.Get<IRealmObjectBase>("Difficulty");
                double stars = chart.DynamicApi.Get<double>("StarRating");
                var profile = new StandardDifficulty(difficulty.DynamicApi.Get<float>("ApproachRate"),
                    difficulty.DynamicApi.Get<float>("OverallDifficulty"), difficulty.DynamicApi.Get<float>("CircleSize"),
                    difficulty.DynamicApi.Get<float>("DrainRate"));
                results[chart.DynamicApi.Get<string>("Hash")] = new SavedChart(profile,
                    difficulty.DynamicApi.Get<double>("SliderMultiplier"), difficulty.DynamicApi.Get<double>("SliderTickRate"),
                    chart.DynamicApi.Get<int>("TotalObjectCount"), double.IsFinite(stars) && stars >= 0 ? stars : null);
            }
        }
        return results;
    }
}
