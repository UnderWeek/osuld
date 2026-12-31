using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using osum.AssetManager;
using SkiaSharp;

namespace osum.Graphics.Renderers;

internal sealed class NativeTextRendererDesktop : NativeTextRenderer
{
    private static readonly SKTypeface medium = Face("Medium");
    private static readonly SKTypeface heavy = Face("CondensedExtraBold");

    private static SKTypeface MatchMissingGlyph(SKTypeface face, string text, bool bold)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsControl(rune) || face.ContainsGlyph(rune.Value)) continue;
            return SKFontManager.Default.MatchCharacter(null, bold ? SKFontStyle.Bold : SKFontStyle.Normal,
                new[] { CultureInfo.CurrentUICulture.Name }, rune.Value);
        }
        return null;
    }

    private static SKTypeface Face(string style)
    {
        using var stream = NativeAssetManager.Instance.GetFileStream($"Skins/Default/Futura-{style}.ttf");
        return SKTypeface.FromStream(stream) ?? SKTypeface.Default;
    }

    // Cut whole text elements only. Folder rows always preserve the final
    // component of the path rather than hiding the selected directory.
    private static string FitLine(SKPaint paint, string text, int width, bool keepEnd)
    {
        if (paint.MeasureText(text) <= width) return text;
        var starts = StringInfo.ParseCombiningCharacters(text);
        if (starts.Length == 0) return "";
        int lo = 0, hi = starts.Length;
        string best = "…";
        while (lo + 1 < hi)
        {
            int count = (lo + hi) / 2;
            string candidate = keepEnd ? "…" + text[starts[^count]..] : text[..starts[count]] + "…";
            if (paint.MeasureText(candidate) <= width)
            {
                best = candidate;
                lo = count;
            }
            else hi = count;
        }
        return best;
    }

    internal override pTexture CreateText(string text, float size, Vector2 bounds, Color4 colour,
        bool shadow, bool bold, bool underline, TextAlignment alignment, bool forceAa,
        out Vector2 measured, Color4 background, Color4 border, int borderWidth, bool measureOnly, string fontFace)
    {
        text ??= "";
        using var paint = new SKPaint
        {
            Typeface = bold ? heavy : medium, TextSize = Math.Clamp(size, 1, 512),
            Color = GL.Tint(colour.R, colour.G, colour.B, colour.A), IsAntialias = true
        };
        // Original Futura files don't contain glyphs for every localisation.
        using var fallback = MatchMissingGlyph(paint.Typeface, text, bold);
        if (fallback != null)
        {
            paint.Typeface = fallback;
            paint.FakeBoldText = bold && !fallback.IsBold;
            if (bold) paint.TextScaleX = .9f;
        }

        int maxWidth = Math.Clamp((int)(bounds.X > 0 ? bounds.X : GameBase.NativeSize.Width), 1, 8192);
        if (alignment is TextAlignment.LeftFixed or TextAlignment.Path)
            text = FitLine(paint, text, maxWidth - 2, alignment == TextAlignment.Path);
        var lines = new List<string>();
        foreach (var line in text.Replace("\r", "").Split('\n'))
        {
            string remaining = line;
            while (paint.MeasureText(remaining) > maxWidth && remaining.Length > 1)
            {
                int n = (int)paint.BreakText(remaining, maxWidth);
                n = Math.Clamp(n, 1, remaining.Length - 1);
                int space = remaining.LastIndexOf(' ', n);
                if (space > 0) n = space;
                lines.Add(remaining[..n]);
                remaining = remaining[n..].TrimStart();
                if (lines.Count >= 128) break;
            }
            lines.Add(remaining);
            if (lines.Count >= 128) break;
        }
        var metrics = paint.FontMetrics;
        float step = Math.Max(metrics.Descent - metrics.Ascent + metrics.Leading, paint.TextSize * 1.18f);
        int w = Math.Clamp((int)Math.Ceiling(lines.Max(s => paint.MeasureText(s))) + 2, 1, maxWidth);
        int h = Math.Clamp((int)Math.Ceiling(step * lines.Count), 1, 4096);
        measured = new Vector2(w, h);
        if (measureOnly) return null;
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        surface.Canvas.Clear(SKColors.Transparent);
        float y = -metrics.Ascent + Math.Max(0, step - metrics.Descent + metrics.Ascent) * .5f;
        foreach (var line in lines)
        {
            float spare = w - paint.MeasureText(line);
            float x = alignment == TextAlignment.Centre ? spare/2 : alignment == TextAlignment.Right ? spare : 1;
            surface.Canvas.DrawText(line, x, y, paint);
            y += step;
        }
        return pTexture.FromImage(surface.Snapshot());
    }
}
