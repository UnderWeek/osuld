using System;
using System.Collections.Generic;
using Avalonia.Input;
using OpenTK;
using OpenTK.Graphics;
using Osuld;
using osum.Audio;
using osum.GameModes.Play;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.Localisation;
using osum.UI;
using static Osuld.SongLibrary;

namespace osum.GameModes.Options;

public partial class Options
{
    private static bool showKeyboard, returnToPicker;
    private static DesktopSettings Controls => GameHost.Controls;
    private readonly Dictionary<PlayAction, pButton> bindingButtons = new();
    private PlayAction? listening;
    private pButton mouseButton, pauseOnFocusLoss;
    private pButton fullscreen;
    private float offsetY;
    private SliderControl master;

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

    private SliderControl Slider(float y, string title, int value, int min, int max, string unit, Action<int> set)
    {
        string Caption(int v) => $"{title}   {v}{unit}";
        SliderControl slider = null;
        slider = new SliderControl(Caption(value), (float)(value - min) / (max - min),
            new Vector2(GameBase.BaseSize.X / 2, y), level =>
            {
                if (slider == null) return; // constructing a slider must not play a sample or edit a setting
                int next = (int)Math.Round(min + level * (max - min));
                if (value == next) return;
                value = next;
                set(next);
                slider.Text.Text = Caption(next);
                slider.Text.Fit(312, 36);
            });
        slider.Text.Fit(312, 36);
        smd.Add(slider);
        return slider;
    }

    private int AddDesktopAudio(int y)
    {
        master = Slider(y, T("Master volume", "Общая громкость"), Controls.MasterVolume,
            0, 100, "%", Controls.SetMasterVolume);
        y += 60;
        soundEffectSlider = Slider(y, LocalisationManager.GetString(OsuString.EffectVolume),
            (int)Math.Round(AudioEngine.Effect.Volume * 100), 0, 100, "%", v =>
            {
                GameBase.Config.SetValue("VolumeEffect", v);
                AudioEngine.Effect.Volume = v / 100f;
                if (Clock.ModeTime / 200 == lastEffectSound) return;
                lastEffectSound = Clock.ModeTime / 200;
                AudioEngine.PlaySample(OsuSamples.HitNormal);
            });
        y += 60;
        Slider(y, LocalisationManager.GetString(OsuString.MusicVolume),
            (int)Math.Round(AudioEngine.Music.MaxVolume * 100), 0, 100, "%", v =>
            {
                GameBase.Config.SetValue("VolumeMusic", v);
                AudioEngine.Music.MaxVolume = v / 100f;
            });
        offsetY = y += 60;
        const int range = DesktopSettings.OffsetRange;
        universalOffsetSlider = Slider(y, LocalisationManager.GetString(OsuString.UniversalOffset),
            Clock.USER_OFFSET, -range, range, T(" ms", " мс"),
            v => GameBase.Config.SetValue("offset", Clock.USER_OFFSET = v));
        return y;
    }

    private bool NudgeOffset(int step)
    {
        if (universalOffsetSlider == null || offsetY + smd.ScrollPosition < 64 ||
            offsetY + smd.ScrollPosition > GameBase.BaseSize.Y - 20) return false;
        const int range = DesktopSettings.OffsetRange;
        universalOffsetSlider.Seek((float)(Clock.USER_OFFSET + step + range) / (2 * range));
        return true;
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
        y += 66;
        string language = GameBase.Config.GetOptional("language", "");
        string title = language == "" ? T("System", "Системный") : GameHost.Language.NativeName;
        Button(y, T("Language", "Язык") + "   " + title, () =>
        {
            GameHost.ChangeLanguage(language switch { "" => "ru", "ru" => "en", _ => "" });
            Director.ChangeMode(OsuMode.Options);
        });
        y += 55;
        Heading(y, T("Mouse and focus", "Мышь и фокус"));
        y += 76;
        mouseButton = Button(y, T("Mouse buttons (F10)", "Кнопки мыши (F10)"), ToggleMouse);
        mouseButton.SetStatus(Controls.MouseButtons);
        y += 66;
        pButton wheel = null;
        wheel = Button(y, T("Wheel adjusts volume", "Громкость колёсиком"), () =>
        {
            Controls.ToggleWheel();
            wheel.SetStatus(Controls.WheelVolume);
        });
        wheel.SetStatus(Controls.WheelVolume);
        y += 66;
        pButton cursor = null;
        cursor = Button(y, T("Game cursor", "Игровой курсор"), () =>
        {
            Controls.ToggleCursor();
            cursor.SetStatus(Controls.GameCursor);
        });
        cursor.SetStatus(Controls.GameCursor);
        y += 66;
        Slider(y, T("Cursor size", "Размер курсора"), Controls.CursorSize, 50, 200, "%", Controls.SetCursorSize);
        y += 66;
        pauseOnFocusLoss = Button(y, T("Pause on focus loss", "Пауза при потере фокуса"), () =>
        {
            Controls.ToggleFocusPause();
            pauseOnFocusLoss.SetStatus(Controls.PauseOnFocusLoss);
        });
        pauseOnFocusLoss.SetStatus(Controls.PauseOnFocusLoss);
        y += 55;
        Heading(y, T("Display", "Экран"));
        y += 76;
        fullscreen = Button(y, T("Fullscreen (F11)", "Полный экран (F11)"), GameApp.ToggleFullscreen);
        UpdateFullscreen();
        y += 66;
        pButton hud = null;
        hud = Button(y, T("Show HUD (Shift+Tab)", "Интерфейс (Shift+Tab)"), () =>
        {
            Controls.ToggleHud();
            hud.SetStatus(Controls.ShowHud);
        });
        hud.SetStatus(Controls.ShowHud);
        y += 66;
        pButton pulse = null;
        pulse = Button(y, T("Background pulses", "Пульсация фона"), () =>
        {
            Controls.TogglePulse();
            pulse.SetStatus(Controls.BackgroundPulse);
        });
        pulse.SetStatus(Controls.BackgroundPulse);
        y += 66;
        Slider(y, T("Background dim", "Затемнение фона"), Controls.BackgroundDim, 0, 100, "%", Controls.SetBackgroundDim);
        contentHeight = y + 38;
        RefreshKeys();
    }

    internal void UpdateFullscreen() => fullscreen?.SetStatus(Controls.Fullscreen);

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
            case Key.Left: return NudgeOffset(-1);
            case Key.Right: return NudgeOffset(1);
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
