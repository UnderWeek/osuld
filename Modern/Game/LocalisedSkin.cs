using System;
using Osuld;
using SkiaSharp;

namespace osum.Graphics;

// Some captions live in the original sprite sheets. Keep the same sprite
// dimensions, anchors and transitions, and cache variants like any other sheet.
internal static class LocalisedSkin
{
    internal static bool Russian => GameHost.Language.TwoLetterISOLanguageName == "ru";

    // Custom page titles are owned by the page. A sprite returned by Load()
    // below is shared and follows the normal TextureManager lifetime.
    internal static pTexture Header(string title, string subtitle = null) =>
        Render(TextureManager.LoadFromSheet(OsuTexture.options_header), title, subtitle);

    internal static pTexture Load(OsuTexture id)
    {
        bool header = id is OsuTexture.options_header or OsuTexture.songselect_header;
        if (!header && (!Russian || id is not (OsuTexture.songselect_footer or OsuTexture.ranking_footer
            or OsuTexture.songselect_songinfo or OsuTexture.menu_headphones or OsuTexture.holdinactive or OsuTexture.hit0
            or OsuTexture.play_menu_continue or OsuTexture.play_menu_quit or OsuTexture.play_menu_restart
            or OsuTexture.failed or OsuTexture.cleared or OsuTexture.personalbest
            or OsuTexture.countdown_go or OsuTexture.countdown_ready or OsuTexture.spinner_clear or OsuTexture.spinner_spin
            or OsuTexture.stream_changing_up or OsuTexture.stream_changing_down)))
            return TextureManager.LoadFromSheet(id);

        string key = (Russian ? "ru/" : "en/") + id;
        var cache = TextureManager.SpriteTextureCache;
        if (!cache.TryGetValue(key, out var gl) || !gl.Loaded)
        {
            var baked = Render(TextureManager.LoadFromSheet(id));
            if (gl == null) cache.Add(key, gl = baked.TextureGl);
            else gl.ReplaceFrom(baked.TextureGl);
        }

        gl.usedSinceLastModeChange = true;
        return new pTexture(gl, gl.TextureWidth, gl.TextureHeight) { OsuTextureInfo = id };
    }

    private static pTexture Render(pTexture source, string title = null, string subtitle = null)
    {
        int w = source.Width * 2, h = source.Height * 2;
        using var bitmap = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        var sheet = source.TextureGl;
        float sx = (float)sheet.Image.Width / sheet.TextureWidth, sy = (float)sheet.Image.Height / sheet.TextureHeight;
        canvas.DrawImage(sheet.Image, SKRect.Create(source.X * sx, source.Y * sy, source.Width * sx, source.Height * sy),
            SKRect.Create(w, h));

        var id = source.OsuTextureInfo;
        switch (id)
        {
            case OsuTexture.songselect_header:
            case OsuTexture.options_header:
                // The original banners have a second caption in Japanese.
                // Keep the original English title or typeset a local one.
                title ??= Russian ? (id == OsuTexture.songselect_header ? "Выберите трек!" : "Настройки") : null;
                RestoreBand(bitmap, 1200, 1920, 0, h, 0, true);
                if (title != null)
                {
                    HeaderBackground(canvas, id == OsuTexture.options_header);
                    Caption(canvas, title, 30, 104, 1190, 111, -.032f, left: true);
                }
                if (!string.IsNullOrEmpty(subtitle))
                    Caption(canvas, subtitle, 1700, 72, 380, 62, -.032f, alpha: 208);
                break;
            case OsuTexture.songselect_footer:
                RestoreBand(bitmap, 1530, 1932, 55, 180, 90);
                RestoreBand(bitmap, 2155, 2610, 34, 171, 100);
                Caption(canvas, "Рейтинг", 1720, 108, 388, 86, -.0237f);
                Caption(canvas, "Автоигра", 2378, 102, 435, 109, -.0237f);
                break;
            case OsuTexture.ranking_footer:
                RestoreBand(bitmap, 2330, 2615, 44, 170, 95);
                Caption(canvas, "Заново", 2405, 97, 396, 86, -.0237f);
                break;
            case OsuTexture.songselect_songinfo:
                canvas.ClipRect(SKRect.Create(0, 0, 146, h));
                canvas.Clear(SKColors.Transparent);
                Caption(canvas, "О", 89, 46, 111, 48, .21f, bold: true);
                Caption(canvas, "КАРТЕ", 74, 124, 117, 41, -.21f, bold: true);
                break;
            case OsuTexture.play_menu_continue:
            case OsuTexture.play_menu_restart:
            case OsuTexture.play_menu_quit:
                string button = id == OsuTexture.play_menu_continue ? "Продолжить" :
                    id == OsuTexture.play_menu_restart ? "Заново" : "Выйти";
                // Stretch the unlettered margin across the button to
                // preserve its gradient without the English glow.
                canvas.DrawImage(sheet.Image, SKRect.Create((source.X + 12) * sx, (source.Y + 9) * sy, 1.5f * sx, 134 * sy),
                    SKRect.Create(21, 18, w - 42, 268));
                Caption(canvas, button, w / 2f, h / 2f, w - 73, 100);
                break;
            case OsuTexture.menu_headphones:
                RestoreBand(bitmap, 140, 677, 608, 830, 65);
                Caption(canvas, "Лучше играть", 408, 665, 495, 60);
                Caption(canvas, "в наушниках", 408, 765, 495, 60);
                break;
            case OsuTexture.holdinactive:
                using (var glow = SKShader.CreateRadialGradient(new SKPoint(w / 2f, h / 2f), w / 2f,
                    [new SKColor(0xffc900ff), new SKColor(0xff9200dd)], null, SKShaderTileMode.Clamp))
                using (var purple = new SKPaint { Shader = glow, BlendMode = SKBlendMode.SrcATop })
                    canvas.DrawPaint(purple);
                Caption(canvas, "Держи", w / 2, h / 2, w - 34, 55, bold: true);
                break;
            default:
                DrawGameCaption(canvas, id, w, h);
                break;
        }
        canvas.Flush();
        bitmap.SetImmutable();
        return pTexture.FromImage(SKImage.FromBitmap(bitmap), .5f);
    }

    // The title covers several rings in the atlas. Redraw that part from
    // the original banner geometry so translated text never reveals them
    // broken up by the old letter shapes.
    private static void HeaderBackground(SKCanvas canvas, bool green)
    {
        canvas.Save();
        canvas.ClipRect(SKRect.Create(0, 0, 940, 172));
        canvas.Clear(SKColors.Transparent);
        using var shape = SKPath.ParseSvgPathData("M0 0H940V141.8L0 172Z");
        canvas.ClipPath(shape, SKClipOperation.Intersect, true);
        using var shade = SKShader.CreateLinearGradient(SKPoint.Empty, new SKPoint(9, 172),
            green ? new SKColor[] { new(0xff36ab00), new(0xff51b700) } :
                [new SKColor(0xffff6600), new SKColor(0xffff7600)], null, SKShaderTileMode.Clamp);
        using var paint = new SKPaint { IsAntialias = true, Shader = shade };
        canvas.DrawPaint(paint);
        paint.Shader = null;
        using var gloss = SKPath.ParseSvgPathData("M0 0H940V79Q470 43 0 58Z");
        paint.Color = new SKColor(255, 255, 0, (byte)(green ? 29 : 26));
        canvas.DrawPath(gloss, paint);
        paint.Color = green ? new SKColor(0xff8ace00) : new SKColor(0xffff9a00);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 52;
        canvas.DrawCircle(157, 60, 165, paint);
        paint.StrokeWidth = 6;
        canvas.DrawCircle(157, 60, 113, paint);
        paint.StrokeWidth = 34;
        canvas.DrawCircle(581, 51, 108, paint);
        paint.Style = SKPaintStyle.Fill;
        canvas.DrawCircle(581, 51, 55, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 20;
        canvas.DrawCircle(950, 52, 152, paint);
        canvas.Restore();
    }

    // Only the areas reserved for the original white type are sampled.
    // Interpolate across each stroke, retaining the native background,
    // circular artwork, gloss and diagonal alpha mask outside the letters.
    private static void RestoreBand(SKBitmap bitmap, int left, int right, int top, int bottom, int threshold, bool header = false)
    {
        using var pixels = bitmap.PeekPixels();
        var data = pixels.GetPixelSpan<SKColor>();
        bool Ink(SKColor p) => Math.Min(p.Blue, Math.Min(p.Red, p.Green)) > threshold;
        for (int y = top; y < bottom; y++)
        {
            var line = data.Slice(y * bitmap.Width, bitmap.Width);
            for (int x = left; x < right; x++)
            {
                if (!Ink(line[x])) continue;
                int start = x;
                while (x < right && (Ink(line[x]) || Ink(line[x + 1]))) x++;
                int a = Math.Max(0, start - 2), b = Math.Min(x + 1, bitmap.Width - 1);
                SKColor first = line[a], last = line[b];
                if (last.Alpha < 255) last = first;
                for (int k = a + 1; k < b; k++)
                {
                    float t = (float)(k - a) / (b - a);
                    float alpha = header ? Math.Clamp(172 - (k + .5f) * .0321f - y, 0, 1) : 1;
                    byte Mix(byte u, byte v) => (byte)MathF.Round((u + (v - u) * t) * alpha);
                    line[k] = new SKColor(Mix(first.Red, last.Red), Mix(first.Green, last.Green),
                        Mix(first.Blue, last.Blue), (byte)MathF.Round(255 * alpha));
                }
            }
        }
        bitmap.NotifyPixelsChanged();
    }

    // Match the system's Cyrillic-capable sans at the actual ink bounds,
    // not the font ascent. All the labels of a ribbon share the same scale.
    internal static void Caption(SKCanvas canvas, string text, float x, float y, float width, float height,
        float angle = 0, bool bold = false, bool left = false, byte alpha = 255,
        SKColor? colour = null, float outline = 0, SKColor? border = null)
    {
        using var face = SKFontManager.Default.MatchCharacter(null, bold ? SKFontStyle.Bold : SKFontStyle.Normal,
            ["ru"], 'Я');
        using var paint = new SKPaint
        {
            Typeface = face ?? SKTypeface.Default, TextSize = 128, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round
        };
        using var path = paint.GetTextPath(text, 0, 0);
        var ink = path.TightBounds;
        if (ink.IsEmpty) return;
        float sy = height / ink.Height;
        canvas.Save();
        canvas.Translate(x, y);
        canvas.RotateRadians(angle);
        canvas.Scale(Math.Min(width / ink.Width, sy), sy);
        canvas.Translate(left ? -ink.Left : -ink.MidX, -ink.MidY);
        if (outline > 0)
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = border ?? SKColors.Black;
            paint.StrokeWidth = outline / sy;
            canvas.DrawPath(path, paint);
        }
        paint.Style = bold && !paint.Typeface.IsBold ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Fill;
        paint.StrokeWidth = 4;
        paint.Color = (colour ?? SKColors.White).WithAlpha(alpha);
        canvas.DrawPath(path, paint);
        canvas.Restore();
    }

    private static void DrawGameCaption(SKCanvas canvas, OsuTexture id, int w, int h)
    {
        canvas.Clear(SKColors.Transparent);
        float x = w / 2f, y = h / 2f;
        switch (id)
        {
            case OsuTexture.hit0:
                // The cross uses the same cut ends as the original MISS sprite.
                using (var cross = SKPath.ParseSvgPathData("M0 41L39 0L58 19L22 62Z M37 74L72 36L263 222L223 258Z M6 259L30 238L70 269L52 296Z M38 225L224 36L270 68L83 264Z M212 19L231 0L299 37L284 52Z M236 270L279 234L296 249L258 289Z"))
                using (var red = SKShader.CreateLinearGradient(SKPoint.Empty, new SKPoint(0, h),
                    [new SKColor(0xffe20013), new SKColor(0xff740005)], null, SKShaderTileMode.Clamp))
                using (var paint = new SKPaint { IsAntialias = true, Shader = red })
                {
                    canvas.DrawPath(cross, paint);
                    Caption(canvas, "ПРОМАХ!", x, y, w - 24, 79, bold: true, outline: 10, border: SKColors.DarkRed);
                }
                break;
            case OsuTexture.personalbest:
                Caption(canvas, "Личный", x, h * .25f, w - 32, 63, bold: true, outline: 10, border: SKColors.DarkOrange);
                Caption(canvas, "рекорд!", x, h * .72f, w - 32, 63, bold: true, outline: 10, border: SKColors.DarkOrange);
                break;
            case OsuTexture.failed:
                Caption(canvas, "Неудача!", x, y, w - 55, h - 58, bold: true, colour: SKColors.Red, outline: 15);
                break;
            case OsuTexture.cleared:
                Caption(canvas, "ТРЕК", x, h * .32f, w * .68f, h * .24f, -.024f, true, outline: 34);
                Caption(canvas, "ПРОЙДЕН!", x, h * .64f, w * .91f, h * .24f, .024f, true, outline: 34);
                break;
            case OsuTexture.spinner_clear:
            case OsuTexture.spinner_spin:
                bool clear = id == OsuTexture.spinner_clear;
                Caption(canvas, clear ? "ГОТОВО!" : "КРУТИ!", x, y, w - 91, h - 120, bold: true,
                    colour: clear ? SKColors.DarkOrange : SKColors.Tomato, outline: 26, border: SKColors.White);
                break;
            case OsuTexture.countdown_ready:
            case OsuTexture.countdown_go:
                Caption(canvas, id == OsuTexture.countdown_ready ? "ГОТОВЫ?" : "СТАРТ!", x, y, w - 72, h - 68, bold: true,
                    outline: 14, border: SKColors.SkyBlue);
                break;
            case OsuTexture.stream_changing_up:
            case OsuTexture.stream_changing_down:
                bool up = id == OsuTexture.stream_changing_up;
                Caption(canvas, "УРОВЕНЬ", x, h * .32f, w - 50, h * .32f, bold: true, colour: SKColors.DeepSkyBlue, outline: 15);
                Caption(canvas, up ? "ВЫШЕ!" : "НИЖЕ!", x, h * .70f, w - 96, h * .32f, bold: true,
                    colour: up ? SKColors.Orange : SKColors.HotPink, outline: 15);
                break;
        }
    }
}
