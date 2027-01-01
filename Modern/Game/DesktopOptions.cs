using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Input;
using OpenTK;
using OpenTK.Graphics;
using Osuld;
using Osuld.Library;
using osum.Audio;
using osum.GameModes.Play;
using osum.Graphics;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.Localisation;
using osum.UI;
using static Osuld.SongLibrary;

namespace osum.GameModes.Options;

public partial class Options
{
    private static bool showKeyboard, showLibrary, returnToPicker;
    private static DesktopSettings Controls => GameHost.Controls;
    private readonly Dictionary<PlayAction, pButton> bindingButtons = new();
    private PlayAction? listening;
    private pButton mouseButton, pauseOnFocusLoss;
    private pButton fullscreen;
    private float masterY, offsetY;
    private SliderControl master;
    private pButton muteButton, fpsButton;
    private readonly List<float> sections = new();
    internal bool MasterVisible => master != null && masterY + smd.ScrollPosition >= 60 &&
        masterY + smd.ScrollPosition <= GameBase.BaseSize.Y - 22;
    internal void SyncVolume()
    {
        master?.Seek(Controls.MasterVolume / 100f);
        muteButton?.SetStatus(Controls.MasterVolume == 0);
    }
    internal void SyncFps() => fpsButton?.SetStatus(Controls.ShowFps);

    internal static void OpenDesktop()
    {
        showKeyboard = !GameHost.Mobile;
        showLibrary = false;
        OpenSettings();
    }

    internal static void OpenLibrary()
    {
        showKeyboard = false;
        showLibrary = true;
        OpenSettings();
    }

    private static void OpenSettings()
    {
        returnToPicker = Director.CurrentOsuMode == OsuMode.SongSelect;
        Player.Beatmap = null;
        Director.ChangeMode(OsuMode.Options);
    }

    internal void GoBack()
    {
        if (libraryRequest != null) { libraryRequest.Cancel(); return; }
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
        sections.Add(y);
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

    private CancellationTokenSource libraryRequest;
    private readonly Dictionary<MapSource, pButton> sourceButtons = new();
    private readonly HashSet<MapSource> chooseAgain = new();
    private pText location;
    private int libraryRevision;

    private static void StyleCell(pButton button, float width, bool selected)
    {
        var plate = button.s_BackingPlate;
        plate.Texture = TextureManager.Load(selected ? OsuTexture.notification_button_yes : OsuTexture.notification_button_ok);
        plate.Scale = new Vector2(width / (plate.TextureWidth * GameBase.SpriteToBaseRatio), .87f);
        button.Colour = Color4.White;
    }

    private pButton Cell(float y, float offset, float width, string label, Action click)
    {
        var button = new pButton(label, new Vector2(GameBase.BaseSize.X / 2 + offset, y),
            new Vector2(width, 45), Color4.White, (_, _) => click());
        StyleCell(button, width, false);
        button.s_Text.Fit(width - 22, 32);
        smd.Add(button);
        return button;
    }

    private int AddGeneral(int y)
    {
        if (Director.LastOsuMode == OsuMode.MainMenu) ScrollPosition = 0;
        Heading(y, T("Language", "Язык"));
        void Language(string name, string code, float offset)
        {
            bool current = GameHost.Language.Name == code;
            var button = Cell(y + 76, offset, 164, name, () =>
            {
                if (current || libraryRequest != null) return;
                GameHost.ChangeLanguage(code);
                Director.ChangeMode(OsuMode.Options);
            });
            StyleCell(button, 164, current);
        }
        Language("English", "en", -85);
        Language("Русский", "ru", 85);
        Button(y + 146, T("Run setup again", "Пройти настройку заново"), () =>
        {
            if (libraryRequest == null) Director.ChangeMode(OsuMode.InitialSetup);
        });

        y += 205;
        if (showLibrary)
        {
            ScrollPosition = 70 - y;
            showLibrary = false;
        }
        Heading(y, T("Beatmaps", "Карты"));
        foreach (var source in Enum.GetValues<MapSource>())
        {
            string label = source == MapSource.Local ? T("Local", "Локальные") : Label(source);
            sourceButtons[source] = Cell(y + 76, ((int)source - 1) * 170, 164, label,
                () => RunLibrary(token => UseSource(source, false, token)));
        }
        location = new pText("", 19, new Vector2(0, y + 124), 1, true, Color4.LightGray)
        {
            Field = FieldTypes.StandardSnapTopCentre, Origin = OriginTypes.Centre, TextShadow = true,
            TextAlignment = osum.Graphics.Renderers.TextAlignment.Path, TextBounds = new Vector2(540, 0)
        };
        location.Fit(540, 30);
        smd.Add(location);
        Button(y + 172, GameHost.Mobile ? T("Copy folder", "Копировать папку") : T("Choose folder", "Выбрать папку"),
            () => RunLibrary(token => UseSource(Active, true, token)));
        Cell(y + 232, -87, 168, T("Refresh", "Обновить"), () => RunLibrary(SongLibrary.Refresh));
        Cell(y + 232, 87, 168, T("Import .osz", "Импорт .osz"), () => RunLibrary(MapFolders.Import));
        Button(y + 292, T("Use default local folder", "Стандартная папка карт"),
            () => RunLibrary(token => Select(MapSource.Local, Local, token)));
        UpdateLibrary();
        return y + 355;
    }

    private async Task<bool> UseSource(MapSource source, bool browse, CancellationToken token)
    {
        string path = PathFor(source);
        if (browse || chooseAgain.Contains(source) || !await Task.Run(() => Directory.Exists(path), token))
            path = await MapFolders.Choose(source, token);
        if (path == null || token.IsCancellationRequested) return false;
        bool loaded = await Select(source, path, token);
        if (loaded) chooseAgain.Remove(source);
        else if (!token.IsCancellationRequested && path == PathFor(source))
            chooseAgain.Add(source); // A saved directory can exist but no longer contain usable data.
        return loaded;
    }

    private void UpdateLibrary()
    {
        libraryRevision = SongLibrary.Revision;
        foreach (var (source, button) in sourceButtons)
            StyleCell(button, 164, Active == source);
        string path = ActivePath ?? PathFor(Active);
        if (path == Local) path = T("Default local folder", "Стандартная папка карт");
        else if (GameHost.Mobile) path = T("Offline copy", "Локальная копия");
        location.Text = $"{path}   •   {T("Tracks", "Треков")} {Songs.Count}";
    }

    private async void RunLibrary(Func<CancellationToken, Task<bool>> work)
    {
        if (libraryRequest != null || Director.CurrentMode != this || Director.IsTransitioning) return;
        using var request = new CancellationTokenSource();
        libraryRequest = request;
        location.Text = T("Loading beatmaps…", "Загрузка карт…");
        try
        {
            // Let the button finish dispatching its click before the system
            // picker takes focus and releases all pointer contacts.
            await Task.Yield();
            request.Token.ThrowIfCancellationRequested();
            if (await work(request.Token) && !request.IsCancellationRequested && Director.CurrentMode == this)
                Player.Beatmap = null;
        }
        catch (OperationCanceledException) { }
        finally
        {
            libraryRequest = null;
            if (Director.CurrentMode == this && !Director.IsTransitioning) UpdateLibrary();
        }
    }

    private SliderControl Slider(float y, string title, int value, int min, int max, string unit, Action<int> set, int step = 1)
    {
        string Caption(int v) => $"{title}   {v}{unit}";
        SliderControl slider = null;
        slider = new SliderControl(Caption(value), (float)(value - min) / (max - min),
            new Vector2(GameBase.BaseSize.X / 2, y), level =>
            {
                if (slider == null) return; // constructing a slider must not play a sample or edit a setting
                int next = min + step * (int)Math.Round(level * (max - min) / step);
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

    private int AddAudio(int y)
    {
        masterY = y;
        master = Slider(y, T("Master volume", "Общая громкость"), Controls.MasterVolume,
            0, 100, "%", level =>
            {
                Controls.SetMasterVolume(level);
                muteButton?.SetStatus(level == 0);
            });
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

    private pButton Toggle(float y, string title, Func<bool> enabled, Action toggle)
    {
        pButton button = null;
        button = Button(y, title, () =>
        {
            toggle();
            button.SetStatus(enabled());
        });
        button.SetStatus(enabled());
        return button;
    }

    private static string Command => OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl";
    private static string Alt => OperatingSystem.IsMacOS() ? "Option" : "Alt";

    private void AddFrameLimits(float y)
    {
        // Keep all five choices in view. Use the same stream buttons and
        // click-on-release behaviour as the rest of the scrolling menu.
        var choices = new List<(int Limit, pButton Button)>();
        const float gap = 5, numberWidth = 54, unlimitedWidth = 142;
        float width = (DesktopSettings.FrameLimits.Length - 1) * (numberWidth + gap) + unlimitedWidth;
        float left = (GameBase.BaseSize.X - width) / 2;
        foreach (int limit in DesktopSettings.FrameLimits)
        {
            float cell = limit == 0 ? unlimitedWidth : numberWidth;
            string text = limit == 0 ? T("Unlimited", "Без ограничений") : limit.ToString();
            var button = new pButton(text, new Vector2(left + cell / 2, y), new Vector2(cell, 45),
                Color4.SkyBlue, (_, _) =>
                {
                    Controls.SetFrameLimit(limit);
                    Refresh();
                });
            button.s_BackingPlate.Texture = TextureManager.Load(OsuTexture.notification_button_toggle);
            button.s_BackingPlate.Scale = new Vector2(cell / (button.s_BackingPlate.TextureWidth * GameBase.SpriteToBaseRatio), .87f);
            // The original toggle texture has a wider transparent inset
            // on its left edge. Account for it on the wide text button.
            if (limit == 0) button.s_Text.Offset.X = 3;
            button.s_Text.Fit(cell - (limit == 0 ? 24 : 13), 30);
            choices.Add((limit, button));
            smd.Add(button);
            left += cell + gap;
        }
        Refresh();
        void Refresh()
        {
            foreach (var choice in choices)
            {
                bool selected = choice.Limit == Controls.FrameLimit;
                choice.Button.Colour = selected ? new Color4(184, 234, 0, 255) : new Color4(28, 148, 255, 255);
                choice.Button.s_Text.Colour = selected ? new Color4(27, 38, 0, 255) : Color4.White;
            }
        }
    }

    private float AddShortcuts(float y)
    {
        Heading(y, T("Desktop volume", "Громкость на ПК"));
        y += 76;
        muteButton = Button(y, T("Mute", "Без звука") + $" ({Command}+Shift+M)", () =>
        {
            Controls.ToggleMute();
            SyncVolume();
        });
        muteButton.SetStatus(Controls.MasterVolume == 0);
        y += 66;
        Slider(y, T("Volume step", "Шаг громкости"), Controls.VolumeStep, 1, 10, "%", Controls.SetVolumeStep);
        y += 60;
        Slider(y, T("Background volume", "Громкость в фоне"), Controls.BackgroundVolume,
            0, 100, "%", Controls.SetBackgroundVolume);
        y += 66;
        Toggle(y, T("Show volume changes", "Показывать громкость"), () => Controls.ShowVolume, Controls.ToggleVolumeDisplay);
        y += 55;
        Note(y, T($"{Alt} + wheel or Up/Down. Hold Shift for 1%.",
                  $"{Alt} + колесо или вверх/вниз. С Shift шаг 1%."));

        y += 50;
        Heading(y, T("FPS limit", "Лимит FPS"));
        y += 76;
        AddFrameLimits(y);
        y += 58;
        fpsButton = Toggle(y, T("Show FPS", "Показывать FPS") + $" ({Command}+Shift+F)",
            () => Controls.ShowFps, Controls.ToggleFps);
        y += 59;
        Toggle(y, T("Frame time (ms)", "Время кадра (мс)"), () => Controls.ShowFrameTime, Controls.ToggleFrameTime);
        y += 59;
        Slider(y, T("Counter size", "Размер счётчика"), Controls.CounterSize, 75, 150, "%", Controls.SetCounterSize);
        y += 59;
        string PositionLabel() => T("Position", "Положение") + "   " + (Controls.CounterCorner switch
        {
            CounterPosition.BottomRight => T("Bottom right", "Справа внизу"),
            CounterPosition.BottomLeft => T("Bottom left", "Слева внизу"),
            CounterPosition.TopLeft => T("Top left", "Слева вверху"),
            CounterPosition.TopRight => T("Top right", "Справа вверху"),
            _ => T("Auto", "Авто")
        });
        pButton corner = null;
        corner = Button(y, PositionLabel(), () =>
        {
            Controls.CycleCorner();
            corner.s_Text.Text = PositionLabel();
        });

        y += 90;
        Heading(y, T("Desktop controls", "Управление на ПК"));
        y += 76;
        Slider(y, T("List scroll speed", "Скорость прокрутки"), Controls.ScrollSpeed,
            50, 200, "%", Controls.SetScrollSpeed);
        y += 60;
        Slider(y, T("Hold to retry", "Удержание повтора"), Controls.RetryDelay,
            100, 1500, T(" ms", " мс"), Controls.SetRetryDelay, 50);
        y += 54;
        Note(y, T("F2 picks a random song from the current list.", "F2 выбирает случайную песню из списка."));
        y += 34;
        Note(y, T($"{Command} + Backspace clears the song search.", $"{Command} + Backspace очищает поиск песен."));
        y += 34;
        Note(y, T("Tab / Shift+Tab move between settings sections.", "Tab и Shift+Tab переходят между разделами настроек."));
        y += 84;
        Heading(y, T("Window and mouse", "Окно и мышь"));
        y += 76;
        Toggle(y, T("Remember window size", "Запоминать размер окна"), () => Controls.RememberWindowSize,
            Controls.ToggleWindowMemory);
        y += 66;
        Button(y, T("Reset window size", "Исходный размер окна") + $" ({Command}+0)", GameApp.ResetWindowSize);
        y += 66;
        Toggle(y, T("Side button goes back", "Назад боковой кнопкой"), () => Controls.MouseBack,
            Controls.ToggleMouseBack);
        y += 66;
        string CursorLabel() => T("Game cursor", "Цвет курсора") + "   " + (Controls.CursorColour switch
        {
            CursorTint.Pink => T("Pink", "Розовый"),
            CursorTint.Cyan => T("Cyan", "Голубой"),
            CursorTint.Lime => T("Lime", "Салатовый"),
            CursorTint.White => T("White", "Белый"),
            _ => T("Yellow", "Жёлтый")
        });
        pButton cursorColour = null;
        cursorColour = Button(y, CursorLabel(), () =>
        {
            Controls.CycleCursorColour();
            cursorColour.s_Text.Text = CursorLabel();
        });
        y += 52;
        Note(y, T("Enable the game cursor below to use this colour.", "Чтобы видеть цвет, включите игровой курсор ниже."));
        return y + 50;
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
        y = AddShortcuts(y);
        Heading(y, T("Play controls", "Управление в игре"));
        y += 76;
        mouseButton = Button(y, T("Mouse and pen clicks (F10)", "Клики мыши и пера (F10)"), ToggleMouse);
        mouseButton.SetStatus(Controls.MouseButtons);
        y += 66;
        Toggle(y, T($"Wheel volume in play without {Alt}", $"Громкость в игре без {Alt}"),
            () => Controls.WheelVolume, Controls.ToggleWheel);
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
        AddDisplay(y + 66);
        RefreshKeys();
    }

    private void AddDisplay(float y)
    {
        if (GameHost.Mobile)
        {
            Heading(y, T("Display", "Экран"));
            y += 76;
        }
        Toggle(y, T("Show HUD", "Игровой интерфейс") + (GameHost.Mobile ? "" : " (Shift+Tab)"),
            () => Controls.ShowHud, Controls.ToggleHud);
        Toggle(y + 66, T("Background pulses", "Пульсация фона"), () => Controls.BackgroundPulse, Controls.TogglePulse);
        Slider(y + 132, T("Background dim", "Затемнение фона"), Controls.BackgroundDim, 0, 100, "%", Controls.SetBackgroundDim);
        contentHeight = y + 170;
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

    internal bool Navigate(Key key, bool shift = false)
    {
        switch (key)
        {
            case Key.Tab when sections.Count > 0:
                float current = 70 - smd.TargetScroll;
                int nearest = 0;
                for (int i = 1; i < sections.Count; i++)
                    if (Math.Abs(sections[i] - current) < Math.Abs(sections[nearest] - current)) nearest = i;
                int next = (nearest + (shift ? -1 : 1) + sections.Count) % sections.Count;
                smd.ScrollTo(70 - sections[next]);
                break;
            case Key.Left: return NudgeOffset(shift ? -5 : -1);
            case Key.Right: return NudgeOffset(shift ? 5 : 1);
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
