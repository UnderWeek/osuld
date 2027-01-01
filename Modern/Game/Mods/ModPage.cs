using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Input;
using OpenTK;
using OpenTK.Graphics;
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
    private readonly List<(PlayMods Mod, pSprite Plate, pSprite Toggle, pText Key)> buttons = new();
    private pText summary, multiplier, hint;
    private Vector2 layoutSize;
    private int focus;
    private readonly record struct Choice(PlayMods Mod, string Name, string Key, string Help);
    private readonly Choice[] choices =
    [
        new(EZ, "Easy", "Q", T("Larger circles, gentler timing and two extra lives.", "Крупнее круги, мягче тайминги и две дополнительные жизни.")),
        new(NF, "No Fail", "W", T("Keep playing even when your health runs out.", "Можно доиграть даже с нулевым здоровьем.")),
        new(HT, "Half Time", "E", T("Play at 75% speed without changing pitch.", "Скорость 75% с сохранением высоты звука.")),
        new(HR, "Hard Rock", "A", T("Flip the map vertically and tighten the timing.", "Карта по вертикали перевёрнута, круги меньше, тайминги строже.")),
        new(SD, "Sudden Death", "S", T("A combo break ends the play.", "Потеря комбо завершает попытку.")),
        new(PF, "Perfect", "⇧S", T("Restart automatically on anything less than a perfect hit.", "Автоповтор при любой оценке ниже 300 или потере комбо.")),
        new(DT, "Double Time", "D", T("Play at 150% speed without changing pitch.", "Скорость 150% с сохранением высоты звука.")),
        new(NC, "Nightcore", "⇧D", T("Faster playback with raised pitch and a drum beat.", "Скорость 150%, выше тон и добавлены ударные.")),
        new(HD, "Hidden", "F", T("Notes disappear before the hit. Remember their timing.", "Круги исчезают до удара. Запоминай ритм.")),
        new(FL, "Flashlight", "G", T("See around the cursor. The light shrinks at 100 and 200 combo.", "Обзор вокруг курсора сужается при комбо 100 и 200.")),
        new(RX, "Relax", "Z", T("Aim and follow sliders. The game taps for you.", "Наводи курсор и веди слайдеры. Игра нажимает за тебя.")),
        new(AP, "Autopilot", "X", T("Tap and hold to the rhythm. The cursor moves for you.", "Нажимай и удерживай в ритм. Курсор движется сам.")),
        new(SO, "Spun Out", "C", T("Complete spinners automatically.", "Спиннеры вращаются автоматически.")),
        new(AT, "Auto", "V", T("Watch the game play this difficulty.", "Посмотри автоматическое прохождение.")),
        new(CM, "Cinema", "⇧V", T("Watch the background with music and hitsounds only.", "Только фон карты, музыка и звуки попаданий.")),
        new(V2, "ScoreV2", "B", T("Score up to one million plus spinner bonuses before mods.", "До миллиона очков и бонусы спиннеров до множителя.")),
        new(TP, "Target Practice", "T", T("Hit the target centres to the beat until you miss.", "Попадай в центр мишеней в ритм до первого промаха."))
    ];

    internal ModPage(Action close)
    {
        this.close = close;
        Layout();
    }

    private static Color4 Lime => new(184, 234, 0, 255);
    private static Color4 Dim => new(85, 100, 113, 255);
    private static PlayMods Selected => SongSelectMode.SelectedMods;

    internal void Layout()
    {
        if (layoutSize == GameBase.BaseSize) return;
        layoutSize = GameBase.BaseSize;
        Clear();
        buttons.Clear();
        float w = GameBase.BaseSize.X, h = GameBase.BaseSize.Y;
        float column = (w - 40) / 3, cell = column - 10;
        float X(int index) => 20 + column * (index + .5f);
        float pitch = Math.Min(44, (h - 184) / 7);
        float Y(int row) => 111 + row * pitch;
        float height = pitch - 5;

        Add(new pSprite(TextureManager.Load(OsuTexture.songselect_background), FieldTypes.StandardSnapCentre,
            OriginTypes.Centre, ClockTypes.Mode, Vector2.Zero, 0, true, new Color4(49, 49, 49, 255)));
        Add(new pSprite(TextureManager.Load(OsuTexture.options_header), Vector2.Zero) { DrawDepth = .3f });
        Add(new BackButton((_, _) => close(), false));
        Label(T("Easier", "Проще"), X(0), 76, 24, Lime, cell, true);
        Label(T("Harder", "Сложнее"), X(1), 76, 24, Color4.Orange, cell, true);
        Label(T("Special", "Особые"), X(2), 76, 24, Color4.SkyBlue, cell, true);
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            var option = choices[i];
            int col = i < 3 ? 0 : i < 10 ? 1 : 2;
            float x = X(col), y = Y(i - (col == 0 ? 0 : col == 1 ? 3 : 10));
            var plate = Button(x, y, cell, height, () => Select(index));
            plate.OnHover += delegate { Focus(index); };
            var toggle = Image(OsuTexture.notification_button_toggle, x - cell / 2 + 19, y, 37, height, .51f);
            var key = Label(option.Key, toggle.Position.X, y, 15, Color4.White, 31, true);
            Label(option.Name, x + 17, y, 18, Color4.White, cell - 47);
            buttons.Add((option.Mod, plate, toggle, key));
        }

        Label(T("Score", "Счёт"), X(0), Y(3), 18, Color4.White, cell);
        multiplier = Label("", X(0), Y(4), 29, Color4.White, cell, true);
        summary = Label("", X(0), Y(5), 17, Color4.White, cell);
        hint = Label("", w / 2, Y(6) + pitch, 17, Color4.White, w - 80);
        Button(X(1), h - 33, cell, 40, ResetMods);
        Label(T("Reset", "Сбросить"), X(1), h - 33, 22, Color4.White, cell - 20);
        Button(X(2), h - 33, cell, 40, close);
        Label(T("Done", "Готово"), X(2), h - 33, 22, Color4.White, cell - 20);
        Refresh();
    }

    private pSprite Image(OsuTexture texture, float x, float y, float width, float height, float depth)
    {
        var image = new pSprite(TextureManager.Load(texture), new Vector2(x, y))
            { Origin = OriginTypes.Centre, DrawDepth = depth };
        image.Scale = new Vector2(width / image.TextureWidth, height / image.TextureHeight) / GameBase.SpriteToBaseRatio;
        Add(image);
        return image;
    }

    private pSprite Button(float x, float y, float width, float height, Action click)
    {
        var button = Image(OsuTexture.notification_button_ok, x, y, width, height, .5f);
        button.HandleClickOnUp = true;
        button.OnClick += (_, _) => click();
        return button;
    }

    private pText Label(string text, float x, float y, float size, Color4 colour, float width, bool bold = false)
    {
        var label = new pText(text, size, new Vector2(x, y), .52f, true, colour)
            { Origin = OriginTypes.Centre, Bold = bold, TextShadow = true };
        label.Fit(width, size * 1.3f);
        Add(label);
        return label;
    }

    internal void Refresh()
    {
        var selected = Selected;
        for (int i = 0; i < buttons.Count; i++)
        {
            var b = buttons[i];
            bool on = selected.Has(b.Mod);
            b.Toggle.Colour = on ? Lime : Dim;
            b.Key.Colour = on ? Color4.Black : Color4.White;
            b.Plate.Colour = i == focus || on ? Color4.White : new Color4(176, 183, 199, 255);
        }
        double factor = selected.Multiplier();
        multiplier.Text = selected.Has(ModRules.Practice) ? T("Unranked", "Без рейтинга") :
            factor.ToString("0.00", CultureInfo.InvariantCulture) + "×";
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
        x /= GameBase.BaseToNativeRatio;
        y /= GameBase.BaseToNativeRatio;
        for (int i = 0; i < buttons.Count; i++)
        {
            var rect = buttons[i].Plate.DisplayRectangle;
            if (x < rect.Left || x > rect.Right || y < rect.Top || y > rect.Bottom) continue;
            Focus(i);
            return;
        }
    }

    private void Select(int index)
    {
        focus = index;
        SongSelectMode.SelectedMods = Selected.Toggle(choices[index].Mod);
        AudioEngine.PlaySample(OsuSamples.ButtonTap);
        Refresh();
    }

    private void ResetMods()
    {
        SongSelectMode.SelectedMods = None;
        AudioEngine.PlaySample(OsuSamples.MenuBack);
        Refresh();
    }

    internal void KeyPress(PhysicalKey key, bool shift)
    {
        if (key is PhysicalKey.Enter or PhysicalKey.F1 or PhysicalKey.Digit2) { close(); return; }
        if (key is PhysicalKey.Backspace or PhysicalKey.Digit1 or PhysicalKey.Delete) { ResetMods(); return; }
        if (key == PhysicalKey.Space) { Select(focus); return; }
        if (key is PhysicalKey.Tab or PhysicalKey.ArrowUp or PhysicalKey.ArrowDown or PhysicalKey.ArrowLeft or PhysicalKey.ArrowRight)
        {
            int col = focus < 3 ? 0 : focus < 10 ? 1 : 2;
            int[] starts = [0, 3, 10, 17];
            int row = focus - starts[col];
            if (key == PhysicalKey.Tab) Focus((focus + (shift ? 16 : 1)) % 17);
            else if (key is PhysicalKey.ArrowUp or PhysicalKey.ArrowDown)
            {
                int count = starts[col + 1] - starts[col];
                Focus(starts[col] + (row + (key == PhysicalKey.ArrowUp ? -1 : 1) + count) % count);
            }
            else
            {
                col = (col + (key == PhysicalKey.ArrowLeft ? 2 : 1)) % 3;
                Focus(Math.Min(starts[col] + row, starts[col + 1] - 1));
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
