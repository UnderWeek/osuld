using System;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using osum;
using SkiaSharp;

namespace Osuld;

// Render the darkness after playfield objects and before the original HUD.
// The shader is fixed in local coordinates; no per-frame texture allocation.
internal sealed class Flashlight : IDisposable
{
    private readonly SKPaint mask = new();
    private readonly SKPaint shade = new();
    private float radius = 160;
    private float trackingDarkness;
    internal float Radius => radius;

    internal Flashlight()
    {
        using var falloff = SKShader.CreateRadialGradient(SKPoint.Empty, 1,
            [SKColors.Black.WithAlpha(0), SKColors.Black.WithAlpha(0), SKColors.Black],
            [0f, .73f, 1f], SKShaderTileMode.Clamp);
        mask.Shader = falloff;
    }

    internal void Update(int combo, bool tracking, double elapsedMs)
    {
        float t = (float)(1 - Math.Exp(-Math.Max(0, elapsedMs) / 80));
        float target = combo >= 200 ? 80 : combo >= 100 ? 120 : 160;
        radius += (target - radius) * t;
        trackingDarkness += ((tracking ? 105 : 0) - trackingDarkness) * t;
    }

    internal void Draw(Vector2 point)
    {
        var canvas = GL.Canvas;
        if (canvas == null) return;
        var origin = GameBase.GamefieldToStandard(point) * GameBase.BaseToNativeRatio;
        canvas.Save();
        canvas.Translate(origin.X, origin.Y);
        canvas.Scale(radius * GameBase.PlayfieldToNativeRatio);
        canvas.DrawPaint(mask);
        if (trackingDarkness >= 1)
        {
            shade.Color = SKColors.Black.WithAlpha((byte)trackingDarkness);
            canvas.DrawPaint(shade);
        }
        canvas.Restore();
    }

    public void Dispose()
    {
        mask.Dispose();
        shade.Dispose();
    }
}
