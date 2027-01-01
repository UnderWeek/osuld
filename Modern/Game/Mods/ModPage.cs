using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Input;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using Osuld;
using osum.Audio;
using osum.Graphics;
using osum.Graphics.Sprites;
using osum.Helpers;
using static Osuld.PlayMods;
using static Osuld.SongLibrary;

namespace osum.GameModes.SongSelect;

// A separate page in the track picker. All buttons, type and artwork are
// rendered by the game's sprite manager, including the original Back button.
internal sealed class ModPage : SpriteManager
{
    private readonly Action close;
    private readonly pTexture header = LocalisedSkin.Header(T("Select your mods!", "Выбор модов"));
    private readonly List<(PlayMods Mod, ModMedallion Button, pText Name)> buttons = new();
    private pText summary, multiplier, hint;
    private Vector2 layoutSize;
    private int focus;
    private readonly record struct Choice(PlayMods Mod, string Name, string Key, string Help);
    private readonly Choice[] choices =
    [
        new(EZ, T("Easy", "Лёгкий"), "Q", T("Larger circles, gentler timing and two extra lives.", "Круги крупнее, на удар больше времени. Две дополнительные жизни.")),
        new(NF, T("No Fail", "Без проигрыша"), "W", T("Keep playing even when your health runs out.", "Можно доиграть даже с нулевым здоровьем.")),
        new(HT, T("Half Time", "Замедление"), "E", T("Play at 75% speed without changing pitch.", "Скорость 75% с сохранением высоты звука.")),
        new(HR, T("Hard Rock", "Хард-рок"), "A", T("Flip the map vertically and tighten the timing.", "Карта перевёрнута по вертикали. Круги меньше, а время на удар короче.")),
        new(SD, T("Sudden Death", "Без ошибок"), "S", T("A combo break ends the play.", "Потеря комбо завершает попытку.")),
        new(PF, T("Perfect", "Идеально"), "⇧S", T("Restart automatically on anything less than a perfect hit.", "Автоповтор при любой оценке ниже 300 или потере комбо.")),
        new(DT, T("Double Time", "Ускорение"), "D", T("Play at 150% speed without changing pitch.", "Скорость 150% с сохранением высоты звука.")),
        new(NC, T("Nightcore", "Найткор"), "⇧D", T("Faster playback with raised pitch and a drum beat.", "Скорость 150%, выше тон и добавлены ударные.")),
        new(HD, T("Hidden", "Скрытие"), "F", T("Notes disappear before the hit. Remember their timing.", "Круги исчезают до удара. Запоминай ритм.")),
        new(FL, T("Flashlight", "Фонарик"), "G", T("See around the cursor. The light shrinks at 100 and 200 combo.", "Обзор вокруг курсора сужается при комбо 100 и 200.")),
        new(RX, T("Relax", "Автонажатия"), "Z", T("Aim and follow sliders. The game taps for you.", "Наводи курсор и веди слайдеры. Игра нажимает за тебя.")),
        new(AP, T("Autopilot", "Автопилот"), "X", T("Tap and hold to the rhythm. The cursor moves for you.", "Нажимай и удерживай в ритм. Курсор движется сам.")),
        new(SO, T("Spun Out", "Автоспин"), "C", T("Complete spinners automatically.", "Спиннеры вращаются автоматически.")),
        new(AT, T("Auto", "Автоигра"), "V", T("Watch the game play this difficulty.", "Посмотри автоматическое прохождение.")),
        new(CM, T("Cinema", "Кино"), "⇧V", T("Watch the background with music and hitsounds only.", "Только фон карты, музыка и звуки попаданий.")),
        new(V2, T("ScoreV2", "Счёт v2"), "B", T("Score up to one million plus spinner bonuses before mods.", "До миллиона очков и бонусы спиннеров до множителя.")),
        new(TP, T("Target Practice", "Мишени"), "T", T("Hit the target centres to the beat until you miss.", "Попадай в центр мишеней в ритм до первого промаха."))
    ];

    internal ModPage(Action close)
    {
        this.close = close;
        Layout();
    }

    private static Color4 Lime => new(184, 234, 0, 255);
    private static PlayMods Selected => SongSelectMode.SelectedMods;

    private float from, progress;
    private int started;
    private bool entering;
    internal bool Visible => entering || progress > 0;
    internal bool CoversPicker => progress >= 1;

    internal void Animate(bool open)
    {
        entering = open;
        from = progress;
        started = Clock.ModeTime;
        InputSuspended = true;
        // A second F1 during exit should reverse the slide, not hide all
        // the circles and restart the stagger while they're still visible.
        if (open && from < .05f)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                int row = i < 3 ? 0 : i < 10 ? 1 : 2;
                int col = i - (row == 0 ? 0 : row == 1 ? 3 : 10);
                buttons[i].Button.EnterAt = started + 40 + row * 37 + col * 11;
            }
        }
        Update();
    }

    public override void Update()
    {
        float t = Math.Clamp((Clock.ModeTime - started) / (entering ? 360f : 260f), 0, 1);
        progress = entering ? 1 - (1 - from) * MathF.Pow(1 - t, 3) : from * (1 - t * t * t);
        Position = new Vector2(0, GameBase.BaseSize.Y * (1 - progress));
        InputSuspended = !entering || progress < .89f;
        foreach (var item in buttons)
            item.Name.Alpha = Math.Clamp((Clock.ModeTime - item.Button.EnterAt) / 140f, 0, 1);
        base.Update();
    }

    public override bool Draw()
    {
        if (progress <= 0) return false;
        if (progress >= 1) return base.Draw();
        var canvas = GL.Canvas;
        canvas.Save();
        canvas.ClipRect(new SKRect(0, Position.Y * GameBase.BaseToNativeRatioAligned,
            GameBase.NativeSize.Width, GameBase.NativeSize.Height));
        bool result = base.Draw();
        canvas.Restore();
        return result;
    }

    public override void Dispose(bool disposing)
    {
        if (disposing) header.Dispose();
        base.Dispose(disposing);
    }

    internal void Layout()
    {
        if (layoutSize == GameBase.BaseSize) return;
        layoutSize = GameBase.BaseSize;
        Clear();
        buttons.Clear();
        float w = GameBase.BaseSize.X, h = GameBase.BaseSize.Y;
        float pitch = (w - 134) / 7, rowHeight = (h - 155) / 3;
        float size = Math.Min(63, Math.Min(pitch * .73f, rowHeight - 33));
        float Y(int row) => 57 + rowHeight * (row + .5f) - 9;
        float X(int column) => 119 + pitch * (column + .5f);

        Add(new pSprite(TextureManager.Load(OsuTexture.songselect_background), FieldTypes.StandardSnapCentre,
            OriginTypes.Centre, ClockTypes.Mode, Vector2.Zero, 0, true, new Color4(65, 65, 65, 255)));
        Add(new pSprite(header, Vector2.Zero) { DrawDepth = .3f });
        Add(new BackButton((_, _) => close(), false));

        var headings = new[] { T("Easier", "Проще"), T("Harder", "Сложнее"), T("Special", "Особые") };
        Color4[] colours = [new(64, 210, 255, 255), new(255, 65, 156, 255), new(255, 169, 60, 255)];
        for (int row = 0; row < 3; row++)
        {
            var strip = new pSprite(TextureManager.Load(OsuTexture.songselect_panel), new Vector2(w / 2, Y(row) + 9))
                { Origin = OriginTypes.Centre, DrawDepth = .1f, Alpha = .76f };
            // Use just the glossy part of the track strip. The leftmost
            // part is the song artwork frame, which has no place here.
            strip.DrawWidth = Math.Min(strip.TextureWidth - 180, (int)Math.Round((w + 4) * strip.TextureHeight / rowHeight));
            strip.DrawLeft += strip.TextureWidth - strip.DrawWidth;
            strip.Scale = new Vector2((w + 4) / strip.DrawWidth, rowHeight / strip.TextureHeight) / GameBase.SpriteToBaseRatio;
            Add(strip);
            var heading = Label(headings[row], 59, Y(row) + 7, 24, colours[row], 105, true);
            heading.Rotation = -.025f;
        }
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            var option = choices[i];
            int row = i < 3 ? 0 : i < 10 ? 1 : 2;
            float x = X(i - (row == 0 ? 0 : row == 1 ? 3 : 10)), y = Y(row);
            var button = new ModMedallion(option.Mod, new Vector2(x, y), size,
                new Vector2(pitch, rowHeight), option.Key);
            button.OnClick += (_, _) => Select(index);
            button.OnHover += (_, _) => Focus(index);
            Add(button);
            var name = Label(option.Name, x, y + size / 2 + 11, 15, Color4.White, pitch - 5);
            buttons.Add((option.Mod, button, name));
        }

        float statusX = (X(3) + X(6)) / 2;
        multiplier = Label("", statusX, Y(0) - 2, 28, Color4.White, 3.65f * pitch, true);
        summary = Label("", statusX, Y(0) + 26, 17, Color4.White, 3.6f * pitch);
        hint = Label("", w / 2, h - 78, 16, Color4.White, w - 86);
        var reset = new ModRibbon(ModRibbon.Action.Reset);
        var done = new ModRibbon(ModRibbon.Action.Done) { DrawDepth = .983f };
        reset.OnClick += (_, _) => ResetMods();
        done.OnClick += (_, _) => close();
        Add(reset);
        Add(done);
        var resetLabel = Label(T("Reset", "Сбросить"), w - 345, h - 26, 29, Color4.White, 119);
        var doneLabel = Label(T("Done", "Готово"), w - 127, h - 29, 30, Color4.White, 121);
        resetLabel.Rotation = doneLabel.Rotation = -.0235f;
        resetLabel.TextShadow = doneLabel.TextShadow = false;
        Refresh();
    }

    private pText Label(string text, float x, float y, float size, Color4 colour, float width, bool bold = false)
    {
        var label = new pText(text, size, new Vector2(x, y), .987f, true, colour)
            { Origin = OriginTypes.Centre, Bold = bold, TextShadow = true };
        label.Fit(width, size * 1.3f);
        Add(label);
        return label;
    }

    internal void Refresh(bool animate = false)
    {
        var selected = Selected;
        for (int i = 0; i < buttons.Count; i++)
        {
            var b = buttons[i];
            bool on = selected.Has(b.Mod);
            b.Button.Focused = i == focus;
            b.Button.SetActive(on, animate);
            b.Name.Colour = on ? Lime : Color4.White;
        }
        double factor = selected.Multiplier();
        multiplier.Text = selected.Has(ModRules.Practice) ? T("Unranked", "Без рейтинга") :
            T("Score   ", "Счёт   ") + factor.ToString("0.00", CultureInfo.InvariantCulture) + "×";
        multiplier.Colour = selected.Has(ModRules.Practice) ? Color4.SkyBlue : factor < 1 ? Color4.Orange : Lime;
        summary.Text = selected == None ? T("No mods", "Без модов") : selected.Codes();
        hint.Text = choices[focus].Help;
    }

    private void Focus(int index)
    {
        if (focus == index) return;
        focus = index;
        Refresh();
    }

    internal void PointAt(float x, float y)
    {
        if (InputSuspended) return;
        var point = new Vector2(x, y) / GameBase.BaseToNativeRatio - Position * GameBase.InputToFixedWidthAlign;
        for (int i = 0; i < buttons.Count; i++)
        {
            if (!buttons[i].Button.Contains(point)) continue;
            Focus(i);
            return;
        }
    }

    private void Select(int index)
    {
        focus = index;
        SongSelectMode.SelectedMods = Selected.Toggle(choices[index].Mod);
        AudioEngine.PlaySample(OsuSamples.ButtonTap);
        Refresh(true);
    }

    private void ResetMods()
    {
        SongSelectMode.SelectedMods = None;
        AudioEngine.PlaySample(OsuSamples.MenuBack);
        Refresh(true);
    }

    internal void KeyPress(PhysicalKey key, bool shift)
    {
        if (key is PhysicalKey.Enter or PhysicalKey.F1 or PhysicalKey.Digit2) { close(); return; }
        if (key is PhysicalKey.Backspace or PhysicalKey.Digit1 or PhysicalKey.Delete) { ResetMods(); return; }
        if (key == PhysicalKey.Space) { Select(focus); return; }
        if (key is PhysicalKey.Tab or PhysicalKey.ArrowUp or PhysicalKey.ArrowDown or PhysicalKey.ArrowLeft or PhysicalKey.ArrowRight)
        {
            int row = focus < 3 ? 0 : focus < 10 ? 1 : 2;
            int[] starts = [0, 3, 10, 17];
            int col = focus - starts[row];
            if (key == PhysicalKey.Tab) Focus((focus + (shift ? 16 : 1)) % 17);
            else if (key is PhysicalKey.ArrowLeft or PhysicalKey.ArrowRight)
            {
                int count = starts[row + 1] - starts[row];
                Focus(starts[row] + (col + (key == PhysicalKey.ArrowLeft ? -1 : 1) + count) % count);
            }
            else
            {
                row = (row + (key == PhysicalKey.ArrowUp ? 2 : 1)) % 3;
                Focus(Math.Min(starts[row] + col, starts[row + 1] - 1));
            }
            return;
        }

        PlayMods Cycle(PlayMods first, PlayMods second) => shift || Selected.Has(first | second) ? second : first;
        var mod = key switch
        {
            PhysicalKey.Q => EZ, PhysicalKey.W => NF, PhysicalKey.E => HT, PhysicalKey.A => HR,
            PhysicalKey.S => Cycle(SD, PF), PhysicalKey.D => Cycle(DT, NC),
            PhysicalKey.F => HD, PhysicalKey.G => FL, PhysicalKey.Z => RX, PhysicalKey.X => AP,
            PhysicalKey.C => SO, PhysicalKey.V => Cycle(AT, CM), PhysicalKey.B => V2, PhysicalKey.T => TP,
            _ => None
        };
        if (mod != None) Select(Array.FindIndex(choices, choice => choice.Mod == mod));
    }
}
