using System;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Osuld;
using osum.Graphics;
using osum.Graphics.Sprites;
using osum.Helpers;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

// The game skin supplies one sloping silhouette for the whole song footer.
// Recolour its blank segment once, retaining the original alpha at every
// pixel. There is no separate edge to round as the window changes size.
internal sealed class ModRibbon : pDrawable
{
    internal enum Action { Mods, Reset, Done }
    internal enum Segment { None, Mods, Ranking, Autoplay }
    internal const float RankingEdge = 435;
    // Position of the first orange texel in the skin's 960-unit atlas.
    private const float joinX = 730.5f, joinY = 16.75f, autoplayX = 1054.25f, angle = -.0237f;
    private const float iconY = 27.3f;
    private readonly pSprite footer;
    private readonly pTexture original, coloured;
    private readonly Action kind;
    private readonly SKPaint ink = ModGlyph.Ink();
    private readonly SKPaint fill = new() { IsAntialias = true };
    private readonly SKPaint light = new();
    private readonly SKPath glint = SKPath.ParseSvgPathData("M-460 58L0 22V31L-325 62Z M-193 58L0 38V59H-193Z");
    private float hover;
    internal bool Pointed { get; set; }

    internal ModRibbon(Action kind, pSprite footer = null)
    {
        this.kind = kind;
        this.footer = footer;
        Field = FieldTypes.StandardSnapBottomRight;
        DrawDepth = .982f;
        AlwaysDraw = true;
        Alpha = 1;
        HandleClickOnUp = true;
        var colours = kind switch
        {
            Action.Reset => new[] { new SKColor(0xffed9200), new SKColor(0xffffb000) },
            Action.Done => new[] { new SKColor(0xff0575ee), new SKColor(0xff00acff) },
            _ => new[] { new SKColor(0xff579d00), new SKColor(0xff8ed400) }
        };
        using var wash = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 54),
            colours, null, SKShaderTileMode.Clamp);
        fill.Shader = wash;
        uint glow = kind switch { Action.Reset => 0xffffe100, Action.Done => 0xff00f5ff, _ => 0xffd0fa00 };
        using var halo = SKShader.CreateRadialGradient(SKPoint.Empty, 77,
            [new SKColor(glow), new SKColor(glow & 0x00ffffff)], null, SKShaderTileMode.Clamp);
        light.Shader = halo;
        if (footer != null)
        {
            ink.FilterQuality = SKFilterQuality.Low;
            original = footer.Texture;
            coloured = ColourFooter(original);
        }
    }

    // Match the native artwork's raster density and bilinear filtering, even
    // when the width of the green segment changes during a window resize.
    private static readonly (SKImage Image, SKRect Bounds) label = RenderLabel();

    private static (SKImage, SKRect) RenderLabel()
    {
        const float density = 3;
        const float em = 62.74f * 2; // songselect_footer.psd at 2x
        const float scale = em / 1000;
        const float capHeight = .674f * em;
        const float gap = 25; // from ring centre to the right edge of the word
        var bounds = ModGlyph.ModsLabel.Bounds;
        int width = (int)MathF.Ceiling(bounds.Width * scale) + 2;
        int height = (int)MathF.Ceiling(bounds.Height * scale) + 2;
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Translate(1 - bounds.Left * scale, 1 - bounds.Top * scale);
        surface.Canvas.Scale(scale);
        surface.Canvas.DrawPath(ModGlyph.ModsLabel, white);

        // Align the capital to the ring, leaving a transparent texel for filtering.
        var rect = SKRect.Create(-gap - (bounds.Width * scale + 1) / density,
            (capHeight / 2 + bounds.Top * scale - 1) / density, width / density, height / density);
        return (surface.Snapshot(), rect);
    }

    private pTexture ColourFooter(pTexture skin)
    {
        var atlas = skin.TextureGl;
        float sx = (float)atlas.Image.Width / atlas.TextureWidth;
        float sy = (float)atlas.Image.Height / atlas.TextureHeight;
        var source = SKRect.Create(skin.X * sx, skin.Y * sy, skin.Width * sx, skin.Height * sy);
        using var surface = SKSurface.Create(new SKImageInfo(skin.Width * 2, skin.Height * 2));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.DrawImage(atlas.Image, source, SKRect.Create(skin.Width * 2, skin.Height * 2));
        canvas.Scale(2);
        canvas.Translate(joinX, joinY);
        canvas.RotateRadians(angle);
        canvas.Scale(1 / GameBase.SpriteToBaseRatio);
        // SrcATop preserves the destination's antialiasing and the gaps
        // above the edge. Ranking and Autoplay retain their original pixels.
        fill.BlendMode = light.BlendMode = ink.BlendMode = SKBlendMode.SrcATop;
        canvas.ClipRect(SKRect.Create(-520, -10, 520, 90), SKClipOperation.Intersect, true);
        canvas.DrawRect(-520, -10, 521, 90, fill);
        canvas.Save();
        canvas.Translate(-55, iconY);
        canvas.DrawRect(-80, -80, 160, 160, light);
        canvas.Restore();
        ink.Color = SKColors.White.WithAlpha(36);
        canvas.DrawPath(glint, ink);
        ink.BlendMode = SKBlendMode.SrcOver;
        return pTexture.FromImage(surface.Snapshot(), .5f);
    }

    internal void UseMods(bool show)
    {
        var skin = show ? coloured : original;
        if (footer.Texture != skin) footer.Texture = skin;
        Bypass = !show;
        Pointed = false;
    }

    internal Segment HitSegment(Vector2 point)
    {
        if (Bypass || footer.Alpha <= 0 || footer.FieldScale.X <= 0 || footer.FieldScale.Y <= 0 ||
            point.X < 77 * GameBase.InputToFixedWidthAlign) return Segment.None;
        // Invert the sprite's real transform, including the animated entrance.
        var delta = point * GameBase.BaseToNativeRatio - footer.FieldPosition;
        float c = MathF.Cos(footer.Rotation), s = MathF.Sin(footer.Rotation);
        float x = footer.OriginVector.X + (c * delta.X + s * delta.Y) / footer.FieldScale.X;
        float y = footer.OriginVector.Y + (c * delta.Y - s * delta.X) / footer.FieldScale.Y;
        float slope = MathF.Tan(angle);
        if (y < joinY + (x - joinX) * slope || y > original.Height || x < 0 || x > original.Width)
            return Segment.None;
        float along = x + (y - joinY) * slope;
        return along < joinX ? Segment.Mods : along < autoplayX ? Segment.Ranking : Segment.Autoplay;
    }

    protected override bool checkHover(Vector2 point)
    {
        if (kind == Action.Mods || Bypass) return false;
        float fromRight = GameBase.BaseSize.X - point.X / GameBase.InputToFixedWidthAlign;
        float fromBottom = GameBase.BaseSize.Y - point.Y / GameBase.InputToFixedWidthAlign;
        return fromBottom >= 0 && fromBottom <= 61 - fromRight * .023f &&
               (kind == Action.Done ? fromRight is >= 0 and <= 220 : fromRight is > 220 and <= RankingEdge);
    }

    public override void Update()
    {
        hover += ((IsHovering || Pointed ? 1 : 0) - hover) * (1 - MathF.Exp(-(float)Clock.ElapsedMilliseconds / 60));
        base.Update();
    }

    public override bool Draw()
    {
        if (!base.Draw()) return false;
        var canvas = GL.Canvas;
        var origin = footer?.FieldPosition ?? FieldPosition;
        canvas.Save();
        canvas.Translate(origin.X, origin.Y);
        float x = kind == Action.Mods ? -(GameBase.BaseSize.X - RankingEdge - 77) / 2 + 52 : -42;
        float y = kind == Action.Mods ? iconY : kind == Action.Reset ? 26 : 28;
        if (kind == Action.Mods)
        {
            // The original sprite rounds odd-size origins to an even texel.
            // Use its real transform for the lettering and animated icon.
            canvas.RotateRadians(footer.Rotation);
            canvas.Scale(footer.FieldScale.X, footer.FieldScale.Y);
            canvas.Translate(joinX - footer.OriginVector.X, joinY - footer.OriginVector.Y);
            canvas.RotateRadians(angle);
            canvas.Scale(1 / GameBase.SpriteToBaseRatio);
            if (hover > .01f)
            {
                ink.Style = SKPaintStyle.Fill;
                ink.Color = SKColors.White.WithAlpha((byte)(hover * 52));
                canvas.DrawCircle(x, y, 20, ink);
            }
        }
        else
        {
            canvas.RotateRadians(angle);
            canvas.Scale(GameBase.BaseToNativeRatioAligned);
            canvas.Translate(kind == Action.Reset ? -218.8f : 2, -61.5f);
            DrawActionBand(canvas);
        }
        ink.Style = SKPaintStyle.Stroke;
        ink.Color = SKColors.White;
        ink.StrokeWidth = 2.25f;
        canvas.DrawCircle(x, y, 14.5f, ink);
        canvas.Translate(x, y);
        if (kind == Action.Mods)
            canvas.DrawImage(label.Image, label.Bounds, ink);
        float iconScale = kind == Action.Mods ? .75f : .8f;
        canvas.Scale(iconScale * (1 + hover * .1f));
        canvas.Translate(-16, -16);
        ink.StrokeWidth = kind == Action.Mods ? 2.45f : 3.2f;
        canvas.DrawPath(kind == Action.Mods ? ModGlyph.Faders : kind == Action.Reset ? ModGlyph.Undo : ModGlyph.Check, ink);
        canvas.Restore();
        return true;
    }

    private void DrawActionBand(SKCanvas canvas)
    {
        float width = kind == Action.Reset ? 216.5f : 222;
        if (kind == Action.Reset)
        {
            ink.Style = SKPaintStyle.Fill;
            ink.Color = new SKColor(0xff363636);
            canvas.DrawRect(-GameBase.BaseSize.X, 0, GameBase.BaseSize.X, 75, ink);
        }
        canvas.ClipRect(SKRect.Create(-width, 0, width + .25f, 76), SKClipOperation.Intersect, true);
        canvas.DrawRect(-width, 0, width + .5f, 76, fill);
        canvas.Save();
        canvas.Translate(-42, kind == Action.Reset ? 26 : 28);
        canvas.DrawRect(-80, -80, 160, 160, light);
        canvas.Restore();
        ink.Style = SKPaintStyle.Fill;
        ink.Color = SKColors.White.WithAlpha(36);
        canvas.DrawPath(glint, ink);
        ink.Color = SKColors.White.WithAlpha((byte)(hover * 52));
        if (hover > .01f) canvas.DrawRect(-width, 0, width, 76, ink);
    }

    public override void Dispose()
    {
        coloured?.Dispose();
        ink.Dispose();
        fill.Dispose();
        light.Dispose();
        glint.Dispose();
        base.Dispose();
    }
}
