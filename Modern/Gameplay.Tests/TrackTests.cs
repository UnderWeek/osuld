using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using osum.Graphics;
using osum.Graphics.Primitives;
using osum.Graphics.Renderers;
using SkiaSharp;

internal static class TrackTests
{
    internal static void Run(SKBitmap bitmap, SKCanvas canvas, Action readback = null)
    {
        RecordedColours(bitmap, canvas, readback);
        using var renderer = new SliderTrackRenderer();
        using var texture = new TextureGl(bitmap.Width, bitmap.Height);
        var bounds = new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var rect = new Box2(0, 0, bitmap.Width, bitmap.Height);
        var shades = new List<SKColor>();
        canvas.Clear(SKColors.Transparent);
        for (int i = 0; i < 4; i++)
        {
            int y = i * 120 + 60;
            var a = new Vector2(70, y);
            var b = new Vector2(510, y);
            var c = new Vector2(570, y-18);
            renderer.Draw(texture, [new Line(a, b), new Line(b, c)], 1, c, bounds, 40, i);
            texture.Draw(Vector2.Zero, Vector2.Zero, Color4.White, Vector2.One, 0, rect);
            readback?.Invoke();
            var middle = bitmap.GetPixel(300, y);
            var edge = bitmap.GetPixel(300, y-34);
            var shadow = bitmap.GetPixel(300, y-38);
            if (middle.Alpha is < 190 or > 210 || edge.Red < 210 || edge.Green < 210 ||
                edge.Blue < 210 || edge.Alpha < 240 || shadow.Alpha is 0 or > 80)
                throw new InvalidOperationException($"Track {i}: middle {middle}, edge {edge}, shadow {shadow}");
            if (bitmap.GetPixel(50, y).Alpha == 0 || bitmap.GetPixel(40, y-30).Alpha > 0)
                throw new InvalidOperationException("Rounded cap");
            shades.Add(middle);
        }
        if (shades.Distinct().Count() != 4) throw new InvalidOperationException("Track colour rows");

        string frames = Environment.GetEnvironmentVariable("OSULD_TEST_FRAMES");
        if (!string.IsNullOrEmpty(frames))
        {
            Directory.CreateDirectory(frames);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var output = File.Create(Path.Join(frames, "tracks.png"));
            data.SaveTo(output);
        }

        // Reversing at an acute corner must never write invalid coordinates.
        var points = new[] { new Vector2(50, 60), new Vector2(350, 60), new Vector2(50, 60) };
        renderer.Draw(texture, [new Line(points[0], points[1]), new Line(points[1], points[2])],
            1, points[2], bounds, 35, 2);
        canvas.Clear(SKColors.Transparent);
        texture.Draw(Vector2.Zero, Vector2.Zero, Color4.White, Vector2.One, 0, rect);
        readback?.Invoke();
        if (bitmap.GetPixel(300, 60).Alpha == 0 || bitmap.GetPixel(365, 60).Alpha == 0 ||
            bitmap.GetPixel(175, 80).Alpha == 0)
            throw new InvalidOperationException("Reversals require a round outside cap and an unbroken centre");

        // A single slider crossing itself is one translucent surface. A white
        // border may only appear at the outer edge, never along either centre.
        Vector2[] cross = [new(60, 200), new(520, 200), new(270, 70), new(270, 390)];
        var path = new List<Line>();
        for (int i = 1; i < cross.Length; i++) path.Add(new Line(cross[i - 1], cross[i]));
        canvas.Clear(SKColors.Transparent);
        renderer.Draw(texture, path, path.Count - 1, cross[^1], bounds, 38, 0);
        texture.Draw(Vector2.Zero, Vector2.Zero, Color4.White, Vector2.One, 0, rect);
        readback?.Invoke();
        for (int x = 70; x < 516; x++)
            CheckCentre(x, 200, "crossing");

        foreach (byte opacity in new byte[] { 10, 43, 85, 110, 130, 155, 170, 190, 210, 220, 246, 255 })
        {
            canvas.Clear(SKColors.Transparent);
            texture.Draw(Vector2.Zero, Vector2.Zero, new Color4((byte)255, (byte)255, (byte)255, opacity), Vector2.One, 0, rect);
            readback?.Invoke();
            var outside = bitmap.GetPixel(130, 300);
            var inside = bitmap.GetPixel(130, 200);
            if (outside.Alpha != 0 || Math.Abs(inside.Alpha - opacity * 200 / 255f) > 2)
                throw new InvalidOperationException($"Fade {opacity} affects the wrong pixels: {outside}, {inside}");
        }
        Vector2 farLeft = new(-4400, 40), farRight = new(4500, 40);
        renderer.Draw(texture, [new Line(farLeft, farRight)], 0, farRight, bounds, 38, 0);
        canvas.Clear(SKColors.Transparent);
        texture.Draw(Vector2.Zero, Vector2.Zero, Color4.White, Vector2.One, 0, rect);
        readback?.Invoke();
        CheckCentre(0, 40, "off-screen start");
        CheckCentre(639, 40, "off-screen end");
        if (texture.TrackBounds.Height > 100) throw new InvalidOperationException("Crop to visible slider area");

        // Dense backtracking (as used in slider-art maps) must not grow
        // teeth, accumulate opacity, or turn the skin's border inside out.
        path.Clear();
        var start = new Vector2(70, 200);
        for (int i = 0; i < 18000; i++)
        {
            var next = new Vector2(70 + i / 40, 200 + (i % 2 == 0 ? 1 : -1));
            path.Add(new Line(start, next));
            start = next;
        }
        canvas.Clear(SKColors.Transparent);
        renderer.Draw(texture, path, path.Count - 1, start, bounds, 38, 0);
        texture.Draw(Vector2.Zero, Vector2.Zero, Color4.White, Vector2.One, 0, rect);
        readback?.Invoke();
        for (int x = 70; x < 519; x++)
        {
            CheckCentre(x, 200, "dense path");
            if (bitmap.GetPixel(x, 167).Green < 210 || bitmap.GetPixel(x, 157).Alpha != 0)
                throw new InvalidOperationException($"Irregular boundary at {x}");
        }
        void CheckCentre(int x, int y, string label)
        {
            var sample = bitmap.GetPixel(x, y);
            if (sample.Alpha is < 195 or > 205 || sample.Green > 105)
                throw new InvalidOperationException($"{label} at {x},{y} contains a seam or overdraw: {sample}");
        }
        canvas.Clear(SKColors.Transparent);
    }

    // Recorded frames may reach the compositor after their filters have been
    // evicted from the UI cache. The retained picture must own all 256 tints.
    private static void RecordedColours(SKBitmap bitmap, SKCanvas canvas, Action readback)
    {
        using var pixel = new SKBitmap(1, 1);
        pixel.Erase(SKColors.White);
        using var texture = new TextureGl(1, 1) { Image = SKImage.FromBitmap(pixel) };
        using var recorder = new SKPictureRecorder();
        GL.Canvas = recorder.BeginRecording(SKRect.Create(bitmap.Width, bitmap.Height));
        for (int i = 0; i < 256; i++)
        {
            foreach (byte alpha in new byte[] { 255, 128 })
                texture.Draw(new Vector2(i, alpha), Vector2.Zero, new Color4((byte)i, (byte)37, (byte)111, alpha),
                    Vector2.One, 0, new Box2(0, 0, 1, 1));
        }
        using var frame = recorder.EndRecording();
        GL.Canvas = canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.DrawPicture(frame);
        readback?.Invoke();
        for (int i = 0; i < 256; i++)
        {
            var solid = bitmap.GetPixel(i, 255);
            var faded = bitmap.GetPixel(i, 128);
            if (solid != new SKColor((byte)i, 37, 111) || faded.Alpha != 128 || Math.Abs(faded.Red - i) > 1)
                throw new InvalidOperationException($"Tint {i} changed during picture replay: {solid}, {faded}");
        }
        canvas.Clear(SKColors.Transparent);
    }
}
