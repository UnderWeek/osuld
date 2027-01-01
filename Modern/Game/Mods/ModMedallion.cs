using System;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using Osuld;
using osum.Graphics;
using osum.Graphics.Renderers;
using osum.Graphics.Sprites;
using osum.Helpers;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

// Use actual hit-circle sprites from the active skin. Only the small
// pictograms and the physical key labels are drawn over them.
internal sealed class ModMedallion : pSprite
{
    private readonly SKPaint ink = ModGlyph.Ink();
    private readonly SKPaint letter = new() { IsAntialias = true, Typeface = NativeTextRendererDesktop.Medium,
        TextAlign = SKTextAlign.Center };
    private readonly float diameter;
    private readonly Vector2 cell;
    private readonly PlayMods mod;
    private readonly string key;
    private readonly bool shift;
    private readonly SKColor accent;
    private float focus, lit;
    private int changed = -1000;
    internal bool Focused;
    internal bool Active { get; private set; }
    internal int EnterAt = -1000;

    internal static int ColourFor(PlayMods mod) => mod switch
    {
        PlayMods.NF or PlayMods.EZ or PlayMods.HT => 1,
        PlayMods.HR or PlayMods.SD or PlayMods.PF or PlayMods.DT or PlayMods.NC or PlayMods.HD or PlayMods.FL => 0,
        _ => 2
    };

    internal ModMedallion(PlayMods mod, Vector2 position, float diameter, Vector2 cell, string shortcut)
        : base(TextureManager.Load(OsuTexture.hitcircle0 + ColourFor(mod)), position)
    {
        this.mod = mod;
        this.diameter = diameter;
        this.cell = cell;
        shift = shortcut.Length > 1;
        key = shortcut[^1..];
        Origin = OriginTypes.Centre;
        ExactCoordinates = false;
        DrawDepth = .65f;
        HandleClickOnUp = true;
        accent = ColourFor(mod) switch
        {
            1 => new SKColor(0xff32daff), 0 => new SKColor(0xffff529f), _ => new SKColor(0xffffa641)
        };
    }

    internal void SetActive(bool value, bool animate)
    {
        if (value == Active) return;
        Active = value;
        if (animate) changed = Clock.ModeTime;
        else lit = value ? 1 : 0;
    }

    internal bool Contains(Vector2 p)
    {
        Vector2 centre = Position * GameBase.InputToFixedWidthAlign;
        Vector2 delta = (p - centre) / GameBase.InputToFixedWidthAlign;
        return Math.Abs(delta.X) < cell.X * .49f && Math.Abs(delta.Y - 9) < cell.Y * .49f;
    }

    protected override bool checkHover(Vector2 point) => !Bypass && Contains(point);

    public override void Update()
    {
        float t = 1 - MathF.Exp(-(float)Clock.ElapsedMilliseconds / 60);
        focus += ((Focused ? 1 : 0) - focus) * t;
        lit += ((Active ? 1 : 0) - lit) * t;
        float age = Math.Clamp((Clock.ModeTime - EnterAt) / 230f, 0, 1);
        float intro = 1 + 2.4f * MathF.Pow(age - 1, 3) + 1.4f * (age - 1) * (age - 1);
        float tap = Math.Clamp((Clock.ModeTime - changed) / 240f, 0, 1);
        float pulse = MathF.Sin(tap * MathF.PI) * .14f;
        ScaleScalar = diameter / TextureWidth / GameBase.SpriteToBaseRatio *
            (.3f + .7f * intro) * (1 + focus * .055f + lit * .075f + pulse);
        float brightness = Math.Min(1, .7f + .17f * focus + .32f * lit);
        Colour = new Color4(brightness, brightness, brightness, 1f);
        Alpha = Math.Clamp(age * 2.5f, 0, 1);
        base.Update();
    }

    public override bool Draw()
    {
        if (!base.Draw()) return false;
        var canvas = GL.Canvas;
        canvas.Save();
        canvas.Translate(FieldPosition.X, FieldPosition.Y);
        canvas.Scale(TextureWidth * FieldScale.X / 56);
        byte opacity = (byte)(Alpha * 255);
        if (lit > .01f || focus > .01f)
        {
            ink.Style = SKPaintStyle.Stroke;
            ink.StrokeWidth = 1.5f;
            ink.Color = accent.WithAlpha((byte)(Math.Max(focus * .52f, lit) * opacity));
            canvas.DrawCircle(0, 0, 28.5f, ink);
        }
        canvas.Save();
        canvas.Translate(-16, -16);
        canvas.Translate(0, 1.5f);
        ModGlyph.Icon(canvas, ink, mod, new SKColor(0, 0, 0, (byte)(opacity * .4f)));
        canvas.Translate(0, -1.5f);
        ModGlyph.Icon(canvas, ink, mod, SKColors.White.WithAlpha(opacity));
        canvas.Restore();
        if (!GameHost.Mobile)
        {
            canvas.Translate(19, 17);
            float width = shift ? 26 : 18;
            ink.Style = SKPaintStyle.Fill;
            ink.Color = (Active ? SKColors.White : new SKColor(0xff151929)).WithAlpha(opacity);
            canvas.DrawRoundRect(SKRect.Create(-width / 2, -9, width, 18), 9, 9, ink);
            ink.Style = SKPaintStyle.Stroke;
            ink.StrokeWidth = 1.2f;
            ink.Color = (Active ? accent : SKColors.White).WithAlpha(opacity);
            canvas.DrawRoundRect(SKRect.Create(-width / 2, -9, width, 18), 9, 9, ink);
            letter.Color = (Active ? SKColors.Black : SKColors.White).WithAlpha(opacity);
            letter.TextSize = 10.5f;
            canvas.DrawText(key, shift ? 4 : 0, 3.8f, letter);
            if (shift)
            {
                ink.Color = letter.Color;
                ink.StrokeWidth = 1.5f;
                canvas.DrawLine(-6, -3.4f, -6, 3.4f, ink);
                canvas.DrawLine(-6, -3.4f, -8.7f, -.7f, ink);
                canvas.DrawLine(-6, -3.4f, -3.3f, -.7f, ink);
            }
        }
        if (Active)
        {
            if (!GameHost.Mobile) canvas.Translate(-19, -17);
            canvas.Translate(-19, -17);
            ink.Style = SKPaintStyle.Fill;
            ink.Color = SKColors.White.WithAlpha(opacity);
            canvas.DrawCircle(0, 0, 8, ink);
            canvas.Scale(.44f);
            canvas.Translate(-16, -16);
            ink.Style = SKPaintStyle.Stroke;
            ink.StrokeWidth = 4;
            ink.Color = new SKColor(0x282331u).WithAlpha(opacity);
            canvas.DrawPath(ModGlyph.Check, ink);
        }
        canvas.Restore();
        return true;
    }

    public override void Dispose()
    {
        ink.Dispose();
        letter.Dispose();
        base.Dispose();
    }
}
