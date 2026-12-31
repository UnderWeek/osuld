using System;
using System.Collections.Generic;
using System.Drawing;
using OpenTK;
using osum.Graphics.Primitives;
using SkiaSharp;

namespace osum.Graphics.Renderers;

internal sealed class SliderTrackRenderer : IDisposable
{
    public void Initialize() { }
    public void Dispose() { }

    internal void Draw(TextureGl texture, List<Line> lines, int end, Vector2 tip, Rectangle bounds, float radius, int colour)
    {
        if (lines.Count == 0) return;
        float ratio = GameBase.BaseToNativeRatioAligned;
        SKPoint Screen(Vector2 point)
        {
            var p = (point + GameBase.GamefieldOffsetVector1) * ratio;
            return new SKPoint(p.X - bounds.X, p.Y - bounds.Y);
        }

        var path = texture.Path ??= new SKPath();
        path.Rewind();
        path.MoveTo(Screen(lines[0].p1));
        for (int i = 0; i <= end; i++) path.LineTo(Screen(lines[i].p2));
        path.LineTo(Screen(tip));
        texture.Radius = radius * ratio;
        var c = TextureManager.DefaultColours[Math.Max(0, colour) % TextureManager.DefaultColours.Length];
        texture.Body = new SKColor((byte)(c.R*145), (byte)(c.G*145), (byte)(c.B*145));
    }
}
