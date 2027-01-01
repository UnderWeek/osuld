using System;
using System.Collections.Generic;
using Avalonia.Input;
using OpenTK;
using OpenTK.Graphics;
using Osuld;
using osum.GameModes.Play;
using osum.Graphics.Sprites;
using osum.UI;
using static Osuld.SongLibrary;

namespace osum.GameModes.Options;

public partial class Options
{
    private static bool showKeyboard, returnToPicker;
    private static DesktopControls Controls => GameHost.Controls;
    private readonly Dictionary<PlayAction, pButton> bindingButtons = new();
    private PlayAction? listening;
    private pButton mouseButton, pauseOnFocusLoss;

    internal static void OpenDesktop()
    {
        showKeyboard = true;
        returnToPicker = Director.CurrentOsuMode == OsuMode.SongSelect;
        Player.Beatmap = null;
        Director.ChangeMode(OsuMode.Options);
    }

    internal void GoBack()
    {
        if (listening.HasValue) { CancelBinding(); return; }
        Director.ChangeMode(returnToPicker ? OsuMode.SongSelect : OsuMode.MainMenu);
        returnToPicker = false;
    }

    private pButton Button(float y, string label, Action clicked)
    {
        var button = new pButton(label, new Vector2(GameBase.BaseSize.X / 2, y),
            new Vector2(280, 50), Color4.SkyBlue, (_, _) => clicked());
        smd.Add(button);
        return button;
    }

    private void Heading(float y, string title)
    {
        smd.Add(new pText(title, 36, new Vector2(60, y), 1, true, Color4.White)
            { Bold = true, TextShadow = true });
    }

    private void Note(float y, string description)
    {
        var line = new pText(description, 19, new Vector2(0, y), 1, true, Color4.LightGray)
            { Field = FieldTypes.StandardSnapTopCentre, Origin = OriginTypes.Centre, TextShadow = true };
        line.Fit(540, 30);
        smd.Add(line);
    }

    private void AddDesktopOptions()
    {
        float y = contentHeight + 45;
        if (showKeyboard)
        {
            ScrollPosition = 70 - y;
            showKeyboard = false;
        }
        Heading(y, T("Keyboard", "Клавиатура"));
        y += 78;
        foreach (var action in Enum.GetValues<PlayAction>())
        {
            bindingButtons[action] = Button(y, "", () =>
            {
                listening = action;
                RefreshKeys();
            });
            y += 61;
        }
        Note(y - 8, T("Select an action, then press a key. Esc cancels.",
                         "Выберите действие и нажмите клавишу. Esc отменяет выбор."));
        y += 52;
        Button(y, T("Reset keys", "Сбросить клавиши"), () =>
        {
            Controls.ResetKeys();
            RefreshKeys();
        });
        y += 55;
        Heading(y, T("Mouse and focus", "Мышь и фокус"));
        y += 76;
        mouseButton = Button(y, T("Mouse buttons (F10)", "Кнопки мыши (F10)"), ToggleMouse);
        mouseButton.SetStatus(Controls.MouseButtons);
        y += 66;
        pauseOnFocusLoss = Button(y, T("Pause on focus loss", "Пауза при потере фокуса"), () =>
        {
            Controls.ToggleFocusPause();
            pauseOnFocusLoss.SetStatus(Controls.PauseOnFocusLoss);
        });
        pauseOnFocusLoss.SetStatus(Controls.PauseOnFocusLoss);
        contentHeight = y + 38;
        RefreshKeys();
    }

    internal void ToggleMouse()
    {
        Controls.ToggleMouse();
        mouseButton?.SetStatus(Controls.MouseButtons);
    }

    private void RefreshKeys(bool unavailable = false)
    {
        foreach (var (action, button) in bindingButtons)
        {
            string label = action switch
            {
                PlayAction.Hit1 => T("Hit 1", "Удар 1"),
                PlayAction.Hit2 => T("Hit 2", "Удар 2"),
                PlayAction.Anchor => T("Second aim", "Вторая точка"),
                PlayAction.Retry => T("Hold to retry", "Удержать для повтора"),
                PlayAction.Pause => T("Pause", "Пауза"),
                _ => throw new ArgumentOutOfRangeException()
            };
            var text = button.s_Text;
            bool waiting = action == listening;
            text.Text = waiting
                ? unavailable ? T("Choose another key", "Выберите другую клавишу") : T("Press a key…", "Нажмите клавишу…")
                : label + "   " + Controls.Label(action);
            text.Colour = waiting ? Color4.Yellow : Color4.White;
            text.Fit(286, 41);
        }
    }

    internal bool CaptureKey(PhysicalKey key)
    {
        if (listening is not { } action) return false;
        if (key == PhysicalKey.Escape || Controls.Bind(action, key)) CancelBinding();
        else RefreshKeys(true);
        return true;
    }

    internal void CancelBinding()
    {
        if (listening == null) return;
        listening = null;
        RefreshKeys();
    }

    internal bool Navigate(Key key)
    {
        switch (key)
        {
            case Key.Up: Scroll(1); break;
            case Key.Down: Scroll(-1); break;
            case Key.Home: smd.ScrollTo(0); break;
            case Key.End: smd.ScrollTo(-contentHeight); break;
            case Key.PageUp: smd.ScrollBy(GameBase.BaseSize.Y - 100); break;
            case Key.PageDown: smd.ScrollBy(100 - GameBase.BaseSize.Y); break;
            default: return false;
        }
        return true;
    }
}
