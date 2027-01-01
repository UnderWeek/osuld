using Avalonia;
using SkiaSharp;

internal static class FooterLayoutTests
{
    // Measure the rendered top edge, including texture filtering. Use the
    // colour change from the background to each segment to estimate fractional
    // coverage instead of assuming all three materials have equal brightness.
    internal static void Verify(SKBitmap frame, Rect area, double density)
    {
        int bottom = (int)Math.Round(area.Bottom);
        int start = (int)Math.Ceiling(area.Left + 102 * density);
        int end = (int)Math.Floor(area.Right) - 3;
        int sampleY = bottom - Math.Max(2, (int)Math.Round(2 * density));
        int ranking = Enumerable.Range(start, end - start).First(x =>
            frame.GetPixel(x, sampleY) is { Red: > 206, Green: > 95, Blue: < 88 });
        int autoplay = Enumerable.Range(ranking, end - ranking).First(x =>
            frame.GetPixel(x, sampleY) is { Red: < 100, Blue: > 215 });
        if (ranking - start < 80 * density || autoplay - ranking < 185 * density ||
            end - autoplay < 185 * density || frame.GetPixel(ranking - 15, sampleY).Green < 135)
            throw new InvalidOperationException("The three footer segments are not visible.");

        double Edge(int x)
        {
            int y = bottom - (int)Math.Ceiling(64 * density);
            while (y < bottom)
            {
                var pixel = frame.GetPixel(x, y);
                if (Math.Max(pixel.Red, Math.Max(pixel.Green, pixel.Blue)) > 120) break;
                y++;
            }
            if (y + 3 >= bottom) throw new InvalidOperationException($"Missing footer edge at {x}.");
            var above = frame.GetPixel(x, y - 3);
            var below = frame.GetPixel(x, y + 3);
            double r = below.Red - above.Red, g = below.Green - above.Green, b = below.Blue - above.Blue;
            double norm = Math.Max(1, r * r + g * g + b * b);
            double edge = y + 3;
            for (int j = y - 2; j <= y + 2; j++)
            {
                var pixel = frame.GetPixel(x, j);
                double coverage = ((pixel.Red - above.Red) * r + (pixel.Green - above.Green) * g +
                    (pixel.Blue - above.Blue) * b) / norm;
                edge -= Math.Clamp(coverage, 0, 1);
            }
            return edge;
        }

        // Fit a single line across all segments, then compare both sides
        // of each joint with the expected slope removed.
        double middle = (start + end - 1) * .5, sum = 0, xy = 0, xx = 0;
        var samples = new double[end - start];
        for (int x = start; x < end; x++)
        {
            var edge = samples[x - start] = Edge(x);
            sum += edge;
            xy += (x - middle) * edge;
            xx += (x - middle) * (x - middle);
        }
        double slope = xy / xx;
        double Error(int x) => samples[x - start] - sum / samples.Length - (x - middle) * slope;
        double Step(int x)
        {
            int gap = (int)Math.Ceiling(3 * density);
            return Math.Abs(Enumerable.Range(x - gap - 5, 6).Average(Error) - Enumerable.Range(x + gap, 6).Average(Error));
        }
        double left = Step(ranking), right = Step(autoplay);
        double worst = Enumerable.Range(start, end - start).Max(x => Math.Abs(Error(x)));
        double IconCentre(double cx)
        {
            int x = (int)Math.Round(cx), radius = (int)(11 * density);
            int top = bottom, low = 0;
            for (int j = (int)(bottom - 58 * density); j < bottom; j++)
                for (int i = x - radius; i <= x + radius; i++)
                    if (frame.GetPixel(i, j) is { Red: > 225, Green: > 225, Blue: > 225 })
                    {
                        top = Math.Min(top, j);
                        low = Math.Max(low, j);
                    }
            if (top >= low) throw new InvalidOperationException("Missing circular footer icon.");
            return ((top + low + 1) * .5 - Edge(x)) / density;
        }
        double modsX = (ranking + area.Left + 77 * density) * .5 + 52 * density;
        double modsY = IconCentre(modsX);
        double rankingY = IconCentre(area.Right - 258 * density);
        double autoY = IconCentre(area.Right - 34 * density);
        if (Math.Abs(modsY - (rankingY + autoY) / 2) > 1)
            throw new InvalidOperationException($"Misaligned icons: {modsY:F2}, {rankingY:F2}, {autoY:F2}");

        Console.WriteLine($"Footer {frame.Width}x{frame.Height} slope {slope:F5} steps {left:F3} / {right:F3} px max {worst:F3} px");
        if (Math.Abs(slope + .0237) > .001 || Math.Max(left, right) > .65 || worst > 1)
            throw new InvalidOperationException("The footer has a visible seam.");

        if (Osuld.GameHost.Language.TwoLetterISOLanguageName == "ru")
        {
            // System Cyrillic glyphs vary. Check the word footprint, the
            // gap to each ring and the lower margin instead of Latin stems.
            void CheckWord(string word, double icon, int length)
            {
                int startX = (int)Math.Round(icon - length * density);
                int endX = (int)Math.Round(icon - 18 * density);
                int first = endX, last = startX, minY = bottom, maxY = 0;
                for (int x = startX; x <= endX; x++)
                    for (int y = (int)(bottom - 58 * density); y < bottom; y++)
                        if (frame.GetPixel(x, y) is { Red: > 200, Green: > 200, Blue: > 200 })
                        {
                            first = Math.Min(x, first);
                            last = Math.Max(x, last);
                            minY = Math.Min(y, minY);
                            maxY = Math.Max(y, maxY);
                        }
                if (last - first < (length - 35) * density * .74 || maxY - minY < 24 * density ||
                    icon - last < 20 * density || maxY >= bottom - 1)
                    throw new InvalidOperationException($"Clipped or missing footer word {word} at {frame.Width}×{frame.Height}.");
            }

            CheckWord("Моды", modsX, 118);
            CheckWord("Рейтинг", area.Right - 258 * density, 164);
            CheckWord("Автоигра", area.Right - 34 * density, 178);
            return;
        }

        // The two labels share an 'o'. Compare its top and baseline relative
        // to the sloping edge, then check the ascenders of 'd' and 'k'.
        (double Top, double Bottom) Letter(double centre)
        {
            int x = (int)Math.Round(centre);
            double edge = Edge(x);
            int top = bottom, low = 0;
            for (int j = (int)(edge + 7 * density); j < Math.Min(bottom, edge + 46 * density); j++)
                if (frame.GetPixel(x, j) is { Red: > 200, Green: > 200, Blue: > 200 })
                {
                    top = Math.Min(top, j);
                    low = j;
                }
            if (top >= low) throw new InvalidOperationException($"Missing footer lettering at {x}.");
            return ((top - edge) / density, (low + 1 - edge) / density);
        }
        var modsO = Letter(modsX - 70 * density);
        var autoO = Letter(area.Right - 133 * density);
        var modsD = Letter(modsX - 42 * density);
        var rankingK = Letter(ranking + 90 * density);
        // Each sampled edge rounds to a pixel. The skin itself has a
        // two-texel baseline difference between Ranking and Autoplay at 3x.
        double tolerance = 2.0 / 3 + 1 / density;
        if (Math.Abs(modsO.Top - autoO.Top) > tolerance || Math.Abs(modsO.Bottom - autoO.Bottom) > tolerance ||
            Math.Abs(modsD.Top - rankingK.Top) > tolerance || Math.Abs(modsD.Bottom - rankingK.Bottom) > tolerance)
            throw new InvalidOperationException($"Inconsistent footer type: {modsO}, {autoO}, {modsD}, {rankingK}.");

        // At the middle of the lowercase letters the narrowest gap in
        // "od" should be as readable as the original "op" in Autoplay.
        int Gap(double centre)
        {
            int x = (int)Math.Round(centre), radius = (int)Math.Round(3 * density);
            int y = (int)Math.Round(Edge(x) + 31 * density);
            int width = 0;
            for (int i = x - radius; i <= x + radius; i++)
            {
                var pixel = frame.GetPixel(i, y);
                if (Math.Min(pixel.Red, pixel.Blue) < 160) width++;
            }
            return width;
        }
        int od = Gap(modsX - 60.5 * density), op = Gap(area.Right - 120.5 * density);
        if (od < 1.3 * density || Math.Abs(od - op) > 1 + .25 * density)
            throw new InvalidOperationException($"Footer letter spacing: od {od}px, op {op}px.");
    }
}
