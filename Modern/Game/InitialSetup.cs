using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Input;
using OpenTK;
using OpenTK.Graphics;
using Osuld.Library;
using osum;
using osum.Audio;
using osum.GameModes;
using osum.GameModes.SongSelect;
using osum.Graphics;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.UI;
using static Osuld.SongLibrary;

namespace Osuld;

// Use the same screens, input dispatch, buttons and sliders as Options.
// A cancelled scan or interrupted first launch never marks setup complete.
internal sealed class InitialSetup : GameMode
{
    internal enum Page { Language, Gameplay, Beatmaps, Audio }
    internal static bool Required => !GameBase.Config.GetOptional("SetupComplete", false);
    private static bool FromOptions => Director.LastOsuMode == OsuMode.Options;
    internal Page Step { get; private set; }
    internal bool Capturing => listening.HasValue;
    internal bool Busy => operation != null;
    private static DesktopSettings Controls => GameHost.Controls;
    private static float Centre => GameBase.BaseSize.X / 2;
    private static float Mid => GameBase.BaseSize.Y / 2;
    private readonly List<(pText Text, Action Click, Action<int> Adjust)> fields = new();
    private readonly Dictionary<PlayAction, pButton> keys = new();
    private int focus = -1;
    private PlayAction? listening;
    private pButton mouse;
    private SliderControl master;
    private pTexture header;
    private Page headerStep;
    private bool redraw;
    private int slide;
    private int lastTick = -200;
    private MapSource source;
    private string folder;
    private CancellationTokenSource operation;
    private bool disposed;

    public override void Initialize()
    {
        source = (MapSource)Math.Clamp(GameBase.Config.GetOptional("MapSource", 0), 0, 2);
        folder = PathFor(source);
        Layout();
    }

    internal void Resize() => redraw = true;

    public override void Update()
    {
        // Rebuild outside input handlers. The manager may still be iterating
        // over the controls of the previous page when a button is released.
        if (redraw)
        {
            Layout();
            if (slide != 0 && !Busy)
            {
                foreach (var sprite in spriteManager.Sprites)
                {
                    if (sprite.DrawDepth is <= 0 or >= .98f) continue;
                    var target = sprite.Position;
                    sprite.Position.X += slide * 42;
                    sprite.MoveTo(target, 185, EasingTypes.In);
                    sprite.Alpha = .25f;
                    sprite.FadeIn(150);
                }
                slide = 0;
            }
        }
        base.Update();
    }

    private void Layout()
    {
        redraw = false;
        focus = -1;
        keys.Clear();
        fields.Clear();
        master = null;
        mouse = null;
        spriteManager.Clear();
        spriteManager.Add(new pSprite(TextureManager.Load(OsuTexture.songselect_background),
            FieldTypes.StandardSnapCentre, OriginTypes.Centre, ClockTypes.Mode, Vector2.Zero, 0, true,
            new Color4(56, 56, 56, 255)));
        if (header == null || headerStep != Step)
        {
            header?.Dispose();
            headerStep = Step;
            header = LocalisedSkin.Header(T("Initial setup", "Первый запуск"), $"{(int)Step + 1} / 4");
        }
        spriteManager.Add(new pSprite(header, Vector2.Zero));
        if (FromOptions || Step != Page.Language) spriteManager.Add(new BackButton((_, _) => Back(), false));

        if (Busy)
        {
            Text(SongLibrary.Busy ? T("Reading beatmaps…", "Загрузка карт…") :
                T("Opening folder…", "Открываем папку…"), Mid, 30);
            return;
        }
        if (Step == Page.Language)
        {
            Text("Language  /  Язык", Mid - 98, 36, true);
            Button("English", Mid - 24, () => Language("en"));
            Button("Русский", Mid + 42, () => Language("ru"));
            Text(T("You can change this later in Options.", "Язык можно изменить в настройках."), Mid + 112, 21);
            Focus(GameHost.Language.Name == "ru" ? 1 : 0);
            return;
        }

        switch (Step)
        {
            case Page.Gameplay: Gameplay(); break;
            case Page.Beatmaps: Beatmaps(); break;
            case Page.Audio: Audio(); break;
        }
        Button(Step == Page.Audio ? T("Finish", "Готово") : T("Next", "Далее"),
            GameBase.BaseSize.Y - 43, Next, selected: true);
    }

    private pText Text(string text, float y, int size, bool heading = false)
    {
        var label = new pText(text, size, new Vector2(Centre, y), .6f, true, heading ? Color4.White : Color4.LightGray)
            { Origin = OriginTypes.Centre, Bold = heading, TextShadow = true };
        label.Fit(GameBase.BaseSize.X - 100, size + 8);
        spriteManager.Add(label);
        return label;
    }

    private pButton Button(string text, float y, Action click, float offset = 0, float width = 334, bool selected = false)
    {
        var button = new pButton(text, new Vector2(Centre + offset, y), new Vector2(width, 50), Color4.White, (_, _) =>
        {
            if (redraw || Busy) return;
            Focus(-1);
            CancelBinding();
            click();
        });
        if (selected) button.s_BackingPlate.Texture = TextureManager.Load(OsuTexture.notification_button_yes);
        button.s_BackingPlate.Scale = new Vector2(width / (button.s_BackingPlate.TextureWidth * GameBase.SpriteToBaseRatio), .92f);
        button.s_Text.Fit(width - 28, 36);
        fields.Add((button.s_Text, click, null));
        spriteManager.Add(button);
        return button;
    }

    private SliderControl Slider(float y, string name, int value, Action<int> set)
    {
        string Caption(int n) => $"{name}   {n}%";
        SliderControl slider = null;
        slider = new SliderControl(Caption(value), value / 100f, new Vector2(Centre, y), level =>
        {
            int next = (int)Math.Round(level * 100);
            if (slider == null || value == next) return;
            value = next;
            set(value);
            slider.Text.Text = Caption(value);
        });
        slider.DrawDepth = .45f;
        slider.Text.Fit(316, 36);
        fields.Add((slider.Text, null, delta => slider.Seek((value + delta) / 100f)));
        spriteManager.Add(slider);
        return slider;
    }

    private void Language(string language)
    {
        GameHost.ChangeLanguage(language);
        Go(Page.Gameplay);
    }

    private void Gameplay()
    {
        Text(T("Gameplay", "Игра"), Mid - 132, 34, true);
        float y = Mid - 77;
        if (GameHost.Mobile)
        {
            Toggle("GuideFingers", T("Finger guides", "Подсказки для пальцев"), y);
            Toggle("EasyMode", T("Start on Easy", "Начинать с лёгкого режима"), y + 61);
        }
        else
        {
            foreach (var action in new[] { PlayAction.Hit1, PlayAction.Hit2 })
            {
                var button = Button("", y, () => { listening = action; KeyLabels(); },
                    action == PlayAction.Hit1 ? -91 : 91, 174);
                keys.Add(action, button);
            }
            KeyLabels();
            mouse = Button("", y + 60, () => { Controls.ToggleMouse(); SyncMouse(); });
            SyncMouse();
        }
        Slider(y + 117, T("Background dim", "Затемнение фона"), Controls.BackgroundDim, Controls.SetBackgroundDim);
        if (!GameHost.Mobile)
        {
            pButton fps = null;
            fps = Button(FrameCaption(), y + 173, () =>
            {
                var limits = DesktopSettings.FrameLimits;
                Controls.SetFrameLimit(limits[(limits.IndexOf(Controls.FrameLimit) + 1) % limits.Length]);
                fps.s_Text.Text = FrameCaption();
            });
            Text(T("Select a hit key to rebind it.", "Нажмите на клавишу удара, чтобы заменить её."), y + 212, 18);
        }
        else Text(T("Tap the circles to the beat.", "Нажимайте на круги в ритм музыки."), y + 183, 21);
    }

    private void Toggle(string key, string title, float y)
    {
        bool enabled = GameBase.Config.GetValue(key, false);
        var button = Button(title, y, () =>
        {
            GameBase.Config.SetValue(key, !enabled);
            redraw = true;
        });
        button.SetStatus(enabled);
    }

    private static string FrameCaption() => T("FPS limit", "Лимит FPS") + "   " +
        (Controls.FrameLimit == 0 ? T("Unlimited", "Без ограничений") : Controls.FrameLimit.ToString());

    internal void SyncMouse()
    {
        if (mouse != null) mouse.s_Text.Text = T("Mouse buttons", "Кнопки мыши") + "   " +
            (Controls.MouseButtons ? T("On", "Вкл.") : T("Off", "Выкл."));
    }

    private void KeyLabels()
    {
        foreach (var (action, button) in keys)
        {
            int n = action == PlayAction.Hit1 ? 1 : 2;
            button.s_Text.Text = listening == action ? T("Press a key", "Нажмите клавишу") :
                T($"Hit {n}", $"Удар {n}") + "   " + Controls.Label(action);
            button.s_Text.Colour = listening == action ? Color4.Yellow : Color4.White;
        }
    }

    internal void CaptureKey(PhysicalKey key)
    {
        if (listening is not { } action) return;
        if (key == PhysicalKey.Escape || Controls.Bind(action, key)) CancelBinding();
        else keys[action].s_Text.Text = T("Try another key", "Другая клавиша");
    }

    internal void CancelBinding()
    {
        if (!Capturing) return;
        listening = null;
        KeyLabels();
    }

    private void Beatmaps()
    {
        Text(T("Beatmap source", "Источник карт"), Mid - 130, 34, true);
        foreach (var kind in Enum.GetValues<MapSource>())
        {
            Button(kind == MapSource.Local ? T("Local", "Локальные") : Label(kind), Mid - 70,
                () => Choose(kind), ((int)kind - 1) * 186, 178, source == kind);
        }
        var hint = source switch
        {
            MapSource.Lazer => T("Select the folder with client.realm and files.", "Нужна папка с client.realm и files."),
            MapSource.Stable => T("Select osu!stable or its Songs folder.", "Нужна папка osu!stable или Songs."),
            _ => T("Use the built-in maps or choose your own folder.", "Играйте со встроенными картами или выберите свою папку.")
        };
        Text(hint, Mid - 19, 20);
        string location = folder == Local ? T("Default local folder", "Стандартная папка карт")
            : string.IsNullOrEmpty(folder) ? T("No folder selected", "Папка не выбрана")
            : GameHost.Mobile ? T("Offline copy", "Локальная копия") : folder;
        var path = Text(location, Mid + 19, 20);
        path.TextBounds.X = GameBase.BaseSize.X - 100;
        path.TextAlignment = osum.Graphics.Renderers.TextAlignment.Path;
        Button(GameHost.Mobile ? T("Copy folder…", "Скопировать папку…") : T("Choose folder…", "Выбрать папку…"),
            Mid + 80, () => Choose(source, true));
    }

    private async void Choose(MapSource kind, bool browse = false)
    {
        if (Busy) return;
        if (!browse && kind == MapSource.Local)
        {
            source = kind;
            folder = Local;
            redraw = true;
            return;
        }
        using var request = new CancellationTokenSource();
        operation = request;
        redraw = true;
        try
        {
            // Let the release event finish before opening a modal OS picker.
            await System.Threading.Tasks.Task.Yield();
            string root = await MapFolders.Choose(kind, request.Token);
            if (!disposed && !request.IsCancellationRequested && root != null)
            {
                source = kind;
                folder = root;
            }
        }
        finally
        {
            operation = null;
            redraw = true;
        }
    }

    private void Audio()
    {
        Text(T("Sound", "Звук"), Mid - 131, 34, true);
        master = Slider(Mid - 66, T("Master volume", "Общая громкость"), Controls.MasterVolume, Controls.SetMasterVolume);
        Slider(Mid - 5, T("Music", "Музыка"), (int)Math.Round(AudioEngine.Music.MaxVolume * 100), v =>
        {
            GameBase.Config.SetValue("VolumeMusic", v);
            AudioEngine.Music.MaxVolume = v / 100f;
        });
        Slider(Mid + 56, T("Effects", "Эффекты"), (int)Math.Round(AudioEngine.Effect.Volume * 100), v =>
        {
            GameBase.Config.SetValue("VolumeEffect", v);
            AudioEngine.Effect.Volume = v / 100f;
            if (Clock.Time - lastTick < 180) return;
            lastTick = Clock.Time;
            AudioEngine.PlaySample(OsuSamples.HitNormal);
        });
        Text(T($"Tracks loaded: {Songs.Count}", $"Загружено треков: {Songs.Count}"), Mid + 102, 20);
        Text(T("You can change everything in Options.", "Все параметры можно изменить в настройках."), Mid + 132, 18);
    }

    internal void SyncVolume() => master?.Seek(Controls.MasterVolume / 100f);

    private void Go(Page page)
    {
        slide = page > Step ? 1 : -1;
        Step = page;
        redraw = true;
    }

    private async void Next()
    {
        if (Busy || disposed) return;
        CancelBinding();
        switch (Step)
        {
            case Page.Gameplay:
                Go(Page.Beatmaps);
                break;
            case Page.Beatmaps:
                if (string.IsNullOrEmpty(folder)) { Choose(source, true); return; }
                using (var request = new CancellationTokenSource())
                {
                    operation = request;
                    redraw = true;
                    try
                    {
                        if (await Select(source, folder, request.Token) && !disposed) Go(Page.Audio);
                    }
                    finally
                    {
                        operation = null;
                        redraw = true;
                    }
                }
                break;
            case Page.Audio:
                GameBase.Config.SetValue("SetupComplete", true);
                GameBase.Config.SaveConfig();
                Director.ChangeMode(FromOptions ? OsuMode.Options : OsuMode.MainMenu);
                break;
        }
    }

    internal void Back()
    {
        if (Busy) { operation.Cancel(); return; }
        if (Capturing) { CancelBinding(); return; }
        if (Step != Page.Language) Go(Step - 1);
        else if (FromOptions) Director.ChangeMode(OsuMode.Options);
    }

    private void Focus(int index)
    {
        if (focus >= 0) fields[focus].Text.Colour = Color4.White;
        focus = index;
        if (focus >= 0) fields[focus].Text.Colour = Color4.Yellow;
    }

    internal void Navigate(Key key, bool shift)
    {
        if (redraw || Busy || fields.Count == 0) return;
        switch (key)
        {
            case Key.Tab:
            case Key.Up:
            case Key.Down:
            case Key.Left:
            case Key.Right:
                int direction = key is Key.Up or Key.Left || (key == Key.Tab && shift) ? -1 : 1;
                if (key is Key.Left or Key.Right && focus >= 0 && fields[focus].Adjust != null)
                    fields[focus].Adjust(direction * (shift ? 1 : 5));
                else
                    Focus((focus < 0 && direction < 0 ? fields.Count - 1 : focus + direction + fields.Count) % fields.Count);
                break;
            case Key.Enter:
            case Key.Space:
                var click = focus < 0 ? null : fields[focus].Click;
                if (click != null) click();
                else Next();
                break;
        }
    }

    public override void Dispose()
    {
        disposed = true;
        operation?.Cancel();
        base.Dispose();
        header?.Dispose();
    }
}
