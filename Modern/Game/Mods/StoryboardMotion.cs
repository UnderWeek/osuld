using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace Osuld;

// Channels are independent. Sorting once allows a binary search even on
// storyboards with many thousands of keyframes on a single sprite.
internal enum StoryProperty : byte { X, Y, ScaleX, ScaleY, Rotation, Fade, Red, Green, Blue, Add, FlipX, FlipY }

internal readonly record struct StoryKey(StoryProperty Property, int Start, int End, float From, float To, int Ease)
{
    internal float At(int time)
    {
        if (Property >= StoryProperty.Add) return time >= Start && (Start == End || time <= End) ? 1 : 0;
        if (time < Start) return From;
        if (time >= End || From == To) return To;
        float t = (float)(time - Start) / (End - Start);
        return From + (To - From) * EaseAt(Ease, t);
    }

    private static float Bounce(float t)
    {
        const float k = 2.75f;
        if (t < 1 / k) return 7.5625f * t * t;
        if (t < 2 / k) { t -= 1.5f / k; return 7.5625f * t * t + .75f; }
        if (t < 2.5f / k) { t -= 2.25f / k; return 7.5625f * t * t + .9375f; }
        t -= 2.625f / k;
        return 7.5625f * t * t + .984375f;
    }

    internal static float EaseAt(int ease, float t)
    {
        if (t <= 0 || t >= 1 || ease == 0) return t;
        if (ease <= 2) return ease == 1 ? t * (2 - t) : t * t;
        if (ease is >= 3 and <= 14)
        {
            int power = 2 + (ease - 3) / 3;
            return (ease % 3) switch
            {
                0 => MathF.Pow(t, power),
                1 => 1 - MathF.Pow(1 - t, power),
                _ => t < .5f ? MathF.Pow(2 * t, power) / 2 : 1 - MathF.Pow(2 - 2 * t, power) / 2
            };
        }
        static float Elastic(float x, float period) => 1 - MathF.Pow(2, -10 * x) * MathF.Cos(2 * MathF.PI * x / period);
        static float Back(float x, float a) => x * x * ((a + 1) * x - a);
        static float Circular(float x) => MathF.Sqrt(Math.Max(0, 1 - x * x));
        return ease switch
        {
            15 => 1 - MathF.Cos(MathF.PI * t / 2),
            16 => MathF.Sin(MathF.PI * t / 2),
            17 => (1 - MathF.Cos(MathF.PI * t)) / 2,
            18 => MathF.Pow(2, 10 * (t - 1)),
            19 => 1 - MathF.Pow(2, -10 * t),
            20 => t < .5f ? MathF.Pow(2, 20 * t - 11) : 1 - MathF.Pow(2, 9 - 20 * t),
            21 => 1 - Circular(t),
            22 => Circular(t - 1),
            23 => t < .5f ? (1 - Circular(2 * t)) / 2 : (1 + Circular(2 - 2 * t)) / 2,
            24 => 1 - Elastic(1 - t, .3f),
            25 => Elastic(t, .3f),
            26 => Elastic(t, .6f),
            27 => Elastic(t, 1.2f),
            28 => t < .5f ? (1 - Elastic(1 - 2 * t, .45f)) / 2 : (1 + Elastic(2 * t - 1, .45f)) / 2,
            29 => Back(t, 1.70158f),
            30 => 1 - Back(1 - t, 1.70158f),
            31 => t < .5f ? Back(2 * t, 2.59491f) / 2 : 1 - Back(2 - 2 * t, 2.59491f) / 2,
            32 => 1 - Bounce(1 - t),
            33 => Bounce(t),
            34 => t < .5f ? (1 - Bounce(1 - 2 * t)) / 2 : (1 + Bounce(2 * t - 1)) / 2,
            _ => t
        };
    }
}

internal sealed class StorySprite(int order, SKPoint origin, SKPoint position, SKImage[] images, float delay, bool repeat)
{
    internal readonly int Order = order;
    internal int Start { get; private set; } = int.MaxValue;
    internal int End { get; private set; } = int.MinValue;
    private StoryKey[] keys;
    private int[] groups;

    internal void Compile(List<StoryKey> list)
    {
        var channels = new List<int>();
        // Sort stably so that the last overlapping instruction takes priority.
        keys = list.OrderBy(k => k.Property).ThenBy(k => k.Start).ToArray();
        for (int i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            Start = Math.Min(Start, key.Start);
            End = Math.Max(End, key.End);
            if (i + 1 == keys.Length || keys[i + 1].Property != key.Property) channels.Add(i + 1);
        }
        groups = channels.ToArray();
    }

    internal void Draw(SKCanvas canvas, int time, SKPaint paint, Func<SKColor, SKColorFilter> tint)
    {
        int f = images.Length == 1 ? 0 : (int)((time - Start) / delay);
        var image = images[repeat ? f % images.Length : Math.Min(f, images.Length - 1)];
        if (image == null) return;
        Span<float> v = stackalloc float[] { position.X, position.Y, 1, 1, 0, 1, 255, 255, 255, 0, 0, 0 };
        int first = 0;
        foreach (int end in groups)
        {
            int lo = first, hi = end;
            while (lo + 1 < hi)
            {
                int middle = (lo + hi) / 2;
                if (keys[middle].Start <= time) lo = middle;
                else hi = middle;
            }
            var key = keys[lo];
            float value = key.At(time);
            if (key.Property == StoryProperty.Fade && value <= 0) return;
            v[(int)key.Property] = value;
            first = end;
        }
        float sx = v[2] * (1 - 2 * v[10]), sy = v[3] * (1 - 2 * v[11]);
        if (sx == 0 || sy == 0) return;
        static byte Byte(float value) => (byte)Math.Clamp(MathF.Round(value), 0, 255);
        var colour = new SKColor(Byte(v[6]), Byte(v[7]), Byte(v[8]));
        paint.ColorFilter = colour == SKColors.White ? null : tint(colour);
        paint.Color = SKColors.White.WithAlpha(Byte(v[5] * 255));
        paint.BlendMode = v[9] > 0 ? SKBlendMode.Plus : SKBlendMode.SrcOver;
        canvas.Save();
        canvas.Translate(v[0], v[1]);
        if (v[4] != 0) canvas.RotateRadians(v[4]);
        canvas.Scale(sx, sy);
        canvas.DrawImage(image, -origin.X * image.Width, -origin.Y * image.Height, paint);
        canvas.Restore();
    }
}
