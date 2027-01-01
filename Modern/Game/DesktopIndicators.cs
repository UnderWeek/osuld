using System;
using OpenTK;
using OpenTK.Graphics;
using osum;
using osum.GameModes;
using osum.GameModes.Options;
using osum.GameModes.Play;
using osum.GameModes.SongSelect;
using osum.Graphics;
using osum.Graphics.Sprites;
using osum.Helpers;

namespace Osuld;

// These are ordinary stream sprites. They share the game's resolution,
// transitions and skin, and never register a pointer or keyboard handler.
internal sealed class DesktopIndicators
{
    private static DesktopSettings Settings => GameHost.Controls;
    private Counter counter;
    private ShortcutDisplay feedback;
    private bool clicks;
    private int changedAt = -1500;

    internal void ShowVolume()
    {
        clicks = false;
        changedAt = Settings.ShowVolume && Director.CurrentMode is not Options { MasterVisible: true }
            ? Clock.Time : Clock.Time - 1500;
    }

    internal void ShowClicks()
    {
        clicks = true;
        changedAt = Clock.Time;
    }

    internal void Update(double rate)
    {
        bool cinema = Director.CurrentMode is Player { Cinema: true };
        if (cinema) rate = 0;
        if (Settings.ShowFps && rate > 0) counter ??= new Counter();
        counter?.Update(rate);

        int age = cinema ? -1 : Clock.Time - changedAt;
        if (age is >= 0 and < 1150) feedback ??= new ShortcutDisplay();
        feedback?.Update(age, clicks);
    }

    private static T Register<T>(T sprite) where T : pDrawable
    {
        sprite.DimImmune = true;
        sprite.ExactCoordinates = false;
        GameBase.MainSpriteManager.Add(sprite);
        return sprite;
    }

    private static pSprite Plate(Color4 colour, float depth = .90f) =>
        Register(new pSprite(TextureManager.Load(OsuTexture.sliderbar), Vector2.Zero)
            { Colour = colour, DrawDepth = depth });

    private static pSpriteText Number() => Register(new pSpriteText("0", "score", 1,
        FieldTypes.Standard, OriginTypes.CentreRight, ClockTypes.Game, Vector2.Zero, .93f, true, Color4.White)
        { TextConstantSpacing = true });

    private static pText Label(string text, int size) =>
        Register(new pText(text, size, Vector2.Zero, .93f, true, Color4.White)
            { Origin = OriginTypes.CentreLeft, TextShadow = true });

    private static void Place(pSprite sprite, Vector2 topLeft, float width, float height, float alpha)
    {
        sprite.Position = topLeft;
        sprite.Scale = new Vector2(width / sprite.TextureWidth, height / sprite.TextureHeight) / GameBase.SpriteToBaseRatio;
        sprite.Alpha = alpha;
    }

    private sealed class Counter
    {
        private readonly pSprite backing = Plate(new Color4(31, 34, 41, 255));
        private readonly pSpriteText frames = Number(), interval = Number();
        private readonly pText fps = Label("FPS", 11), ms = Label("ms", 11);

        internal void Update(double rate)
        {
            bool visible = Settings.ShowFps && rate > 0;
            bool detailed = visible && Settings.ShowFrameTime;
            frames.Alpha = fps.Alpha = visible ? 1 : 0;
            interval.Alpha = ms.Alpha = detailed ? 1 : 0;
            if (!visible) { backing.Alpha = 0; return; }

            int value = Math.Clamp((int)Math.Round(rate), 1, 9999);
            float scale = Settings.CounterSize / 100f;
            float digitEdge = value >= 1000 ? 50 : value >= 100 ? 40 : 30;
            var corner = Settings.CounterCorner;
            bool automaticPicker = corner == CounterPosition.Automatic && Director.CurrentMode is SongSelectMode;
            bool list = automaticPicker && Director.CurrentMode is SongSelectMode { Browsing: true };
            bool mods = automaticPicker && Director.CurrentMode is SongSelectMode { ModsOpen: true };
            // The original banner has a gap between the two captions. Use
            // it when a narrow window leaves too little room on the right.
            float maxWidth = detailed ? 141 : 80;
            bool inGap = mods || list && GameBase.BaseSize.X - maxWidth * scale < 644;
            if (inGap) scale = Math.Min(scale, (mods ? 122 : 156) / maxWidth);
            float width = (digitEdge + (detailed ? 91 : 30)) * scale, height = 21 * scale;
            bool left = corner is CounterPosition.TopLeft or CounterPosition.BottomLeft;
            bool top = corner is CounterPosition.TopLeft or CounterPosition.TopRight;
            float x = left ? 6 : GameBase.BaseSize.X - width - 6;
            float y = top ? 6 : GameBase.BaseSize.Y - height - 7;
            if (automaticPicker) y = list ? 4 : 68;
            if (corner == CounterPosition.Automatic && Director.CurrentMode is Options) y = 60;
            if (inGap) { x = (mods ? 338 : 388) - width / 2; y = 22 - height / 2; }
            Place(backing, new Vector2(x, y), width, height, .9f);

            float middle = y + height / 2;
            frames.ShowInt(value);
            frames.Colour = rate >= 50 ? new Color4(184, 234, 0, 255) : new Color4(255, 125, 48, 255);
            frames.ScaleScalar = .43f * scale;
            frames.Position = new Vector2(x + digitEdge * scale, middle);
            fps.ScaleScalar = scale;
            fps.Position = new Vector2(x + (digitEdge + 4) * scale, middle);
            if (!detailed) return;
            interval.ShowDouble(Math.Round(1000d / rate, 1) + .00001, 1, 1, '\0');
            interval.Colour = new Color4(91, 214, 255, 255);
            interval.ScaleScalar = .36f * scale;
            interval.Position = new Vector2(x + (digitEdge + 66) * scale, middle);
            ms.ScaleScalar = scale;
            ms.Position = new Vector2(x + (digitEdge + 69) * scale, middle);
        }
    }

    private sealed class ShortcutDisplay
    {
        private readonly pSprite backing = Plate(new Color4(50, 50, 50, 255));
        private readonly pSprite fill = Plate(new Color4(97, 159, 0, 255), .91f);
        private readonly pText title = Label("", 16);
        private readonly pText status = Label("", 16);
        private readonly pSpriteText percent = Number();

        internal ShortcutDisplay()
        {
            fill.Additive = true;
            title.Fit(94, 21);
            status.Origin = OriginTypes.Centre;
            status.Fit(150, 21);
            percent.ScaleScalar = .45f;
        }

        internal void Update(int age, bool clicks)
        {
            if (age is < 0 or >= 1150 ||
                !clicks && (!Settings.ShowVolume || Director.CurrentMode is Options { MasterVisible: true }))
            {
                backing.Alpha = fill.Alpha = title.Alpha = percent.Alpha = status.Alpha = 0;
                return;
            }
            const float width = 168, height = 25;
            float opacity = Math.Clamp((1150 - age) / 250f, 0, 1);
            int level = Settings.MasterVolume;
            float margin = Director.CurrentMode is SongSelectMode { Browsing: false } ? 88 : 48;
            var position = new Vector2((GameBase.BaseSize.X - width) / 2, GameBase.BaseSize.Y - margin + 5 * (1 - opacity));
            Place(backing, position, width, height, opacity);
            if (clicks)
            {
                fill.Alpha = title.Alpha = percent.Alpha = 0;
                status.Text = Settings.MouseButtons
                    ? SongLibrary.T("Clicks enabled", "Клики включены")
                    : SongLibrary.T("Clicks disabled", "Клики отключены");
                status.Colour = Settings.MouseButtons ? Color4.GreenYellow : Color4.Orange;
                status.Position = position + new Vector2(width / 2, height / 2);
                status.Alpha = opacity;
                return;
            }
            status.Alpha = 0;
            Place(fill, position, width, height, opacity);
            fill.DrawWidth = (int)Math.Round(fill.TextureWidth * level / 100d);
            title.Text = level == 0 ? SongLibrary.T("Muted", "Без звука") : SongLibrary.T("Volume", "Громкость");
            title.Position = position + new Vector2(12, height / 2);
            percent.ShowInt(level, suffix: '%');
            percent.Position = position + new Vector2(width - 12, height / 2);
            title.Alpha = percent.Alpha = opacity;
        }
    }
}
