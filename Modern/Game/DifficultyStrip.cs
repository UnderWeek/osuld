using System;
using OpenTK.Graphics;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

// Both sizes use the same ring, centre dot, highlight and rounded plate.
// Coordinates are relative to the centre of the strip, in base units.
internal static class DifficultyStrip
{
    internal static void Draw(SKCanvas canvas, SKPaint paint, Color4 tint, ReadOnlySpan<SKColor> colours,
                              int columns, float pitch, int selected, int hovered, float focus,
                              bool pressed = false, float pulse = 0)
    {
        int rows = (colours.Length + columns - 1) / columns;
        float width = columns * pitch, height = rows * pitch;
        float cell = pitch - Math.Min(2, pitch * .05f);
        float round = cell * .25f;
        float X(float index) => (index + .5f) * pitch - width / 2;
        float Y(int row) => (row + .5f) * pitch - height / 2;
        SKRect Tile(float column, int row) => SKRect.Create(X(column) - cell / 2, Y(row) - cell / 2, cell, cell);
        void Set(SKColor colour, float opacity = 1, float stroke = 0)
        {
            paint.Style = stroke > 0 ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
            paint.StrokeWidth = stroke;
            paint.Color = new SKColor((byte)(colour.Red * tint.R), (byte)(colour.Green * tint.G),
                (byte)(colour.Blue * tint.B), (byte)(255 * tint.A * opacity));
        }

        Set(new SKColor(0xff353d42), .93f);
        canvas.DrawRoundRect(SKRect.Create(-width / 2 - 1, -height / 2 - 1, width + 2, height + 2), round, round, paint);
        if (hovered >= 0 && hovered < colours.Length && hovered != selected)
        {
            Set(SKColors.White, .12f);
            canvas.DrawRoundRect(Tile(hovered % columns, hovered / columns), round, round, paint);
        }
        var active = Tile(focus % columns, selected / columns);
        Set(new SKColor(0xff20272c));
        canvas.DrawRoundRect(active, round, round, paint);
        for (int i = 0; i < colours.Length; i++)
        {
            float x = X(i % columns), y = Y(i / columns);
            float strength = i == selected || i == hovered ? 1 : (pitch < 30 ? .88f : .65f) * (1 - pulse);
            float scale = i == selected ? 1 + .26f * MathF.Sin(pulse * MathF.PI) : 1;
            float radius = cell * scale;
            Set(colours[i], strength, Math.Max(1, cell * .056f));
            canvas.DrawCircle(x, y, radius * .28f, paint);
            Set(colours[i], strength);
            canvas.DrawCircle(x, y, radius * .16f, paint);
        }
        Set(pressed || hovered == selected ? SKColors.White : new SKColor(0xffa5cbda), 1, Math.Max(1, cell * .055f));
        canvas.DrawRoundRect(active, round, round, paint);
    }
}
