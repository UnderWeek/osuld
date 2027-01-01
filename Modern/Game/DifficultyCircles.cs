using System;
using System.Globalization;
using System.Threading.Tasks;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using Osuld;
using Osuld.Library;
using osum.Graphics.Renderers;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.Input;
using osum.Input.Sources;
using SkiaSharp;

namespace osum.GameModes.SongSelect;

// One native drawable and three ordinary stream text sprites regardless of
// the number of charts. The same geometry drives drawing and hit testing.
internal sealed class DifficultyCircles : pDrawable
{
    private readonly pText name, rating, parameters;
    private readonly SKPaint paint = new() { IsAntialias = true };
    private readonly SKPath star = new();
    private readonly pSprite left, right;
    private Song song;
    private SKColor[] colours;
    private SKColor starColour, badgeColour;
    private int ratingGeneration;
    private int first, slots, pressed = -1, hovered = -1;
    private float focus, stripWidth, labelY, badgeLeft, badgeWidth, totalWidth, parameterWidth;
    private int launch = -1;

    internal float Pitch { get; private set; }
    internal int First => first;
    internal int VisibleCount => slots;

    internal DifficultyCircles(SpriteManager manager, pSprite left, pSprite right, Action<int> select)
    {
        this.left = left;
        this.right = right;
        DrawDepth = .4f;
        Field = FieldTypes.StandardSnapCentre;
        AlwaysDraw = true;
        Alpha = 1;
        Bypass = true;
        HandleClickOnUp = true;
        OnClick += (_, _) => { if (pressed >= 0) select(pressed); };
        manager.Add(this);

        name = Label(28);
        name.TextAlignment = TextAlignment.LeftFixed;
        name.TextBounds.X = 360;
        parameters = Label(19);
        parameters.Colour = new Color4(202, 217, 229, 255);
        parameters.TextShadow = true;
        rating = Label(22);

        pText Label(int size)
        {
            var text = new pText("", size, Vector2.Zero, .42f, true, Color4.White)
            {
                Origin = OriginTypes.Centre, Field = FieldTypes.StandardSnapCentre, Bypass = true
            };
            manager.Add(text);
            return text;
        }

        for (int i = 0; i < 10; i++)
        {
            float angle = i * MathF.PI / 5 - MathF.PI / 2;
            float radius = i % 2 == 0 ? 9.5f : 4.9f;
            float x = radius * MathF.Cos(angle), y = radius * MathF.Sin(angle);
            if (i == 0) star.MoveTo(x, y);
            else star.LineTo(x, y);
        }
        star.Close();
    }

    internal static string Parameters(MapEntry entry) => SongSelectMode.SelectedMods.Parameters(entry);

    internal void Bind(Song track)
    {
        bool changed = song != track;
        int generation = ++ratingGeneration;
        song = track;
        Bypass = name.Bypass = parameters.Bypass = rating.Bypass = song == null;
        pressed = hovered = launch = -1;
        if (song == null)
        {
            colours = null;
            first = slots = 0;
            left.Bypass = right.Bypass = false;
            left.Position.X = -180;
            right.Position.X = 180;
            left.ClickableMargin = right.ClickableMargin = 30;
            return;
        }
        if (changed)
        {
            colours = new SKColor[song.Count];
            for (int i = 0; i < colours.Length; i++)
                colours[i] = DifficultyColours.Ring(song.Set.Difficulties[i].StarRating);
            focus = song.Index;
            first = 0;
        }

        var entry = song.Set.Difficulties[song.Index];
        name.Text = entry.Version;
        parameters.Text = Parameters(entry);
        var mods = SongSelectMode.SelectedMods;
        uint mask = mods.RatingMask();
        SetStars(mask == 0 && !mods.Has(PlayMods.TP) ? entry.StarRating : null);
        if (mask != 0 && GameApp.CalculateModStars != null)
            _ = UpdateStars(entry, mask, generation);
    }

    private async Task UpdateStars(MapEntry entry, uint mask, int generation)
    {
        // Avoid decoding every chart when the player spins the wheel.
        await Task.Delay(75);
        if (generation != ratingGeneration) return;
        double? stars = await Task.Run(() => GameApp.CalculateModStars(entry, mask));
        if (generation == ratingGeneration) SetStars(stars);
    }

    private void SetStars(double? stars)
    {
        rating.Text = stars is { } value
            ? DifficultyColours.Display(value).ToString("0.00", CultureInfo.InvariantCulture) : "—";
        starColour = DifficultyColours.Text(stars);
        badgeColour = DifficultyColours.Ring(stars);
        rating.Colour = new Color4(starColour.Red, starColour.Green, starColour.Blue, 255);
        Layout();
    }

    internal void Layout()
    {
        if (song == null) return;
        float room = GameBase.BaseSize.X - 132;
        slots = Math.Min(song.Count, Math.Max(1, (int)(room / 38f)));
        Pitch = Math.Min(74, room / slots);
        stripWidth = Pitch * slots;
        // Don't move the targets under a pointer when choosing a visible chart.
        first = Math.Clamp(first, 0, song.Count - slots);
        if (song.Index < first || song.Index >= first + slots)
            first = Math.Clamp(song.Index - slots / 2, 0, song.Count - slots);
        focus = Math.Clamp(focus, first, first + slots - 1);

        left.Bypass = right.Bypass = song.Count == 1;
        left.ClickableMargin = right.ClickableMargin = 10;
        right.Position.X = stripWidth / 2 + 37;
        left.Position.X = -right.Position.X;

        labelY = Pitch / 2 + 38;
        float Measure(pText text, float width, float height)
        {
            text.Fit(width, height);
            return text.MeasureText().X * text.ScaleScalar / GameBase.BaseToNativeRatioAligned;
        }
        badgeWidth = 40 + Measure(rating, 78, 29);
        parameterWidth = Measure(parameters, GameBase.BaseSize.X - 80, 27);
        float nameWidth = Measure(name, GameBase.BaseSize.X - badgeWidth - 92, 40);
        totalWidth = badgeWidth + 12 + nameWidth;
        badgeLeft = -totalWidth / 2;
        rating.Position = new Vector2(badgeLeft + badgeWidth * .5f + 11, labelY);
        name.Position = new Vector2(badgeLeft + badgeWidth + 12 + nameWidth * .5f, labelY);
        parameters.Position = new Vector2(0, labelY + 33);
    }

    private float Centre(float index) => -stripWidth * .5f + (index - first + .5f) * Pitch;

    private int IndexAt(Vector2 point)
    {
        if (Bypass || song == null || launch >= 0) return -1;
        var pos = (point - GameBase.BaseSizeHalf) / GameBase.InputToFixedWidthAlign;
        if (Math.Abs(pos.X) <= totalWidth / 2 && Math.Abs(pos.Y - labelY) <= 21) return song.Index;
        if (Math.Abs(pos.X) <= parameterWidth / 2 && Math.Abs(pos.Y - parameters.Position.Y) <= 14) return song.Index;
        if (Math.Abs(pos.Y) > Pitch / 2 || pos.X < -stripWidth / 2 || pos.X >= stripWidth / 2) return -1;
        return first + Math.Min(slots - 1, (int)((pos.X + stripWidth / 2) / Pitch));
    }

    protected override bool checkHover(Vector2 point) => Alpha > 0 && IndexAt(point) >= 0;

    internal override void HandleOnDown(InputSource source, TrackingPoint point)
    {
        pressed = IndexAt(point.BasePosition);
        base.HandleOnDown(source, point);
    }

    internal override void HandleOnUp(InputSource source, TrackingPoint point)
    {
        if (pressed != IndexAt(point.BasePosition)) pressed = -1;
        base.HandleOnUp(source, point);
        pressed = -1;
    }

    internal void Hover(Vector2 point) => hovered = IndexAt(point);
    internal void Launch() => launch = Clock.ModeTime;

    public override void Update()
    {
        base.Update();
        if (Bypass) return;
        float t = 1 - MathF.Exp(-(float)Clock.ElapsedMilliseconds / 48);
        focus += (song.Index - focus) * t;
        if (Math.Abs(focus - song.Index) < .001f) focus = song.Index;
    }

    public override bool Draw()
    {
        if (!base.Draw() || song == null) return false;
        var canvas = GL.Canvas;
        canvas.Save();
        canvas.Translate(FieldPosition.X, FieldPosition.Y);
        canvas.Scale(GameBase.BaseToNativeRatioAligned);
        var tint = AlphaAppliedColour;
        void Set(SKColor colour, float opacity = 1, float stroke = 0)
        {
            paint.Style = stroke > 0 ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
            paint.StrokeWidth = stroke;
            paint.Color = new SKColor((byte)(colour.Red * tint.R), (byte)(colour.Green * tint.G),
                (byte)(colour.Blue * tint.B), (byte)(255 * tint.A * opacity));
        }
        float pulse = launch < 0 ? 0 : Math.Clamp((Clock.ModeTime - launch) / 800f, 0, 1);
        float cell = Pitch - 2;
        float round = cell * .25f;

        Set(new SKColor(0xff353d42), .93f);
        canvas.DrawRoundRect(SKRect.Create(-stripWidth / 2 - 1, -Pitch / 2 - 1, stripWidth + 2, Pitch + 2), round, round, paint);
        if (hovered >= first && hovered < first + slots && hovered != song.Index)
        {
            Set(SKColors.White, .12f);
            canvas.DrawRoundRect(SKRect.Create(Centre(hovered) - cell / 2, -cell / 2, cell, cell), round, round, paint);
        }
        var active = SKRect.Create(Centre(focus) - cell / 2, -cell / 2, cell, cell);
        Set(new SKColor(0xff20272c));
        canvas.DrawRoundRect(active, round, round, paint);
        for (int i = first; i < first + slots; i++)
        {
            float x = Centre(i);
            float strength = i == song.Index || i == hovered ? 1 : .65f * (1 - pulse);
            float scale = i == song.Index ? 1 + .26f * MathF.Sin(pulse * MathF.PI) : 1;
            float radius = cell * scale;
            Set(colours[i], strength, cell * .056f);
            canvas.DrawCircle(x, 0, radius * .28f, paint);
            Set(colours[i], strength);
            canvas.DrawCircle(x, 0, radius * .16f, paint);
        }
        Set(pressed == song.Index || hovered == song.Index ? SKColors.White : new SKColor(0xffa5cbda), 1, cell * .055f);
        canvas.DrawRoundRect(active, round, round, paint);

        Set(badgeColour);
        canvas.DrawRoundRect(SKRect.Create(badgeLeft, labelY - 17, badgeWidth, 34), 17, 17, paint);
        canvas.Translate(badgeLeft + 17, labelY);
        Set(starColour);
        canvas.DrawPath(star, paint);
        canvas.Restore();
        return true;
    }

    public override void Dispose()
    {
        ratingGeneration++;
        star.Dispose();
        paint.Dispose();
        base.Dispose();
    }
}
