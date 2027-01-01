using System;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Osuld;
using osum.Graphics.Sprites;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

// One drawable per visible song. It moves and fades with the original panel.
internal sealed class SongDifficultyStrip : pDrawable
{
    private const int maxVisible = 40;
    private const float right = 7, centreY = 45;
    private readonly Song song;
    private readonly SKPaint paint = new() { IsAntialias = true };
    private readonly int count, rows, columns;
    private float pitch;
    private int hovered = -1;
    private int First => Math.Clamp(song.Index - count / 2, 0, song.Count - count);

    internal SongDifficultyStrip(Song song, float depth)
    {
        this.song = song;
        count = Math.Min(song.Count, maxVisible);
        rows = count <= 16 ? 1 : 2;
        columns = (count + rows - 1) / rows;
        DrawDepth = depth;
        Field = FieldTypes.Standard;
        Origin = OriginTypes.TopLeft;
        AlwaysDraw = true;
        Alpha = 1;
    }

    internal void Layout(pText artist)
    {
        float width = GameBase.BaseSize.X;
        pitch = Math.Min(27f / rows, width * .375f / columns);
        Scale = new Vector2(pitch * columns, pitch * rows);
        Offset = new Vector2(width - right - Scale.X, centreY - Scale.Y / 2);
        // Text bounds use the 640-wide input space, unlike sprite offsets.
        float room = (Offset.X - artist.Offset.X - 10) * GameBase.InputToFixedWidthAlign;
        artist.SetLineWidth(Math.Min(362, room));
        hovered = -1;
    }

    internal int IndexAt(Vector2 point)
    {
        if (Alpha <= 0 || Bypass) return -1;
        var local = point / GameBase.InputToFixedWidthAlign - Position - Offset;
        if (local.X < 0 || local.X >= Scale.X || local.Y < 0 || local.Y >= Scale.Y) return -1;
        int index = (int)(local.Y / pitch) * columns + (int)(local.X / pitch);
        return index < count ? First + index : -1;
    }

    internal void Hover(Vector2 point) => hovered = IndexAt(point);

    public override bool Draw()
    {
        if (!base.Draw()) return false;
        var canvas = GL.Canvas;
        canvas.Save();
        canvas.Translate(FieldPosition.X, FieldPosition.Y);
        canvas.Scale(GameBase.BaseToNativeRatioAligned);
        canvas.Translate(Scale.X / 2, Scale.Y / 2);
        int first = First;
        DifficultyStrip.Draw(canvas, paint, AlphaAppliedColour, song.Colours.AsSpan(first, count), columns, pitch,
            song.Index - first, hovered - first, song.Index - first);
        canvas.Restore();
        return true;
    }

    public override void Dispose()
    {
        paint.Dispose();
        base.Dispose();
    }
}
