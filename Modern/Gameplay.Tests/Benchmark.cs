using System.Diagnostics;
using System.Text;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Osuld;
using Osuld.Library;
using osum;
using osum.GameModes.Play;
using osum.GameModes.Play.Components;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.Graphics;
using osum.Helpers;
using SkiaSharp;

internal static class Benchmark
{
    // Reproducible, entirely synthetic dense chart. This measures the game loop
    // and software playback of the recorded frame, not display refresh or audio.
    internal static async Task Run()
    {
        string dir = Directory.CreateTempSubdirectory("osuld-bench-").FullName;
        try
        {
            var data = new StringBuilder("""
                osu file format v14
                [General]
                AudioFilename: silence.ogg
                Mode: 0
                [Metadata]
                Title: Benchmark
                [Difficulty]
                ApproachRate:4
                CircleSize:4
                [TimingPoints]
                0,500,4,1,0,85,1,0
                [HitObjects]

                """);
            const int count = 1500;
            for (int i = 0; i < count; i++)
            {
                int x = 36 + i * 167 % 400;
                int y = 42 + i * 83 % 300;
                data.Append($"{x},{y},{i * 40 + 1500},");
                if (i % 8 == 3)
                    data.AppendLine($"2,0,B|{x + 25}:{y + 60}|{x + 55}:{y},1,80");
                else data.AppendLine(i % 12 == 0 ? "5,0" : "1,0");
            }
            File.WriteAllText(Path.Join(dir, "stress.osu"), data.ToString());
            File.WriteAllBytes(Path.Join(dir, "silence.ogg"), [0]);
            var entry = (await MapIndex.ScanAsync(MapSource.Local, dir, Path.Join(dir, "cache"))).Single();
            _ = new Assets();
            GameBase.NativeSize = new System.Drawing.Size(1920, 1080);
            GameBase.SpriteResolution = 1136;
            GameBase.SpriteSheetResolution = 1920;
            GameBase.BaseSizeFixedWidth.Y = 360;
            GameBase.SpriteToBaseRatio = 2f / 3;
            GameBase.SpriteToNativeRatio = 1920f / 1136;
            GameBase.BaseToNativeRatio = 3;
            GameBase.BaseToNativeRatioAligned = 3 * 960f / 1136;
            GameBase.BaseSize = new Vector2(1920, 1080) / GameBase.BaseToNativeRatioAligned;
            GameBase.GamefieldOffsetVector1 = (GameBase.BaseSize - GameBase.GamefieldBaseSize) / 2;
            TextureManager.Initialize();
            using var beatmap = new Beatmap(entry);
            using var manager = new HitObjectManager(beatmap);
            using var background = new PlayfieldBackground();
            using var bar = new ProgressDisplay();
            using var bitmap = new SKBitmap(1920, 1080);
            using var canvas = new SKCanvas(bitmap);
            var track = new MockTrack();
            track.Play();
            Clock.AudioTimeSource = track;
            Player.Autoplay = true;
            Player.Difficulty = Difficulty.Normal;
            manager.sliderTrackRenderer = new osum.Graphics.Renderers.SliderTrackRenderer();
            background.ChangeColour(Difficulty.Normal);
            var loading = Stopwatch.StartNew();
            manager.LoadFile();
            manager.SetActiveStream();
            loading.Stop();
            Console.WriteLine($"Dense map, {count} objects, 25/s, AR 4. Loaded in {loading.Elapsed.TotalMilliseconds:F2} ms.");
            for (int i = 0; i < 2; i++)
            {
                if (i == 1)
                {
                    // Simulate frequent changes in judgement over a long song.
                    for (int n = 0; n < 800; n++)
                    {
                        track.Position += 0.04;
                        Clock.UpdateCustom(0.04);
                        bar.SetProgress((n + 1) / 1500f, n % 2 == 0 ? ScoreChange.Hit100 : ScoreChange.Hit300);
                        bar.Update();
                        manager.Update();
                    }
                }
                const int warmup = 144, frames = 120;
                var frameTimes = new double[frames];
                double update = 0, record = 0, raster = 0;
                long bytes = 0;
                for (int j = -warmup; j < frames; j++)
                {
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    track.Position += 1d / 60;
                    Clock.UpdateCustom(1d / 60);
                    manager.Update();
                    background.Update();
                    bar.Update();
                    long updated = Stopwatch.GetTimestamp();
                    using var recorder = new SKPictureRecorder();
                    GL.Canvas = recorder.BeginRecording(SKRect.Create(1920, 1080));
                    background.Draw();
                    manager.Draw();
                    bar.Draw();
                    using var frame = recorder.EndRecording();
                    GL.Canvas = null;
                    long recorded = Stopwatch.GetTimestamp();
                    canvas.DrawPicture(frame);
                    long drawn = Stopwatch.GetTimestamp();
                    if (j < 0) continue;
                    update += Stopwatch.GetElapsedTime(start, updated).TotalMilliseconds;
                    record += Stopwatch.GetElapsedTime(updated, recorded).TotalMilliseconds;
                    raster += Stopwatch.GetElapsedTime(recorded, drawn).TotalMilliseconds;
                    frameTimes[j] = Stopwatch.GetElapsedTime(start, drawn).TotalMilliseconds;
                    bytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
                }
                Array.Sort(frameTimes);
                Console.WriteLine($"{(i == 0 ? "Start" : "After 800 changes")}: {1000 / frameTimes.Average():F1} FPS, " +
                    $"p95 {frameTimes[(int)(frames * .95)]:F2} ms, update {update / frames:F3} ms, " +
                    $"record {record / frames:F3} ms, raster {raster / frames:F3} ms, managed {bytes / frames} B/frame.");
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
