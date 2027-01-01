using System;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Osuld;
using osum.Graphics.Renderers;
using osum.Graphics.Sprites;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

// Passive indicators. The original backing plate owns all input, including
// the press-and-hold preview. Selection only happens on the next screen.
internal sealed class SongDifficultyStrip : pDrawable
{
    private const float pitch = 12, right = 8, centreY = 46;
    private const int singleLine = 16, maxSlots = 40;
    private readonly Song song;
    private readonly SKPaint paint = new() { IsAntialias = true };
    private readonly int columns, count;
    private readonly string extra;

    internal SongDifficultyStrip(Song song, float depth)
    {
        this.song = song;
        DrawDepth = depth;
        Field = FieldTypes.Standard;
        Origin = OriginTypes.TopLeft;
        int slots = Math.Min(song.Count, maxSlots);
        columns = slots <= singleLine ? slots : (slots + 1) / 2;
        Scale = new Vector2(columns * pitch, slots <= singleLine ? 12 : 25);
        count = song.Count > maxSlots ? maxSlots - 3 : slots;
        if (count < song.Count)
        {
            extra = "+" + (song.Count - count);
            paint.Typeface = NativeTextRendererDesktop.Medium;
            paint.TextAlign = SKTextAlign.Center;
            paint.TextSize = 12;
            paint.TextSize *= Math.Min(1, (pitch * 3 - 2) / paint.MeasureText(extra));
        }
        AlwaysDraw = true;
        Alpha = 1;
    }

    internal void Layout(pText artist)
    {
        Offset = new Vector2(GameBase.BaseSize.X - right - Scale.X, centreY - Scale.Y / 2);
        artist.Fit(Offset.X - artist.Offset.X - 10, 40);
    }

    public override bool Draw()
    {
        if (!base.Draw()) return false;
        var canvas = GL.Canvas;
        canvas.Save();
        canvas.Translate(FieldPosition.X, FieldPosition.Y);
        canvas.Scale(GameBase.BaseToNativeRatioAligned);
        var colours = song.Colours;
        var alpha = AlphaAppliedColour.A;
        for (int i = 0; i < count; i++)
        {
            float x = pitch * (i % columns + .5f);
            float y = pitch / 2;
            if (i >= columns)
            {
                if (extra == null && count % 2 != 0) x += pitch;
                y += 13;
            }
            var colour = colours[i];
            // Lift the gap behind dark rings so even a black rating is
            // legible over the original black panel.
            float light = (colour.Red + 2 * colour.Green + colour.Blue) / 4f;
            float contrast = Math.Clamp((95 - light) / 75, 0, 1);
            if (contrast > 0)
            {
                paint.Color = new SKColor(191, 212, 229, (byte)(190 * contrast * alpha));
                paint.Style = SKPaintStyle.Fill;
                canvas.DrawCircle(x, y, 4.9f, paint);
            }
            paint.Color = colour.WithAlpha((byte)(255 * alpha));
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1.05f;
            canvas.DrawCircle(x, y, 4.2f, paint);
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawCircle(x, y, 2.4f, paint);
        }
        if (extra != null)
        {
            paint.Color = new SKColor(208, 221, 231, (byte)(255 * alpha));
            canvas.DrawText(extra, Scale.X - pitch * 1.5f, 23, paint);
        }
        canvas.Restore();
        return true;
    }

    public override void Dispose()
    {
        paint.Dispose();
        base.Dispose();
    }
}
