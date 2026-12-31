using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using osum.Graphics;
using osum.Graphics.Primitives;
using osum.Graphics.Renderers;
using SkiaSharp;

internal static class TrackTests
{
    internal static void Run(SKBitmap bitmap, SKCanvas canvas)
    {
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
        if (bitmap.GetPixel(300, 60).Alpha == 0 || bitmap.GetPixel(365, 60).Alpha == 0 ||
            bitmap.GetPixel(175, 80).Alpha == 0)
            throw new InvalidOperationException("Reversals require a round outside cap and an unbroken centre");
        canvas.Clear(SKColors.Transparent);
    }
}
