using System;
using System.Linq;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Osuld;
using osum.Graphics;
using osum.Graphics.Sprites;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

internal sealed class ActiveMods : pDrawable
{
    private readonly pTexture[] discs = [TextureManager.Load(OsuTexture.hitcircle0),
        TextureManager.Load(OsuTexture.hitcircle1), TextureManager.Load(OsuTexture.hitcircle2)];
    private readonly SKPaint ink = ModGlyph.Ink();
    private PlayMods[] icons = [];
    private const float pitch = 31;

    internal ActiveMods(Action edit)
    {
        ink.FilterQuality = SKFilterQuality.Medium;
        Field = FieldTypes.StandardSnapCentre;
        DrawDepth = .41f;
        AlwaysDraw = true;
        Alpha = 1;
        HandleClickOnUp = true;
        OnClick += (_, _) => edit();
    }

    internal void Bind(PlayMods mods, float circleSize)
    {
        icons = ModRules.Order.Where(m => mods.Has(m)).ToArray();
        Bypass = icons.Length == 0;
        Position = new Vector2(0, -circleSize / 2 - 28);
    }

    protected override bool checkHover(Vector2 point)
    {
        var local = (point - GameBase.BaseSizeHalf) / GameBase.InputToFixedWidthAlign - Position;
        return !Bypass && Alpha > 0 && Math.Abs(local.Y) <= 15 && Math.Abs(local.X) <= pitch * icons.Length * .5f;
    }

    public override bool Draw()
    {
        if (!base.Draw() || icons.Length == 0) return false;
        var canvas = GL.Canvas;
        canvas.Save();
        canvas.Translate(FieldPosition.X, FieldPosition.Y);
        canvas.Scale(GameBase.BaseToNativeRatioAligned);
        float x = -(icons.Length - 1) * pitch / 2;
        byte opacity = (byte)(255 * AlphaAppliedColour.A);
        foreach (var mod in icons)
        {
            var sprite = discs[ModMedallion.ColourFor(mod)];
            var atlas = sprite.TextureGl;
            float scale = (float)atlas.Image.Width / atlas.TextureWidth;
            var src = SKRect.Create(sprite.X * scale, sprite.Y * scale, sprite.Width * scale, sprite.Height * scale);
            ink.Style = SKPaintStyle.Fill;
            ink.Color = SKColors.White.WithAlpha(opacity);
            canvas.DrawImage(atlas.Image, src, SKRect.Create(x - 14, -14, 28, 28), ink);
            canvas.Save();
            canvas.Translate(x - 8.5f, -8.5f);
            canvas.Scale(17f / 32);
            ModGlyph.Icon(canvas, ink, mod, SKColors.White.WithAlpha(opacity));
            canvas.Restore();
            x += pitch;
        }
        canvas.Restore();
        return true;
    }

    public override void Dispose()
    {
        ink.Dispose();
        foreach (var disc in discs) disc.Dispose();
        base.Dispose();
    }
}
