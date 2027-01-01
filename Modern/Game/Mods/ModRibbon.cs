using System;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Osuld;
using osum.Graphics.Sprites;
using osum.Helpers;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

// Draw in the existing footer's coordinate system so all three segments
// enter and leave at exactly the same angle and velocity.
internal sealed class ModRibbon : pDrawable
{
    internal enum Action { Mods, Reset, Done }
    internal const float RankingEdge = 435;
    private readonly pSprite footer;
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
        float w = GameBase.BaseSize.X;
        var origin = footer?.FieldPosition ?? FieldPosition;
        canvas.Save();
        canvas.Translate(origin.X, origin.Y);
        canvas.RotateRadians((footer?.Rotation ?? 0) - .0235f);
        canvas.Scale(GameBase.BaseToNativeRatioAligned);
        canvas.Translate(0, -61.5f);
        float right = kind == Action.Mods ? -434.7f : kind == Action.Reset ? -218.8f : 2;
        float width = kind == Action.Mods ? w - 415 : kind == Action.Reset ? 216.5f : 222;
        canvas.Translate(right, 0);
        if (kind == Action.Reset)
        {
            ink.Style = SKPaintStyle.Fill;
            ink.Color = new SKColor(0xff363636);
            canvas.DrawRect(-w, 0, w, 75, ink);
        }
        canvas.ClipRect(SKRect.Create(-width, 0, width + .25f, 76), SKClipOperation.Intersect, true);
        canvas.DrawRect(-width, 0, width + .5f, 76, fill);
        float x = kind == Action.Mods ? -(w - RankingEdge - 77) / 2 + 52 : -42;
        float y = kind == Action.Mods ? 24 : kind == Action.Reset ? 26 : 28;
        canvas.Save();
        canvas.Translate(x, y);
        canvas.DrawRect(-80, -80, 160, 160, light);
        canvas.Restore();
        ink.Style = SKPaintStyle.Fill;
        ink.Color = SKColors.White.WithAlpha(36);
        canvas.DrawPath(glint, ink);
        ink.Color = SKColors.White.WithAlpha((byte)(hover * 52));
        if (hover > .01f) canvas.DrawRect(-width, 0, width, 76, ink);
        ink.Style = SKPaintStyle.Stroke;
        ink.Color = SKColors.White;
        ink.StrokeWidth = 2.25f;
        canvas.DrawCircle(x, y, 14.5f, ink);
        if (kind == Action.Mods)
        {
            ink.StrokeWidth = 3.1f;
            canvas.Save();
            canvas.Translate(x - 109, y - 14);
            canvas.DrawPath(ModGlyph.Wordmark, ink);
            canvas.Restore();
        }
        canvas.Translate(x, y);
        float iconScale = kind == Action.Mods ? .75f : .8f;
        canvas.Scale(iconScale * (1 + hover * .1f));
        canvas.Translate(-16, -16);
        ink.StrokeWidth = kind == Action.Mods ? 2.45f : 3.2f;
        canvas.DrawPath(kind == Action.Mods ? ModGlyph.Faders : kind == Action.Reset ? ModGlyph.Undo : ModGlyph.Check, ink);
        canvas.Restore();
        return true;
    }

    public override void Dispose()
    {
        ink.Dispose();
        fill.Dispose();
        light.Dispose();
        glint.Dispose();
        base.Dispose();
    }
}
