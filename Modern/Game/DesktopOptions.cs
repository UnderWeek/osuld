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
    private pButton mouseButton;
    private pButton fullscreen;
    private SliderControl master;
    private pButton muteButton, fpsButton;
    private const float sectionTop = 70;
    private const float firstRow = 76;
    private const float row = 62;
    private const float compactRow = 51;
    private const float columnWidth = 350;
    private static int savedSection;
    private readonly List<SpriteManager> pages = new();
    private readonly List<pButton> fullRows = new();
    private SpriteManager building, visiblePage, audioPage;
    private pText sectionLink;
    private int enterAt;
    internal int SectionIndex { get; private set; }
    internal bool SwitchingSection => visiblePage.InputSuspended;
    internal bool MasterVisible => visiblePage == audioPage && !SwitchingSection;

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
        if (listening.HasValue) { CancelBinding(); return; }
        if (SectionIndex != 0) { ShowSections(); return; }
        if (SwitchingSection) return;
        Director.ChangeMode(returnToPicker ? OsuMode.SongSelect : OsuMode.MainMenu);
        returnToPicker = false;
    }

    private pButton Button(float y, string label, Action clicked)
    {
        var button = new pButton(label, new Vector2(GameBase.BaseSize.X / 2, y),
            new Vector2(280, 50), Color4.SkyBlue, (_, _) => clicked());
        building.Add(button);
        fullRows.Add(button);
        return button;
    }

    private void Heading(float y, string title)
    {
        building.Add(new pText(title, 33, new Vector2(60, y - 8), 1, true, Color4.White)
            { Bold = true, TextShadow = true });
    }

    private void Note(float y, string description)
    {
        var line = new pText(description, 19, new Vector2(0, y), 1, true, Color4.LightGray)
            { Field = FieldTypes.StandardSnapTopCentre, Origin = OriginTypes.Centre, TextShadow = true };
        line.Fit(540, 30);
        building.Add(line);
    }

    private CancellationTokenSource libraryRequest;
    private readonly Dictionary<MapSource, pButton> sourceButtons = new();
    private readonly HashSet<MapSource> chooseAgain = new();
    private pText location;
    private int libraryRevision;

    private static void StyleCell(pButton button, float width, bool selected)
    {
        var plate = button.s_BackingPlate;
        if (width < 60)
        {
            // The original nearly square toggle keeps its round corners at numeric widths.
            plate.Texture = TextureManager.Load(OsuTexture.notification_button_toggle);
            button.Colour = selected ? new Color4(139, 173, 0, 255) : new Color4(28, 148, 255, 255);
        }
        else
        {
            plate.Texture = TextureManager.Load(selected ? OsuTexture.notification_button_yes : OsuTexture.notification_button_ok);
            button.Colour = Color4.White;
        }
        plate.Scale = new Vector2(width / (plate.TextureWidth * GameBase.SpriteToBaseRatio), .87f);
    }

    private pButton Cell(float y, float offset, float width, string label, Action click)
    {
        var button = new pButton(label, new Vector2(GameBase.BaseSize.X / 2 + offset, y),
            new Vector2(width, 45), Color4.White, (_, _) => click());
        StyleCell(button, width, false);
        button.s_Text.Fit(width - 22, 32);
        building.Add(button);
        return button;
    }

    private SpriteManager NewPage(string title)
    {
        building = new SpriteManager { InputSuspended = true };
        pages.Add(building);
        Heading(sectionTop, title);
        return building;
    }

    private void BuildSettings()
    {
        if (Director.LastOsuMode == OsuMode.MainMenu) savedSection = 0;
        sectionLink = new pText(T("All sections", "К разделам"), 21, new Vector2(0, 17), 1, true, Color4.White)
        {
            Field = FieldTypes.StandardSnapTopCentre, Origin = OriginTypes.Centre, Rotation = -.032f
        };
        topMostSpriteManager.Add(sectionLink);
        var index = NewPage(T("Sections", "Разделы"));
        if (!GameHost.Mobile)
            Note(388, T("Tab / Shift+Tab to switch sections", "Tab и Shift+Tab для перехода между разделами"));

        int cell = 0;
        void Group(string title, Action<float> build, bool open = false)
        {
            int section = pages.Count;
            if (open) savedSection = section;
            building = index;
            if (GameHost.Mobile)
                Button(142 + cell * row, title, () => OpenSection(section));
            else
                Cell(142 + cell / 2 * row, cell % 2 == 0 ? -119 : 119, 228, title, () => OpenSection(section));
            cell++;
            NewPage(title);
            build(sectionTop);
        }

        Group(T("General", "Общие"), AddGeneral);
        Group(T("Beatmaps", "Карты"), AddBeatmaps, showLibrary);
        Group(T("Gameplay", "Игра"), AddGameplay);
        Group(T("Audio", "Звук"), AddAudio);
        if (!GameHost.Mobile)
        {
            Group(T("Keyboard", "Клавиатура"), AddKeyboard, showKeyboard);
            Group(T("Mouse and pen", "Мышь и перо"), AddMouse);
            Group(T("Window", "Окно"), AddWindow);
            Group(T("FPS limit", "Лимит FPS"), AddPerformance);
        }
        showKeyboard = showLibrary = false;
        UpdateButtons();
        foreach (var button in fullRows) button.FitRow(GameBase.BaseSize.X / 2, columnWidth, 45);
        fullRows.Clear();
        building = null;
        Resize(GameBase.BaseSize.X);
        SectionIndex = savedSection;
        visiblePage = pages[SectionIndex];
        visiblePage.InputSuspended = false;
        sectionLink.Alpha = SectionIndex == 0 ? 0 : 1;
    }

    // Only the visible page runs its sprites. Keep hidden pages laid out for
    // instant reuse, including slider hit areas after a window resize.
    private float layoutScale = 1;

    internal void Resize(float oldWidth)
    {
        float shift = (GameBase.BaseSize.X - oldWidth) * .5f;
        float next = (GameBase.BaseSize.Y - 42) / 384;
        float ratio = next / layoutScale;
        foreach (var page in pages)
        foreach (var item in page.Sprites)
        {
            if (item is SliderControl slider)
            {
                foreach (var part in slider.Sprites)
                {
                    part.Position.X += shift;
                    part.Position.Y = sectionTop + (part.Position.Y - sectionTop) * ratio;
                }
            }
            else
            {
                if (item.Field == FieldTypes.Standard && item.Origin == OriginTypes.Centre)
                    item.Position.X += shift;
                item.Position.Y = sectionTop + (item.Position.Y - sectionTop) * ratio;
            }
        }
        layoutScale = next;
    }

    private void ShowSections() => OpenSection(0);

    private void OpenSection(int destination)
    {
        if (destination == SectionIndex || osum.Input.InputManager.IsPressed) return;
        CancelBinding();
        libraryRequest?.Cancel();
        int direction = destination > SectionIndex ? 1 : -1;
        SectionIndex = destination;
        var incoming = pages[destination];
        visiblePage.InputSuspended = true;
        visiblePage.Transformations.Clear();
        if (destination == 0) sectionLink.FadeOut(110);
        else sectionLink.FadeIn(150);

        // A quick Back during the exit can bring the same page straight
        // back from its current position, without jumping to another screen.
        if (incoming == visiblePage)
        {
            visiblePage.MoveTo(Vector2.Zero, 150, EasingTypes.In);
            visiblePage.FadeIn(120);
            return;
        }

        // Reuse stream's own timed transforms. Swap at the fade boundary so
        // captions and buttons from two pages never draw on top of each other.
        const int exit = 75, enter = 195;
        enterAt = Clock.ModeTime + exit;
        visiblePage.MoveTo(new Vector2(-direction * 54, 0), exit, EasingTypes.Out);
        visiblePage.FadeOut(exit);
        incoming.Transformations.Clear();
        incoming.Position = new Vector2(direction * 92, 0);
        incoming.Alpha = 0;
        incoming.Transform(new TransformationV(incoming.Position, Vector2.Zero, enterAt, enterAt + enter, EasingTypes.In));
        incoming.Transform(new TransformationF(TransformationType.Fade, 0, 1, enterAt, enterAt + 140, EasingTypes.In));
    }

    private void UpdatePage()
    {
        if (Clock.ModeTime >= enterAt) visiblePage = pages[SectionIndex];
        visiblePage.Update();
        if (visiblePage == pages[SectionIndex] && visiblePage.Transformations.Count == 0)
            visiblePage.InputSuspended = false;
        sectionLink.Position.X = Controls.ShowFps && Controls.CounterCorner == CounterPosition.TopRight ? 32 : 178;
    }

    private void AddGeneral(float y)
    {
        void Language(string name, string code, float offset)
        {
            bool current = GameHost.Language.Name == code;
            var button = Cell(y + 76, offset, 172, name, () =>
            {
                if (current || libraryRequest != null) return;
                GameHost.ChangeLanguage(code);
                Director.ChangeMode(OsuMode.Options);
            });
            StyleCell(button, 172, current);
        }
        Language("English", "en", -89);
        Language("Русский", "ru", 89);
        Button(y + firstRow + row, T("Run setup again", "Пройти настройку заново"), () =>
        {
            if (libraryRequest == null) Director.ChangeMode(OsuMode.InitialSetup);
        });

        Button(y + firstRow + 2 * row, LocalisationManager.GetString(OsuString.OnlineHelp), () =>
            GameBase.Instance.ShowWebView("https://www.osustream.com/help/", LocalisationManager.GetString(OsuString.OnlineHelp)));
        Button(y + firstRow + 3 * row, LocalisationManager.GetString(OsuString.Credits), () => Director.ChangeMode(OsuMode.Credits));
    }

    private void AddBeatmaps(float y)
    {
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
        building.Add(location);
        Button(y + 172, GameHost.Mobile ? T("Copy folder", "Копировать папку") : T("Choose folder", "Выбрать папку"),
            () => RunLibrary(token => UseSource(Active, true, token)));
        Cell(y + 232, -89, 172, T("Refresh", "Обновить"), () => RunLibrary(SongLibrary.Refresh));
        Cell(y + 232, 89, 172, T("Import .osz", "Импорт .osz"), () => RunLibrary(MapFolders.Import));
        Button(y + 292, T("Use default local folder", "Стандартная папка карт"),
            () => RunLibrary(token => Select(MapSource.Local, Local, token)));
        UpdateLibrary();
        if (GameHost.Mobile) return;
        Note(y + 333, T($"F2 picks a random song. {Command} + Backspace clears search.",
                        $"F2 — случайная песня. {Command} + Backspace — очистить поиск."));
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
        building.Add(slider);
        return slider;
    }

    private void AddGameplay(float y)
    {
        y += 60;
        Toggle(y, T("Show HUD", "Игровой интерфейс") + (GameHost.Mobile ? "" : " (Shift+Tab)"),
            () => Controls.ShowHud, Controls.ToggleHud);
        Toggle(y += compactRow, T("Background pulses", "Пульсация фона"), () => Controls.BackgroundPulse, Controls.TogglePulse);
        Slider(y += compactRow, T("Background dim", "Затемнение фона"), Controls.BackgroundDim, 0, 100, "%", Controls.SetBackgroundDim);
        buttonFingerGuides = Button(y += compactRow, LocalisationManager.GetString(OsuString.UseFingerGuides), DisplayFingerGuideDialog);
        buttonEasyMode = Button(y += compactRow, LocalisationManager.GetString(OsuString.DefaultToEasyMode), DisplayEasyModeDialog);
        buttonMapperMode = Button(y += compactRow, T("Mapper mode", "Режим маппера"), DisplayMapperModeDialog);
    }

    private void AddAudio(float y)
    {
        audioPage = building;
        y += 60;
        master = Slider(y, T("Master volume", "Общая громкость"), Controls.MasterVolume,
            0, 100, "%", level =>
            {
                Controls.SetMasterVolume(level);
                muteButton?.SetStatus(level == 0);
            });
        y += 54;
        soundEffectSlider = Slider(y, LocalisationManager.GetString(OsuString.EffectVolume),
            (int)Math.Round(AudioEngine.Effect.Volume * 100), 0, 100, "%", v =>
            {
                GameBase.Config.SetValue("VolumeEffect", v);
                AudioEngine.Effect.Volume = v / 100f;
                if (Clock.ModeTime / 200 == lastEffectSound) return;
                lastEffectSound = Clock.ModeTime / 200;
                AudioEngine.PlaySample(OsuSamples.HitNormal);
            });
        y += 54;
        Slider(y, LocalisationManager.GetString(OsuString.MusicVolume),
            (int)Math.Round(AudioEngine.Music.MaxVolume * 100), 0, 100, "%", v =>
            {
                GameBase.Config.SetValue("VolumeMusic", v);
                AudioEngine.Music.MaxVolume = v / 100f;
            });
        y += 54;
        const int range = DesktopSettings.OffsetRange;
        universalOffsetSlider = Slider(y, LocalisationManager.GetString(OsuString.UniversalOffset),
            Clock.USER_OFFSET, -range, range, T(" ms", " мс"),
            v => GameBase.Config.SetValue("offset", Clock.USER_OFFSET = v));
        y += 39;
        foreach (var line in LocalisationManager.GetString(OsuString.UniversalOffsetDetails).Split('\n'))
        {
            Note(y, line);
            y += 23;
        }
        if (GameHost.Mobile) return;
        int volumeSection = pages.Count;
        string title = T("Volume controls", "Управление звуком");
        Button(y + 15, title, () => OpenSection(volumeSection));
        NewPage(title);
        AddVolumeControls(sectionTop + 60);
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

    private void AddVolumeControls(float y)
    {
        muteButton = Button(y, T("Mute", "Без звука") + $" ({Command}+Shift+M)", () =>
        {
            Controls.ToggleMute();
            SyncVolume();
        });
        muteButton.SetStatus(Controls.MasterVolume == 0);
        y += 58;
        Slider(y, T("Volume step", "Шаг громкости"), Controls.VolumeStep, 1, 10, "%", Controls.SetVolumeStep);
        y += 60;
        Slider(y, T("Background volume", "Громкость в фоне"), Controls.BackgroundVolume,
            0, 100, "%", Controls.SetBackgroundVolume);
        y += 58;
        Toggle(y, T("Show volume changes", "Показывать громкость"), () => Controls.ShowVolume, Controls.ToggleVolumeDisplay);
        Toggle(y += 58, T($"Wheel volume in play without {Alt}", $"Громкость в игре без {Alt}"),
            () => Controls.WheelVolume, Controls.ToggleWheel);
        Note(y + 36, T($"{Alt} + wheel or Up/Down. Hold Shift for 1%.",
                        $"{Alt} + колесо или вверх/вниз. С Shift шаг 1%."));
    }

    private void AddPerformance(float y)
    {
        y += firstRow;
        const float gap = 5, numberWidth = 52;
        float unlimitedWidth = columnWidth - (numberWidth + gap) * (DesktopSettings.FrameLimits.Length - 1);
        float left = -columnWidth / 2;
        var choices = new List<(int Limit, pButton Button, float Width)>();
        foreach (int limit in DesktopSettings.FrameLimits)
        {
            float width = limit == 0 ? unlimitedWidth : numberWidth;
            var button = Cell(y, left + width / 2, width, limit == 0 ? T("Unlimited", "Без лимита") : limit.ToString(), () =>
            {
                Controls.SetFrameLimit(limit);
                Refresh();
            });
            button.s_Text.Fit(width - 12, 30);
            choices.Add((limit, button, width));
            left += width + gap;
        }
        Refresh();
        void Refresh()
        {
            foreach (var choice in choices)
                StyleCell(choice.Button, choice.Width, choice.Limit == Controls.FrameLimit);
        }

        fpsButton = Toggle(y += 58, T("Show FPS", "Показывать FPS") + $" ({Command}+Shift+F)",
            () => Controls.ShowFps, Controls.ToggleFps);
        Toggle(y += 59, T("Frame time (ms)", "Время кадра (мс)"), () => Controls.ShowFrameTime, Controls.ToggleFrameTime);
        Slider(y += 59, T("Counter size", "Размер счётчика"), Controls.CounterSize, 75, 150, "%", Controls.SetCounterSize);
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
    }

    private void AddWindow(float y)
    {
        y += firstRow;
        fullscreen = Button(y, T("Fullscreen (F11)", "Полный экран (F11)"), GameApp.ToggleFullscreen);
        UpdateFullscreen();
        Toggle(y += row, T("Remember window size", "Запоминать размер окна"), () => Controls.RememberWindowSize,
            Controls.ToggleWindowMemory);
        Button(y += row, T("Reset window size", "Исходный размер окна") + $" ({Command}+0)", GameApp.ResetWindowSize);
        Toggle(y += row, T("Pause on focus loss", "Пауза при потере фокуса"),
            () => Controls.PauseOnFocusLoss, Controls.ToggleFocusPause);
    }

    private void AddMouse(float y)
    {
        y += 60;
        mouseButton = Button(y, T("Mouse and pen clicks (F10)", "Клики мыши и пера (F10)"), ToggleMouse);
        mouseButton.SetStatus(Controls.MouseButtons);
        Toggle(y += compactRow, T("Side button goes back", "Назад боковой кнопкой"), () => Controls.MouseBack,
            Controls.ToggleMouseBack);
        Slider(y += compactRow, T("List scroll speed", "Скорость прокрутки"), Controls.ScrollSpeed,
            50, 200, "%", Controls.SetScrollSpeed);
        Toggle(y += compactRow, T("Game cursor", "Игровой курсор"), () => Controls.GameCursor, Controls.ToggleCursor);
        Slider(y += compactRow, T("Cursor size", "Размер курсора"), Controls.CursorSize, 50, 200, "%", Controls.SetCursorSize);
        y += compactRow;
        string CursorLabel() => T("Cursor colour", "Цвет курсора") + "   " + (Controls.CursorColour switch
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
    }

    private bool NudgeOffset(int step)
    {
        if (!MasterVisible) return false;
        const int range = DesktopSettings.OffsetRange;
        universalOffsetSlider.Seek((float)(Clock.USER_OFFSET + step + range) / (2 * range));
        return true;
    }

    private void AddKeyboard(float y)
    {
        y += 57;
        void BindButton(PlayAction action, float position, float? offset = null)
        {
            void Listen()
            {
                listening = action;
                RefreshKeys();
            }
            bindingButtons[action] = offset is { } x ? Cell(position, x, 172, "", Listen) : Button(position, "", Listen);
        }
        BindButton(PlayAction.Hit1, y, -89);
        BindButton(PlayAction.Hit2, y, 89);
        BindButton(PlayAction.Anchor, y += 50);
        BindButton(PlayAction.Pause, y += 50);
        BindButton(PlayAction.Retry, y += 50);
        RefreshKeys();
        y += 50;
        Slider(y, T("Hold to retry", "Удержание для повтора"), Controls.RetryDelay,
            100, 1500, T(" ms", " мс"), Controls.SetRetryDelay, 50);
        Button(y + 50, T("Reset keys", "Сбросить клавиши"), () =>
        {
            Controls.ResetKeys();
            RefreshKeys();
        });
        Note(y + 84, T("Select an action, then press a key. Esc cancels.",
                       "Выберите действие и нажмите клавишу. Esc отменяет выбор."));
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
                PlayAction.Retry => T("Retry", "Повтор"),
                PlayAction.Pause => T("Pause", "Пауза"),
                _ => throw new ArgumentOutOfRangeException()
            };
            var text = button.s_Text;
            bool waiting = action == listening;
            text.Text = waiting
                ? unavailable ? T("Choose another key", "Выберите другую клавишу") : T("Press a key…", "Нажмите клавишу…")
                : label + "   " + Controls.Label(action);
            text.Colour = waiting ? Color4.Yellow : Color4.White;
            text.Fit(action is PlayAction.Hit1 or PlayAction.Hit2 ? 150 : 310, 35);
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
            case Key.Tab:
                OpenSection((SectionIndex + (shift ? -1 : 1) + pages.Count) % pages.Count);
                break;
            case Key.Left: return NudgeOffset(shift ? -5 : -1);
            case Key.Right: return NudgeOffset(shift ? 5 : 1);
            case Key.Up:
            case Key.PageUp: OpenSection(Math.Max(0, SectionIndex - 1)); break;
            case Key.Down:
            case Key.PageDown: OpenSection(Math.Min(pages.Count - 1, SectionIndex + 1)); break;
            case Key.Home: ShowSections(); break;
            case Key.End: OpenSection(pages.Count - 1); break;
            default: return false;
        }
        return true;
    }
}
