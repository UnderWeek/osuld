using System;
using SkiaSharp;

namespace Osuld;

// Star thresholds and colours follow osu.Game.Graphics.OsuColour. Interpolate
// between adjacent stops in linear light and round only for the display.
internal static class DifficultyColours
{
    private static readonly (double Stars, uint Rgb)[] marks =
    [
        (.1, 0x4290fb), (1.25, 0x4fc0ff), (2, 0x4fffd5), (2.5, 0x7cff4f),
        (3.3, 0xf6f05c), (4.2, 0xff8068), (4.9, 0xff4e6f), (5.8, 0xc645b8),
        (6.7, 0x6563de), (7.7, 0x18158e), (9, 0x000000)
    ];
    private static readonly (double Stars, uint Rgb)[] high =
    [
        (9, 0xf6f05c), (9.9, 0xff8068), (10.6, 0xff4e6f), (11.5, 0xc645b8), (12.4, 0x6563de)
    ];

    internal static double Display(double value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    internal static SKColor Ring(double? stars) => stars is { } n && Display(n) >= .1
        ? Sample(marks, Display(n)) : new SKColor(0xffaaaaaa);

    internal static SKColor Text(double? stars) => stars is >= 6.5
        ? Sample(high, Display(stars.Value)) : new SKColor(0xff141820);

    private static SKColor Sample((double Stars, uint Rgb)[] stops, double value)
    {
        if (value <= stops[0].Stars) return new SKColor(0xff000000 | stops[0].Rgb);
        for (int i = 1; i < stops.Length; i++)
        {
            var hi = stops[i];
            if (value > hi.Stars) continue;
            var lo = stops[i - 1];
            double t = (value - lo.Stars) / (hi.Stars - lo.Stars);
            byte Channel(int shift)
            {
                double a = Math.Pow(((lo.Rgb >> shift) & 255) / 255d, 2.2);
                double b = Math.Pow(((hi.Rgb >> shift) & 255) / 255d, 2.2);
                return (byte)Math.Round(Math.Pow(a + (b - a) * t, 1 / 2.2) * 255);
            }
            return new SKColor(Channel(16), Channel(8), Channel(0));
        }
        return new SKColor(0xff000000 | stops[^1].Rgb);
    }
}
