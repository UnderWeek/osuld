using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using OpenTK.Graphics.OpenGL;
using osum;
using osum.Audio;
using osum.GameModes;
using osum.GameModes.Play;
using osum.GameModes.SongSelect;
using osum.GameModes.Store;
using Osuld.Library;
using SkiaSharp;
using PointF = System.Drawing.PointF;
using OptionsScreen = osum.GameModes.Options.Options;

namespace Osuld;

// Implemented by the desktop host. Mobile and headless hosts retain
// their platform render clocks.
public interface IDesktopFrameScheduler
{
    void SetLimit(int framesPerSecond);
    void FrameRendered();
}

public sealed class GameApp : Application
{
    public static Func<MapEntry, double?> CalculateStars { internal get; set; }
    public static Func<MapEntry, uint, double?> CalculateModStars { internal get; set; }
    public static Func<System.IO.Stream, string, CancellationToken, IVideoDecoder> OpenVideo { internal get; set; }
    public static IDesktopFrameScheduler FrameScheduler { internal get; set; }
    public static Func<TopLevel, Point?> CursorPosition { internal get; set; }
    private static GameView view;
    public override void Initialize() => Name = "osuld";

    public override void OnFrameworkInitializationCompleted()
    {
        view = new GameView();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            DesktopWarmup.Start();
            // The game surface is the entire client area. All menus are game sprites.
            var window = new Window
            {
                Title = "osuld", MinWidth = DesktopSettings.MinWidth, MinHeight = DesktopSettings.MinHeight,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Template = new FuncControlTemplate<Window>((_, _) => view)
            };
            ApplyWindowSize(window, false);
            if (GameHost.Controls.Fullscreen) window.WindowState = WindowState.FullScreen;
            void ApplyLimit(int limit) =>
                FrameScheduler?.SetLimit(window.WindowState == WindowState.Minimized ? 15 : limit);
            GameHost.Controls.FrameLimitChanged += ApplyLimit;
            ApplyLimit(GameHost.Controls.FrameLimit);
            window.Resized += (_, args) =>
            {
                if (window.WindowState == WindowState.Normal && args.Reason != WindowResizeReason.DpiChange)
                    GameHost.Controls.RememberSize((int)Math.Round(args.ClientSize.Width), (int)Math.Round(args.ClientSize.Height));
            };
            window.PropertyChanged += (_, change) =>
            {
                if (change.Property != Window.WindowStateProperty) return;
                ApplyLimit(GameHost.Controls.FrameLimit);
                if (window.WindowState == WindowState.Minimized) return;
                GameHost.Controls.SetFullscreen(window.WindowState == WindowState.FullScreen);
                if (Director.CurrentMode is OptionsScreen options) options.UpdateFullscreen();
            };
            window.Deactivated += (_, _) => Suspend();
            window.Activated += (_, _) => Resume();
            desktop.Exit += (_, _) => Shutdown();
            desktop.MainWindow = window;
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
            single.MainView = view;
        base.OnFrameworkInitializationCompleted();
    }

    // Only sandboxed mobile platforms require a system document grant.
    internal static async Task<bool> ChooseMobileFiles(MapSource kind, bool localFolder, CancellationToken token)
    {
        if (!GameHost.Mobile) return false;
        var storage = TopLevel.GetTopLevel(view).StorageProvider;
        string root = SongLibrary.Local;
        if (kind == MapSource.Local && !localFolder)
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = true, Title = "Import .osz",
                FileTypeFilter = [new FilePickerFileType("osu! beatmaps") { Patterns = ["*.osz"], AppleUniformTypeIdentifiers = ["public.data"] }]
            });
            if (files.Count == 0) return false;
            foreach (var file in files)
            {
                using var item = file;
                await using var stream = await file.OpenReadAsync();
                await SongLibrary.Import(stream, file.Name, token);
            }
        }
        else
        {
            using var folder = (await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = kind == MapSource.Lazer ? "osu!lazer • client.realm + files" : "osu! • Songs"
            })).FirstOrDefault();
            if (folder == null) return false;
            root = await MobileFolders.Copy(folder, kind, SongLibrary.Local, SongLibrary.Cache, token);
        }
        return await SongLibrary.Select(kind, root, token);
    }

    internal static void OpenLink(Uri uri) => TopLevel.GetTopLevel(view)?.Launcher.LaunchUriAsync(uri);
    private static void ApplyWindowSize(Window window, bool reset)
    {
        var screen = (reset ? window.Screens.ScreenFromWindow(window) : null) ?? window.Screens.Primary;
        // Store logical client units. Reserve space for the title bar on
        // the current monitor, including after a change of display scale.
        var size = screen is { Scaling: > 0, WorkingArea.Width: > 0, WorkingArea.Height: > 0 }
            ? GameHost.Controls.WindowSize((int)(screen.WorkingArea.Width / screen.Scaling),
                (int)(screen.WorkingArea.Height / screen.Scaling) - 36, reset)
            : GameHost.Controls.WindowSize(DesktopSettings.DefaultWidth, DesktopSettings.DefaultHeight, reset);
        window.Width = size.Width;
        window.Height = size.Height;
    }

    internal static void ResetWindowSize()
    {
        if (TopLevel.GetTopLevel(view) is not Window window) return;
        window.WindowState = WindowState.Normal;
        ApplyWindowSize(window, true);
    }
    public static void Suspend() => view?.Suspend();
    public static void Resume() => view?.Resume();
    internal static void ToggleFullscreen() => view?.ToggleFullscreen();
    public static bool Back() => view?.Back() ?? false;
    public static void Shutdown()
    {
        SongLibrary.Cancel();
        GameBase.Config?.SaveConfig();
        ModernAudio.Shutdown();
    }
}

internal sealed class GameView : GameSurface
{
    private readonly GameHost game = new();
    private readonly HashSet<Key> pressedCommands = new();
    private readonly HashSet<PhysicalKey> heldKeys = new();
    private static DesktopSettings Bindings => GameHost.Controls;
    private Player retryOwner;
    private int retryTime;
    private bool toggleHeld;
    private double volumeDelta;
    private int lastWheelTime, lastVolumeStep;
    private DesktopIndicators indicators;
    private PlayCursor gameCursor;
    private Cursor hiddenCursor;
    private bool cursorUnavailable;
    private PointF pointer;
    private Point? aim;
    private IPointer aimDevice;
    private IPointer penContact;
    private PointF? secondContact;
    private Player contactOwner;
    private bool StreamPlay => !GameHost.Mobile && Director.CurrentMode is Player player &&
        !player.IsPaused && !player.Completed && !Player.Autoplay && Player.Beatmap?.IsStandard == false;
    private PointF Secondary => contactOwner == Director.CurrentMode && StreamPlay ? secondContact ?? pointer : pointer;

    private TopLevel top;
    private bool initialized;
    private WindowState beforeFullscreen;
    private const int Left = -1, Right = -2, Hit1 = -3, Hit2 = -4, Pen = -5;
    private static SongSelectMode Picker => Director.CurrentMode as SongSelectMode;
    private static StoreMode Store => Director.CurrentMode as StoreMode;
    private static bool CanNavigate => !Director.IsTransitioning && GameBase.ActiveNotification == null && !GameBase.GloballyDisableInput;

    internal GameView()
    {
        Focusable = true;
        AttachedToVisualTree += (_, _) =>
        {
            top = TopLevel.GetTopLevel(this);
            top.RequestAnimationFrame(Frame);
            Focus();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            top = null;
            Cursor = null;
            gameCursor?.Dispose();
            gameCursor = null;
            hiddenCursor?.Dispose();
            hiddenCursor = null;
        };
        PointerPressed += (_, e) =>
        {
            if (!initialized || !Target.Contains(e.GetPosition(this))) return;
            if (!GameHost.Mobile && e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.XButton1Pressed)
            {
                if (Bindings.MouseBack && Director.CurrentOsuMode is OsuMode.MainMenu or OsuMode.SongSelect
                    or OsuMode.Options or OsuMode.Store or OsuMode.Results or OsuMode.Credits)
                    Back();
                e.Handled = true;
                return;
            }
            if (Director.CurrentMode is OptionsScreen settings) settings.CancelBinding();
            Focus();
            e.Pointer.Capture(this);
            Track(e, true);
        };
        PointerEntered += (_, e) =>
        {
            if (initialized && IsAimDevice(e.Pointer)) AimAt(e.Pointer, e.GetPosition(this));
        };
        PointerMoved += (_, e) => Track(e, false);
        PointerExited += (_, e) =>
        {
            if (e.Pointer != aimDevice) return;
            aim = null;
            aimDevice = null;
            Picker?.HoverChart(-1, -1);
        };
        PointerReleased += (_, e) =>
        {
            Track(e, false);
            if (e.Pointer == penContact) ReleasePen();
            else if (!IsAimDevice(e.Pointer)) game.Input.Up(e.Pointer.Id);
            var state = e.GetCurrentPoint(this).Properties;
            if (!state.IsLeftButtonPressed && !state.IsRightButtonPressed) e.Pointer.Capture(null);
        };
        PointerCaptureLost += (_, e) =>
        {
            if (e.Pointer.Type == PointerType.Mouse) { game.Input.Up(Left); game.Input.Up(Right); }
            else if (e.Pointer == penContact) ReleasePen();
            else if (!IsAimDevice(e.Pointer)) game.Input.Up(e.Pointer.Id);
        };
        PointerWheelChanged += (_, e) =>
        {
            if (!initialized) return;
            bool alt = (e.KeyModifiers & KeyModifiers.Alt) != 0;
            bool overField = Target.Contains(e.GetPosition(this));
            if (!GameHost.Mobile && (alt || overField && Bindings.WheelVolume && Director.CurrentOsuMode == OsuMode.Play))
            {
                // Some platforms turn Shift+wheel into a horizontal wheel.
                bool fine = (e.KeyModifiers & KeyModifiers.Shift) != 0;
                double delta = fine && e.Delta.Y == 0 ? e.Delta.X : e.Delta.Y;
                AdjustWheelVolume(delta, fine ? 1 : Bindings.VolumeStep);
                e.Handled = true;
                return;
            }
            volumeDelta = 0;
            if (!CanNavigate || !overField) return;
            float amount = (float)e.Delta.Y;
            if (!GameHost.Mobile && Picker?.Browsing != false) amount *= Bindings.ScrollSpeed / 100f;
            Picker?.Scroll(amount);
            Store?.Scroll(amount);
            if (Director.CurrentMode is osum.GameModes.Options.Options options) options.Scroll(amount);
        };
        KeyDown += KeyPressed;
        KeyUp += (_, e) =>
        {
            pressedCommands.Remove(e.Key);
            heldKeys.Remove(e.PhysicalKey);
            if (IsMouseToggle(e)) toggleHeld = false;
            if (e.PhysicalKey == Bindings[PlayAction.Anchor]) ReleaseAnchor();
            if (e.PhysicalKey == Bindings[PlayAction.Retry]) retryOwner = null;
            int key = HitKey(e);
            if (key != 0) game.Input.Up(key);
        };
        TextInput += (_, e) =>
        {
            if (CanNavigate && Picker?.Browsing == true && !string.IsNullOrEmpty(e.Text))
                Picker.TypeSearch(e.Text);
        };
    }

    private void AdjustWheelVolume(double delta, int step)
    {
        if (delta == 0 || !double.IsFinite(delta)) return;
        int now = osum.Helpers.Clock.Time;
        if (now - lastWheelTime > 250 || step != lastVolumeStep || volumeDelta * delta < 0)
            volumeDelta = 0;
        lastVolumeStep = step;
        lastWheelTime = now;
        // Accumulate partial notches from touchpads. Reversing direction
        // should respond immediately, even at the ends of the volume range.
        volumeDelta += Math.Clamp(delta, -100, 100) * step;
        int amount = (int)Math.Truncate(volumeDelta + Math.Sign(volumeDelta) * 1e-7);
        if (amount == 0) return;
        volumeDelta -= amount;
        AdjustVolume(amount);
    }

    private void AdjustVolume(int amount)
    {
        Bindings.SetMasterVolume(Bindings.MasterVolume + amount);
        VolumeChanged();
    }

    private void VolumeChanged()
    {
        if (Director.CurrentMode is OptionsScreen options) options.SyncVolume();
        indicators?.ShowVolume();
    }

    private void Frame(TimeSpan now)
    {
        if (top == null) return;
        long start = FrameProbe.Start();
        if (!initialized)
        {
            GameBase.NativeSize = GameHost.Viewport(Bounds.Width, Bounds.Height);
            game.Run();
            if (!GameHost.Mobile)
            {
                osum.Graphics.pTexture.PrepareSheet("notification");
                osum.Graphics.pTexture.PrepareSheet("hit");
                indicators = new DesktopIndicators();
            }
            initialized = true;
            SongLibrary.Initialize();
            Focus();
        }
        // Preserve the playing field during a song. Only the presentation and
        // inverse pointer transforms change until the player returns to a menu.
        if (CanNavigate && !osum.Input.InputManager.IsPressed &&
            Director.CurrentOsuMode is OsuMode.MainMenu or OsuMode.SongSelect or OsuMode.Store or OsuMode.Options)
            game.Resize(Bounds.Width, Bounds.Height);
        // Absolute tablet drivers can move the system cursor without
        // delivering a move event. Keep held slider contacts at that cursor.
        if (!GameHost.Mobile && Director.CurrentMode is Player { IsPaused: false } play &&
            play.Mods.Has(PlayMods.RX | PlayMods.FL))
            play.HitObjectManager.SetAim(SyncKeyboardAim() ? pointer : null);
        else if (GameApp.CursorPosition != null && (game.Input.IsHeld(Hit1) || game.Input.IsHeld(Hit2)))
            SyncKeyboardAim();
        indicators?.Update(Meter.Rate);
        game.Update();
        UpdateCursor();
        if (retryOwner != null)
        {
            if (retryOwner != Director.CurrentMode || !CanNavigate || retryOwner.Completed || retryOwner.IsPaused) retryOwner = null;
            else if (osum.Helpers.Clock.Time - retryTime >= Bindings.RetryDelay)
            {
                retryOwner = null;
                game.Input.ReleaseAll();
                Director.ChangeMode(OsuMode.Play);
                AudioEngine.PlaySample(OsuSamples.MenuHit);
            }
        }
        if (secondContact != null && (!StreamPlay || contactOwner != Director.CurrentMode))
            ReleaseAnchor();
        FrameProbe.End(start, "update");
        InvalidateVisual();
        top?.RequestAnimationFrame(Frame);
    }

    private void UpdateCursor()
    {
        if (!GameHost.Mobile && Director.CurrentMode is Player { IsPaused: false, Completed: false } player &&
            player.Mods.Has(PlayMods.AP | PlayMods.CM))
        {
            hiddenCursor ??= new Cursor(StandardCursorType.None);
            if (Cursor != hiddenCursor) Cursor = hiddenCursor;
            return;
        }
        bool show = Bindings.GameCursor && !cursorUnavailable && !GameHost.Mobile && !Player.Autoplay &&
            Director.CurrentOsuMode == OsuMode.Play && Director.CurrentMode is Player { IsPaused: false, Completed: false };
        if (!show)
        {
            if (Cursor != null) Cursor = null;
            return;
        }
        if (gameCursor?.Size != Bindings.CursorSize || gameCursor.Tint != Bindings.CursorColour)
        {
            Cursor = null;
            gameCursor?.Dispose();
            gameCursor = null;
            try { gameCursor = new PlayCursor(Bindings.CursorSize, Bindings.CursorColour); }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
            {
                cursorUnavailable = true;
                return;
            }
        }
        if (Cursor != gameCursor.Pointer) Cursor = gameCursor.Pointer;
    }

    private static bool IsAimDevice(IPointer device) => device.Type == PointerType.Mouse ||
        (!GameHost.Mobile && device.Type == PointerType.Pen);

    // Hover and contact are independent. In particular a hovering tablet
    // updates both keyboard contacts even with pen clicks disabled.
    private void AimAt(IPointer device, Point local)
    {
        aimDevice = device;
        aim = local;
        pointer = ToGame(local);
        Picker?.HoverChart(pointer.X, pointer.Y);
        game.Input.Move(Hit1, pointer);
        game.Input.Move(Hit2, Secondary);
    }

    private bool SyncKeyboardAim()
    {
        // A key event has no coordinates. Use the same window-to-field
        // transform as pointer events, including before the first move.
        Point? local = aim;
        if (top != null && GameApp.CursorPosition?.Invoke(top) is { } client)
            local = top.TranslatePoint(client, this);
        if (local is not { } p) return false;
        AimAt(aimDevice, p);
        return Target.Contains(p);
    }

    private void Track(PointerEventArgs e, bool down)
    {
        if (!initialized) return;
        var state = e.GetCurrentPoint(this);
        if (!IsAimDevice(e.Pointer))
        {
            var touch = ToGame(state.Position);
            if (down) game.Input.Down(e.Pointer.Id, touch);
            else game.Input.Move(e.Pointer.Id, touch);
            return;
        }

        AimAt(e.Pointer, state.Position);
        if (!Bindings.MouseButtons && Director.CurrentOsuMode == OsuMode.Play &&
            Director.CurrentMode is Player { IsPaused: false } player)
        {
            if (down && CanNavigate && (e.Pointer.Type == PointerType.Pen || state.Properties.IsLeftButtonPressed)
                && player.PauseButtonAt(pointer)) player.menu?.ShowMenu();
            return;
        }

        if (e.Pointer.Type == PointerType.Pen)
        {
            if (down)
            {
                penContact = e.Pointer;
                game.Input.Down(Pen, pointer);
            }
            else if (e.Pointer == penContact) game.Input.Move(Pen, pointer);
            return;
        }

        // Avalonia reports a second mouse button as a move with a button
        // transition. Only an actual press may start a new contact.
        var properties = state.Properties;
        MouseButton(Left, properties.IsLeftButtonPressed, down || properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed);
        MouseButton(Right, properties.IsRightButtonPressed, down || properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed);
    }

    private void MouseButton(int button, bool held, bool pressed)
    {
        if (!held) { game.Input.Up(button); return; }
        var position = button == Right ? Secondary : pointer;
        if (pressed) game.Input.Down(button, position);
        game.Input.Move(button, position);
    }

    private void ReleasePen()
    {
        penContact = null;
        game.Input.Up(Pen);
    }

    private void ReleaseAnchor()
    {
        if (secondContact == null) return;
        secondContact = null;
        contactOwner = null;
        game.Input.Move(Hit2, pointer);
        game.Input.Move(Right, pointer);
    }

    private static int HitKey(KeyEventArgs e) => e.PhysicalKey == Bindings[PlayAction.Hit1] ? Hit1
        : e.PhysicalKey == Bindings[PlayAction.Hit2] ? Hit2 : 0;

    private static bool IsMouseToggle(KeyEventArgs e) => !GameHost.Mobile &&
        (e.PhysicalKey == PhysicalKey.F10 || e.Key == Key.F10);

    private async void Paste()
    {
        var mode = Director.CurrentMode;
        if (top?.Clipboard == null) return;
        try
        {
            string value = await top.Clipboard.TryGetTextAsync();
            if (mode != Director.CurrentMode || !CanNavigate || string.IsNullOrWhiteSpace(value)) return;
            Store?.PastePath(value);
            Picker?.TypeSearch(value);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            GameBase.Notify(SongLibrary.T("Unable to paste text.", "Не удалось вставить текст."));
        }
    }

    internal void ToggleFullscreen()
    {
        if (top is not Window w) return;
        if (w.WindowState == WindowState.FullScreen) w.WindowState = beforeFullscreen;
        else
        {
            beforeFullscreen = w.WindowState;
            w.WindowState = WindowState.FullScreen;
        }
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (!initialized) return;
        if (IsMouseToggle(e))
        {
            e.Handled = true;
            if (toggleHeld) return;
            toggleHeld = true;
            if (Director.CurrentMode is OptionsScreen screen) screen.ToggleMouse();
            else
            {
                Bindings.ToggleMouse();
                indicators?.ShowClicks();
            }
            if (!Bindings.MouseButtons && Director.CurrentMode is Player { IsPaused: false })
            {
                game.Input.Up(Left);
                game.Input.Up(Right);
                ReleasePen();
            }
            return;
        }
        bool repeated = e.PhysicalKey != PhysicalKey.None && !heldKeys.Add(e.PhysicalKey);
        if (CanNavigate && Director.CurrentMode is OptionsScreen settings && settings.CaptureKey(e.PhysicalKey))
        {
            e.Handled = true;
            return;
        }
        if (!GameHost.Mobile && e.Key is Key.Up or Key.Down &&
            (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.Alt)
        {
            volumeDelta = 0;
            int step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 1 : Bindings.VolumeStep;
            AdjustVolume(e.Key == Key.Up ? step : -step);
            e.Handled = true;
            return;
        }
        if (repeated && Director.CurrentMode is Player)
        {
            e.Handled = true;
            return;
        }
        bool command = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        if ((command || e.Key is Key.Enter or Key.Escape or Key.F1 or Key.F11 or Key.F5 or Key.F2) && !pressedCommands.Add(e.Key))
        {
            e.Handled = true;
            return;
        }

        if ((e.Key == Key.F11 || (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Alt)) && top is Window)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }
        if (GameBase.ActiveNotification is { } alert)
        {
            if (e.Key is Key.Escape or Key.Enter) alert.Answer(e.Key == Key.Enter);
            return;
        }
        if (e.Key == Key.Escape) { e.Handled = Back(); return; }
        if (!CanNavigate) return;
        if (Picker is { } menu && !command &&
            menu.HandleModKey(e.Key == Key.F1 ? PhysicalKey.F1 : e.PhysicalKey, e.KeyModifiers.HasFlag(KeyModifiers.Shift), repeated))
        {
            e.Handled = true;
            return;
        }
        if (command)
        {
            bool Shortcut(Key logical, PhysicalKey physical) =>
                e.Key == logical || (e.Key is < Key.A or > Key.Z && e.PhysicalKey == physical);
            bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            if (e.Key == Key.Enter && Picker is { } watch) watch.Watch(shift);
            else if (!GameHost.Mobile && shift && Shortcut(Key.M, PhysicalKey.M))
            {
                volumeDelta = 0;
                Bindings.ToggleMute();
                VolumeChanged();
            }
            else if (!GameHost.Mobile && shift && Shortcut(Key.F, PhysicalKey.F))
            {
                Bindings.ToggleFps();
                if (Director.CurrentMode is OptionsScreen screen) screen.SyncFps();
            }
            else if (e.Key == Key.Back && Picker?.Browsing == true) Picker.ClearSearch();
            else if (e.PhysicalKey == PhysicalKey.Digit0 && top is Window && Director.CurrentMode is not Player)
                GameApp.ResetWindowSize();
            else if (Shortcut(Key.V, PhysicalKey.V) && (Store != null || Picker?.Browsing == true)) Paste();
            else if (Shortcut(Key.F, PhysicalKey.F) && Picker?.Browsing == true) Picker.BeginSearch();
            else if (e.PhysicalKey == PhysicalKey.Comma && !GameHost.Mobile &&
                     (Picker?.Browsing == true || Director.CurrentOsuMode == OsuMode.MainMenu))
                OptionsScreen.OpenDesktop();
            else if (Shortcut(Key.O, PhysicalKey.O) && (Picker?.Browsing == true || Director.CurrentOsuMode == OsuMode.MainMenu))
            {
                if (Picker != null) Picker.OpenStore();
                else Director.ChangeMode(OsuMode.Store);
            }
            else return;
            e.Handled = true;
            return;
        }
        if (Director.CurrentOsuMode == OsuMode.MainMenu && e.Key == Key.Enter)
            Director.ChangeMode(OsuMode.SongSelect);
        else if (e.PhysicalKey == PhysicalKey.Tab && e.KeyModifiers == KeyModifiers.Shift &&
                 Director.CurrentOsuMode == OsuMode.Play && !GameHost.Mobile)
        {
            if (Director.CurrentMode is Player { Assisted: true } assist) assist.AssistHud = !assist.AssistHud;
            else Bindings.ToggleHud();
        }
        else if (Director.CurrentMode is OptionsScreen options)
        {
            e.Handled = options.Navigate(e.Key, (e.KeyModifiers & KeyModifiers.Shift) != 0);
            return;
        }
        else if (Picker is { } picker)
        {
            switch (e.Key)
            {
                case Key.Enter: picker.StartSelected(); break;
                case Key.Up: picker.Navigate(-1); break;
                case Key.Down: picker.Navigate(1); break;
                case Key.PageUp: picker.Navigate(-5); break;
                case Key.PageDown: picker.Navigate(5); break;
                case Key.Home: picker.Navigate(int.MinValue); break;
                case Key.End: picker.Navigate(int.MaxValue); break;
                case Key.Left: picker.ChangeVariant(-1); break;
                case Key.Right: picker.ChangeVariant(1); break;
                case Key.Back: picker.Backspace(); break;
                case Key.F2 when picker.Browsing: picker.RandomSong(); break;
                case Key.F5 when picker.Browsing: _ = SongLibrary.Refresh(); break;
                default: return;
            }
        }
        else if (Store is { } store)
        {
            switch (e.Key)
            {
                case Key.Up: store.Navigate(-1); break;
                case Key.Down: store.Navigate(1); break;
                case Key.Enter: store.Confirm(); break;
                case Key.Back: store.UpDirectory(); break;
                default: return;
            }
        }
        else if (Director.CurrentOsuMode == OsuMode.Play && e.PhysicalKey == Bindings[PlayAction.Pause]) Back();
        else if (Director.CurrentOsuMode == OsuMode.Play && e.PhysicalKey == Bindings[PlayAction.Retry] &&
                 Director.CurrentMode is Player active && !active.Completed && !active.IsPaused)
        {
            retryOwner = active;
            retryTime = osum.Helpers.Clock.Time;
        }
        else if (StreamPlay && e.PhysicalKey == Bindings[PlayAction.Anchor] && SyncKeyboardAim())
        {
            // Pin a second aim point without generating a press.
            secondContact ??= pointer;
            contactOwner = (Player)Director.CurrentMode;
        }
        else if (Director.CurrentMode is Player { IsPaused: false } playing && HitKey(e) != 0)
        {
            if (playing.Mods.Has(PlayMods.AP))
            {
                var target = playing.HitObjectManager.CursorAt(osum.Helpers.Clock.AudioTime);
                var p = GameBase.GamefieldToStandard(target) * GameBase.BaseToNativeRatio;
                game.Input.Down(HitKey(e), new PointF(p.X, p.Y));
            }
            else if (SyncKeyboardAim()) game.Input.Down(HitKey(e), HitKey(e) == Hit2 ? Secondary : pointer);
        }
        else return;
        e.Handled = true;
    }

    private bool resumeMusic;
    public void Resume()
    {
        if (!GameHost.Mobile) Bindings.SetInactive(false);
        if (resumeMusic) AudioEngine.Music?.Play();
        resumeMusic = false;
    }
    public bool Back()
    {
        if (!CanNavigate) return true;
        retryOwner = null;
        if (Picker != null) Picker.GoBack();
        else if (Store != null) Store.GoBack();
        else if (Director.CurrentMode is OptionsScreen options) options.GoBack();
        else if (Director.CurrentMode is Tutorial tutorial) tutorial.RequestExit();
        else if (Director.CurrentMode is Player { Watching: true }) Director.ChangeMode(OsuMode.SongSelect);
        else if (Director.CurrentOsuMode == OsuMode.Play && Director.CurrentMode is Player player) player.menu?.Toggle();
        else if (Director.CurrentOsuMode == OsuMode.Credits) Director.ChangeMode(OsuMode.Options);
        else if (Director.CurrentMode is osum.GameModes.MainMenu.MainMenu menu) return menu.BackToLogo();
        else Director.ChangeMode(Director.CurrentOsuMode == OsuMode.Results ? OsuMode.SongSelect : OsuMode.MainMenu);
        return true;
    }

    public void Suspend()
    {
        volumeDelta = 0;
        if (!GameHost.Mobile) Bindings.SetInactive(true);
        pressedCommands.Clear();
        heldKeys.Clear();
        retryOwner = null;
        aim = null;
        aimDevice = penContact = null;
        toggleHeld = false;
        if (Director.CurrentMode is OptionsScreen options) options.CancelBinding();
        game.Input.ReleaseAll();
        ReleaseAnchor();
        if ((GameHost.Mobile || Bindings.PauseOnFocusLoss) && Director.CurrentOsuMode == OsuMode.Play &&
            Director.CurrentMode is Player player && !player.IsPaused) player.menu?.Toggle();
        else if (GameHost.Mobile && AudioEngine.Music?.IsElapsing == true)
        {
            resumeMusic = true;
            AudioEngine.Music.Pause();
        }
    }
}

internal class GameSurface : Control
{
    internal FrameMeter Meter { get; } = new();
    private double Ratio => Math.Min(Bounds.Width / GameBase.NativeSize.Width, Bounds.Height / GameBase.NativeSize.Height);
    internal Rect Target => new Rect(Bounds.Size).CenterRect(new Rect(0, 0,
        GameBase.NativeSize.Width * Ratio, GameBase.NativeSize.Height * Ratio));
    public PointF ToGame(Point p) => new((float)((p.X - Target.X) / Ratio), (float)((p.Y - Target.Y) / Ratio));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        if (GameBase.Instance == null || GameBase.NativeSize.Width == 0) return;
        long start = FrameProbe.Start();
        using var recorder = new SKPictureRecorder();
        GL.Canvas = recorder.BeginRecording(SKRect.Create(GameBase.NativeSize.Width, GameBase.NativeSize.Height));
        GameBase.Instance.Draw();
        GL.Canvas = null;
        context.Custom(new FramePicture(recorder.EndRecording(), Target, (float)Ratio, GameHost.Mobile ? null : Meter));
        FrameProbe.End(start, "record");
    }

    // Only immutable pictures cross onto Avalonia's compositor thread.
    private sealed class FramePicture(SKPicture picture, Rect target, float ratio, FrameMeter meter) : ICustomDrawOperation
    {
        private bool presented;
        public Rect Bounds => target;
        public bool HitTest(Point p) => target.Contains(p);
        public bool Equals(ICustomDrawOperation other) => false;
        public void Dispose() => picture.Dispose();
        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (feature == null) return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            FrameProbe.Present(lease.GrContext == null ? "software" : "GPU");
            long start = FrameProbe.Start();
            canvas.Save();
            canvas.Translate((float)target.X, (float)target.Y);
            canvas.Scale(ratio);
            canvas.ClipRect(picture.CullRect);
            canvas.DrawPicture(picture);
            canvas.Restore();
            if (!presented && meter != null)
            {
                presented = true;
                meter.Present(System.Diagnostics.Stopwatch.GetTimestamp());
                GameApp.FrameScheduler?.FrameRendered();
            }
            FrameProbe.End(start, "draw");
        }
    }
}
