using System;
using System.Collections.Generic;
using System.Drawing;
using OpenTK;
using osum.Graphics.Primitives;
using SkiaSharp;
using FloatVector = System.Numerics.Vector<float>;

namespace osum.Graphics.Renderers;

// A slider is the union of all disks swept by its centre line. Shade each
// pixel once by its distance from the closest part of that line. This keeps
// the skin's original translucent gradient and outer border even at crossings.
internal sealed class SliderTrackRenderer : IDisposable
{
    private const int samplesPerRadius = 11;
    private const int extent = samplesPerRadius + 3;
    private const float sampleSpacing = .5f;
    private static readonly FloatVector lane = MakeLanes();
    private const int centreCode = 32, colourSteps = 190;
    private readonly SKColorFilter[] profiles = new SKColorFilter[4];
    private float[] distances = Array.Empty<float>();
    private ulong[] occupied = Array.Empty<ulong>();
    private int columns, rows;

    private static FloatVector MakeLanes()
    {
        float[] values = new float[FloatVector.Count];
        for (int i = 0; i < values.Length; i++) values[i] = i;
        return new FloatVector(values);
    }

    public void Initialize()
    {
        if (profiles[0] != null) return;
        using var tracks = TextureManager.Load(OsuTexture.tracks);
        var image = tracks.TextureGl.Image;
        float scale = (float)image.Width / tracks.TextureGl.TextureWidth;
        using var region = image.Subset(SKRectI.Create((int)(tracks.X * scale), (int)(tracks.Y * scale),
            (int)(tracks.Width * scale), (int)(tracks.Height * scale)));
        using var pixels = SKBitmap.FromImage(region);
        for (int row = 0; row < profiles.Length; row++)
        {
            var a = new byte[256];
            var r = new byte[256];
            var g = new byte[256];
            var b = new byte[256];
            for (int i = 0; i < centreCode + colourSteps; i++)
            {
                float distance = Math.Max(0, i - centreCode) / (float)colourSteps;
                int x = (int)((tracks.Width - 2.5f - distance * (tracks.Width - 5)) * scale);
                var sample = pixels.GetPixel(x, (int)((row * 4 + 2) * scale));
                a[i] = sample.Alpha;
                r[i] = sample.Red;
                g[i] = sample.Green;
                b[i] = sample.Blue;
            }
            profiles[row] = SKColorFilter.CreateTable(a, r, g, b);
        }
    }

    public void Dispose()
    {
        foreach (var filter in profiles) filter?.Dispose();
        Array.Clear(profiles);
    }

    internal void Draw(TextureGl texture, List<Line> lines, int end, Vector2 tip, Rectangle bounds, float radius, int colour)
    {
        if (lines.Count == 0) return;
        Draw(texture, lines, 0, lines[0].p1, end + 1, tip, bounds, radius, colour);
    }

    // Only the visual coverage is sampled. The game still uses every segment
    // and its original path distance for the ball, ticks, input and judgements.
    internal void Draw(TextureGl texture, List<Line> lines, int first, Vector2 start, int last, Vector2 tip,
                       Rectangle bounds, float radius, int colour)
    {
        Initialize();
        texture.Track?.Dispose();
        texture.Track = null;
        float scale = GameBase.PlayfieldToNativeRatio;
        float width = radius * scale;
        float pitch = MathF.Max(1, width / samplesPerRadius);
        // Keep the grid anchored to the initial bounds as the visible interval
        // shrinks. Moving it with the ball makes stationary edges shimmer.
        var offset = GameBase.GamefieldOffsetVector1 * scale - new Vector2(bounds.Left, bounds.Top);
        float minX = Math.Min(start.X, tip.X), maxX = Math.Max(start.X, tip.X);
        float minY = Math.Min(start.Y, tip.Y), maxY = Math.Max(start.Y, tip.Y);
        for (int i = first; i < last; i++)
        {
            var p = lines[i].p2;
            minX = Math.Min(minX, p.X);
            maxX = Math.Max(maxX, p.X);
            minY = Math.Min(minY, p.Y);
            maxY = Math.Max(maxY, p.Y);
        }
        float Lower(float value) => MathF.Floor((value - width) / pitch) * pitch;
        float Upper(float value) => MathF.Ceiling((value + width) / pitch) * pitch;
        float left = Math.Max(Math.Max(-bounds.X, 0), Lower(minX * scale + offset.X));
        float top = Math.Max(Math.Max(-bounds.Y, 0), Lower(minY * scale + offset.Y));
        float right = Math.Min(Math.Min(bounds.Width, GameBase.NativeSize.Width - bounds.X), Upper(maxX * scale + offset.X));
        float bottom = Math.Min(Math.Min(bounds.Height, GameBase.NativeSize.Height - bounds.Y), Upper(maxY * scale + offset.Y));
        if (left >= right || top >= bottom || width <= 0) return;

        columns = (int)Math.Ceiling((right - left) / pitch) + 1;
        rows = (int)Math.Ceiling((bottom - top) / pitch) + 1;
        int size = columns * rows;
        int footprint = (columns + 2 * extent) * (rows + 2 * extent);
        if (size > distances.Length) distances = new float[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)size)];
        if (footprint > occupied.Length) occupied = new ulong[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)footprint)];
        Array.Fill(distances, float.PositiveInfinity, 0, size);
        Array.Clear(occupied, 0, footprint);

        var origin = (offset - new Vector2(left, top)) / pitch;
        Vector2 ToGrid(Vector2 point) => point * (scale / pitch) + origin;
        Vector2 current = ToGrid(start);
        Mark(current.X, current.Y);
        for (int i = first; i < last; i++)
        {
            var next = ToGrid(lines[i].p2);
            Stroke(current, next);
            current = next;
        }
        Stroke(current, ToGrid(tip));

        using var field = Snapshot(pitch / width);
        var matrix = SKMatrix.CreateScaleTranslation(pitch, pitch, left - pitch / 2, top - pitch / 2);
        using var sampler = field.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, matrix);
        texture.TrackBounds = new SKRect(left, top, right, bottom);
        texture.Track = sampler.WithColorFilter(profiles[Math.Clamp(colour, 0, 3)]);
    }

    private unsafe SKImage Snapshot(float pixelToRadius)
    {
        using var pixels = new SKBitmap(new SKImageInfo(columns, rows, SKColorType.Rgba8888, SKAlphaType.Premul));
        byte* buffer = (byte*)pixels.GetPixels();
        for (int y = 0; y < rows; y++)
        {
            uint* line = (uint*)(buffer + y * pixels.RowBytes);
            for (int x = 0; x < columns; x++)
            {
                float d = MathF.Sqrt(distances[y * columns + x]) * pixelToRadius;
                // Store the distance in all four channels. Skia unpremultiplies
                // the interpolated texel before indexing the four skin tables.
                uint code = (uint)MathF.Min(255, centreCode + .5f + d * colourSteps);
                uint grey = (code * code + 127) / 255;
                line[x] = (code << 24) | (grey * 0x010101u);
            }
        }
        pixels.SetImmutable();
        return SKImage.FromBitmap(pixels);
    }

    private void Stroke(Vector2 a, Vector2 b)
    {
        var delta = b - a;
        // Clip the centre line with a radius of padding. An off-screen
        // endpoint can still have a visible cap or cross the whole playfield.
        if (a.X < -extent || a.Y < -extent || b.X < -extent || b.Y < -extent ||
            a.X > columns + extent || b.X > columns + extent || a.Y > rows + extent || b.Y > rows + extent)
        {
            float lo = 0, hi = 1;
            if (!Clip(a.X, delta.X, columns, ref lo, ref hi) ||
                !Clip(a.Y, delta.Y, rows, ref lo, ref hi)) return;
            b = a + delta * hi;
            a += delta * lo;
            delta = b - a;
        }
        int count = Math.Max(1, (int)MathF.Ceiling(delta.Length / sampleSpacing));
        for (int i = 1; i < count; i++)
        {
            var point = a + delta * ((float)i / count);
            Mark(point.X, point.Y);
        }
        Mark(b.X, b.Y);
    }

    private static bool Clip(float start, float delta, int size, ref float lo, ref float hi)
    {
        if (delta == 0) return start >= -extent && start <= size + extent;
        float a = (-extent - start) / delta, b = (size + extent - start) / delta;
        lo = Math.Max(lo, Math.Min(a, b));
        hi = Math.Min(hi, Math.Max(a, b));
        return lo <= hi;
    }

    private void Mark(float x, float y)
    {
        if (x < -extent || y < -extent || x >= columns + extent || y >= rows + extent) return;
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        // Keep sub-cell occupancy so thousands of back-and-forth movements
        // on the same spot cannot multiply the amount of raster work.
        ulong mask = 1UL << ((int)((x - ix) * 8) + 8 * (int)((y - iy) * 8));
        ref ulong seen = ref occupied[(iy + extent) * (columns + 2 * extent) + ix + extent];
        if ((seen & mask) != 0) return;
        seen |= mask;

        int begin = Math.Max(0, ix - extent + 1), end = Math.Min(columns, ix + extent + 1);
        int bottom = Math.Min(rows, iy + extent + 1);
        for (int row = Math.Max(0, iy - extent + 1); row < bottom; row++)
        {
            float dy = row - y;
            var yy = new FloatVector(dy * dy);
            int i = begin, index = row * columns + i;
            for (; i <= end - FloatVector.Count; i += FloatVector.Count, index += FloatVector.Count)
            {
                var dx = new FloatVector(i - x) + lane;
                var d = System.Numerics.Vector.Min(new FloatVector(distances, index), dx * dx + yy);
                d.CopyTo(distances, index);
            }
            for (; i < end; i++, index++)
            {
                float dx = i - x;
                distances[index] = MathF.Min(distances[index], dx * dx + dy * dy);
            }
        }
    }
}
