using System;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Osuld;
using osum.Graphics.Sprites;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

// Passive indicators. The original backing plate owns all input, including
// the press-and-hold preview. Selection only happens on the next screen.
internal sealed class SongDifficultyStrip : pDrawable
{
    private const float pitch = 12, right = 8, centreY = 46;
    private const int perLine = 16;
    private readonly Song song;
    private readonly SKPaint paint = new() { IsAntialias = true };

    internal SongDifficultyStrip(Song song, float depth)
    {
        this.song = song;
        DrawDepth = depth;
        Field = FieldTypes.Standard;
        Origin = OriginTypes.TopLeft;
        AlwaysDraw = true;
        Alpha = 1;
    }

    internal override void UpdateFieldPosition()
    {
        Offset = new Vector2(GameBase.BaseSize.X - right - pitch * Math.Min(perLine, song.Count), centreY - pitch / 2);
        base.UpdateFieldPosition();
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
        int count = Math.Min(colours.Length, perLine * 2);
        for (int i = 0; i < count; i++)
        {
            float x = pitch * (i % perLine + .5f);
            float y = count <= perLine ? pitch / 2 : i < perLine ? -1 : pitch;
            var colour = colours[i];
            paint.Color = colour.WithAlpha((byte)(255 * alpha));
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1.05f;
            canvas.DrawCircle(x, y, 4.2f, paint);
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawCircle(x, y, 2.4f, paint);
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
