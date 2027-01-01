using System.Diagnostics;
using Osuld;
using Osuld.Library;
using osum.GameplayElements.Beatmaps;
using SkiaSharp;

internal static class CinemaTests
{
    internal static void WriteScene(string stable, string movie = null)
    {
        string directory = Path.Join(stable, "Songs");
        void WriteSquare(string name, SKColor colour)
        {
            using var image = new SKBitmap(32, 32);
            image.Erase(colour);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Create(Path.Join(directory, name));
            data.SaveTo(stream);
        }
        WriteSquare("white, square.png", SKColors.White);
        WriteSquare("frame0.png", SKColors.Yellow);
        WriteSquare("frame1.png", SKColors.Blue);
        if (movie != null) File.Copy(movie, Path.Join(directory, "clip.mp4"));
        File.WriteAllText(Path.Join(directory, "test.osb"), """
            [Variables]
            $file=white, square.png
            [Events]
            Sprite,Foreground,Centre,"$file",320,240
             F,0,500,5000,1
             C,0,500,,0,255,255
             S,0,500,,2
             M,0,500,1500,100,240,320,240
             R,0,500,1500,0,1.57079633
            Animation,Foreground,Centre,"frame.png",150,140,2,100,LoopForever
             L,500,5
              F,0,0,500,1
            Sprite,Fail,Centre,"frame1.png",320,240
             F,0,0,5500,1
            Sprite,Foreground,Centre,"frame1.png",500,340
             T,HitSoundFinish,100,4000
              F,0,0,600,1
            Sprite,Foreground,Centre,"../outside.png",320,240
             F,0,0,5500,1
            """ + (movie == null ? "" : "\nVideo,500,\"clip.mp4\""));
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    internal static async Task VerifyFixture(string movie)
    {
        var temp = Directory.CreateTempSubdirectory("osuld-cinema-");
        try
        {
            var stable = LibraryFixture.Write(temp.FullName);
            WriteScene(stable, movie);
            var entry = (await MapIndex.ScanAsync(MapSource.Stable, stable, Path.Join(temp.FullName, "cache")))[0];
            using var scene = Storyboard.Load(entry, [new CinemaCue(1500,
                osum.GameplayElements.HitObjects.HitObjectSoundType.Finish)], default);
            Check(scene.Sprites.Count == 3, "local images, no Fail layer or paths outside the set");
            using var bitmap = new SKBitmap(640, 480);
            using var canvas = new SKCanvas(bitmap);
            void Frame(int t)
            {
                canvas.Clear(SKColors.Black);
                scene.Update(t);
                scene.Draw(canvas, t, 640, 480);
            }
            Frame(450);
            Check(bitmap.GetPixel(100, 240) == SKColors.Black, "hidden before start");
            Frame(550);
            Check(bitmap.GetPixel(150, 140) == SKColors.Yellow, "animation frame 0");
            Frame(1650);
            Check(bitmap.GetPixel(150, 140) == SKColors.Blue && bitmap.GetPixel(320, 240) == SKColors.Cyan &&
                bitmap.GetPixel(500, 340) == SKColors.Blue, "animation loop, movement, tint and hitsound trigger");
            Frame(2150);
            Check(bitmap.GetPixel(500, 340) != SKColors.Blue, "trigger end");
            Frame(5200);
            Check(bitmap.GetPixel(320, 240) == SKColors.Black, "hidden after end");
            foreach (int ease in Enumerable.Range(0, 35))
                Check(StoryKey.EaseAt(ease, 0) == 0 && StoryKey.EaseAt(ease, 1) == 1 &&
                    float.IsFinite(StoryKey.EaseAt(ease, .25f)), $"easing {ease}");

            if (movie != null)
            {
                using var second = Storyboard.Load(entry, [], default);
                var timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < 3000 && bitmap.GetPixel(20, 200) == SKColors.Black)
                {
                    second.Update(550);
                    second.Draw(canvas, 550, 640, 480);
                    Thread.Sleep(10);
                }
                Check(bitmap.GetPixel(20, 200) != SKColors.Black && bitmap.GetPixel(150, 140) == SKColors.Yellow,
                    "synthetic video beneath storyboard sprites");
            }
        }
        finally { temp.Delete(true); }
        Console.WriteLine("Cinema fixture passed.");
    }

    internal static async Task VerifyLibrary(string directory)
    {
        var temp = Directory.CreateTempSubdirectory("osuld-cinema-");
        try
        {
            int videos = 0, boards = 0, sprites = 0, samples = 0, sets = 0;
            var entries = await MapIndex.ScanAsync(MapSource.Lazer, directory, temp.FullName);
            using var bitmap = new SKBitmap(640, 360);
            using var canvas = new SKCanvas(bitmap);
            foreach (var group in MapSet.Group(entries))
            {
                var entry = group.Difficulties[0];
                using var map = new Beatmap(entry);
                var chart = map.ReadChart();
                var cues = chart.Notes.Select(note => new CinemaCue(note.Time, note.Sound)).ToArray();
                using var story = Storyboard.Load(entry, cues, default);
                sets++;
                if (story.Sprites.Count > 0) boards++;
                sprites += story.Sprites.Count;
                if (story.Video != null && await story.Video.HasFramesAsync()) videos++;
                int duration = chart.Notes[^1].EndTime;
                for (int step = 0; step < 5; step++)
                {
                    int time = (int)(duration * (step + .5) / 5);
                    canvas.Clear();
                    story.Update(time);
                    story.Draw(canvas, time, bitmap.Width, bitmap.Height);
                    samples++;
                }
            }
            Console.WriteLine($"Cinema checked {sets} sets, {boards} storyboards, {sprites} sprites, {videos} videos, {samples} sample frames.");
        }
        finally { temp.Delete(true); }
    }
}
