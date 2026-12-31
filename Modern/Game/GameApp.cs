using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Styling;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Platform;
using Avalonia.Skia;
using OpenTK.Graphics.OpenGL;
using osum;
using osum.Audio;
using osum.GameModes;
using osum.GameModes.Play;
using osum.GameModes.SongSelect;
using SkiaSharp;
using PointF = System.Drawing.PointF;

namespace Osuld;

public sealed class GameApp : Application
{
    private static GameView view;
    public override void Initialize()
    {
        Name = "osuld";
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        view = new GameView();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new Window
            {
                Title = "osuld", Width = 1120, Height = 630, MinWidth = 720, MinHeight = 405,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = view
            };
            window.Deactivated += (_, _) => Suspend();
            desktop.Exit += (_, _) => Shutdown();
            desktop.MainWindow = window;
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
            single.MainView = view;
        base.OnFrameworkInitializationCompleted();
    }

    internal static void OpenLink(Uri uri) => TopLevel.GetTopLevel(view)?.Launcher.LaunchUriAsync(uri);
    public static void Suspend() => view?.Suspend();
    public static void Resume() => view?.Resume();
    public static bool Back() => view?.Back() ?? false;
    public static void Shutdown()
    {
        GameBase.Config?.SaveConfig();
        ModernAudio.Shutdown();
    }
}

internal sealed class GameView : Grid
{
    private readonly GameSurface surface = new();
    private readonly LibraryBar bar = new();
    private readonly GameHost game = new();
    private PointF pointer;
    private readonly System.Collections.Generic.HashSet<Key> pressedCommands = new();
    private TopLevel top;
    private bool initialized;
    private const int Left = -1, Right = -2, Z = -3, X = -4;

    internal GameView()
    {
        Background = Brushes.Black;
        Focusable = true;
        Children.Add(surface);
        Children.Add(bar);
        AttachedToVisualTree += (_, _) =>
        {
            top = TopLevel.GetTopLevel(this);
            top.RequestAnimationFrame(Frame);
            Focus();
        };
        DetachedFromVisualTree += (_, _) => top = null;
        surface.PointerPressed += (_, e) =>
        {
            Focus();
            if (!GameHost.Mobile && bar.DismissOptions())
            {
                e.Handled = true;
                return;
            }
            e.Pointer.Capture(surface);
            Track(e, true);
        };
        surface.PointerMoved += (_, e) => Track(e, false);
        surface.PointerReleased += (_, e) =>
        {
            Track(e, false);
            if (e.Pointer.Type != PointerType.Mouse) game.Input.Up(e.Pointer.Id);
            var state = e.GetCurrentPoint(surface).Properties;
            if (!state.IsLeftButtonPressed && !state.IsRightButtonPressed) e.Pointer.Capture(null);
        };
        surface.PointerCaptureLost += (_, e) =>
        {
            if (e.Pointer.Type != PointerType.Mouse) game.Input.Up(e.Pointer.Id);
            else { game.Input.Up(Left); game.Input.Up(Right); }
        };
        surface.PointerWheelChanged += (_, e) =>
        {
            if (GameBase.ActiveNotification != null || bar.OptionsOpen) return;
            Picker?.Scroll((float)e.Delta.Y);
            if (Director.CurrentMode is osum.GameModes.Options.Options options) options.Scroll((float)e.Delta.Y);
        };
        AddHandler(KeyDownEvent, KeyPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) =>
        {
            pressedCommands.Remove(e.Key);
            int key = HitKey(e);
            if (key != 0) game.Input.Up(key);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private static SongSelectMode Picker => Director.CurrentMode as SongSelectMode;
    private void Frame(TimeSpan now)
    {
        if (top == null) return;
        if (!initialized)
        {
            // Fixed virtual framebuffer keeps hit targets stable during a live resize.
            GameBase.NativeSize = GameHost.Mobile
                ? new System.Drawing.Size(1152, 648)
                : new System.Drawing.Size(1920, 1080);
            game.Run();
            if (!GameHost.Mobile) osum.Graphics.pTexture.PrepareHitSheet();
            initialized = true;
            bar.Initialize();
        }
        game.Update();
        bar.Sync(Picker);
        if (!GameHost.Mobile && bar.IsVisible) bar.AlignTo(surface.Target);
        surface.InvalidateVisual();
        top?.RequestAnimationFrame(Frame);
    }

    private void Track(PointerEventArgs e, bool down)
    {
        if (!initialized) return;
        var state = e.GetCurrentPoint(surface);
        var position = surface.ToGame(state.Position);
        if (e.Pointer.Type == PointerType.Mouse)
        {
            pointer = position;
            // Capture starts on the game surface. A drag from a toolbar control
            // or another window must never register as a fresh hit.
            bool captured = e.Pointer.Captured == surface;
            MouseButton(Left, captured && state.Properties.IsLeftButtonPressed);
            MouseButton(Right, captured && state.Properties.IsRightButtonPressed);
            game.Input.Move(Z, pointer);
            game.Input.Move(X, pointer);
        }
        else if (down) game.Input.Down(e.Pointer.Id, position);
        else game.Input.Move(e.Pointer.Id, position);
    }

    private void MouseButton(int button, bool pressed)
    {
        if (pressed)
        {
            game.Input.Down(button, pointer);
            game.Input.Move(button, pointer);
        }
        else game.Input.Up(button);
    }

    private static int HitKey(KeyEventArgs e) => e.PhysicalKey switch
    {
        PhysicalKey.Z => Z, PhysicalKey.X => X, _ => 0
    };
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (!initialized) return;
        // Preserve repeats for navigation and text editing only.
        if (e.Key is Key.Enter or Key.Escape or Key.F11 or Key.F5)
        {
            if (!pressedCommands.Add(e.Key))
            {
                e.Handled = true;
                return;
            }
        }
        if (e.Key == Key.F11 && top is Window w)
        {
            w.WindowState = w.WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
            e.Handled = true;
            return;
        }
        if (GameBase.ActiveNotification != null) return;
        if (bar.HandleKey(e)) { e.Handled = true; return; }
        if (bar.OptionsOpen) return;
        if (bar.IsKeyboardFocusWithin && e.Key != Key.Escape) return;
        if (e.Key == Key.Escape)
        {
            Focus();
            Back();
            e.Handled = true;
        }
        else if (Director.CurrentOsuMode == OsuMode.MainMenu && e.Key == Key.Enter && !Director.IsTransitioning)
            Director.ChangeMode(OsuMode.SongSelect);
        else if (Picker != null && e.Key == Key.Enter) Picker.StartSelected();
        else if (Picker != null && e.Key is Key.Up or Key.Down) Picker.Navigate(e.Key == Key.Up ? -1 : 1);
        else if (Director.CurrentMode is Player && HitKey(e) != 0)
        {
            if (surface.IsPointerOver) game.Input.Down(HitKey(e), pointer);
            e.Handled = true;
        }
    }

    private bool resumeMusic;
    public void Resume()
    {
        if (resumeMusic) AudioEngine.Music?.Play();
        resumeMusic = false;
    }
    public bool Back()
    {
        if (GameBase.ActiveNotification != null || Director.IsTransitioning) return true;
        if (Picker != null) Picker.GoBack();
        else if (Director.CurrentOsuMode == OsuMode.Play && Director.CurrentMode is Player player) player.menu?.Toggle();
        else if (Director.CurrentOsuMode == OsuMode.MainMenu) return false;
        else Director.ChangeMode(Director.CurrentOsuMode == OsuMode.Results ? OsuMode.SongSelect : OsuMode.MainMenu);
        return true;
    }

    public void Suspend()
    {
        pressedCommands.Clear();
        game.Input.ReleaseAll();
        if (Director.CurrentOsuMode == OsuMode.Play && Director.CurrentMode is Player player && !player.IsPaused) player.menu?.Toggle();
        else if (GameHost.Mobile && AudioEngine.Music?.IsElapsing == true)
        {
            resumeMusic = true;
            AudioEngine.Music.Pause();
        }
    }
}

internal sealed class GameSurface : Control
{
    private double Ratio => Math.Min(Bounds.Width / GameBase.NativeSize.Width, Bounds.Height / GameBase.NativeSize.Height);
    internal Rect Target => new Rect(Bounds.Size).CenterRect(new Rect(0, 0,
        GameBase.NativeSize.Width * Ratio, GameBase.NativeSize.Height * Ratio));
    public PointF ToGame(Point p) => new((float)((p.X - Target.X) / Ratio), (float)((p.Y - Target.Y) / Ratio));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        if (GameBase.Instance == null || GameBase.NativeSize.Width == 0) return;
        using var recorder = new SKPictureRecorder();
        GL.Canvas = recorder.BeginRecording(SKRect.Create(GameBase.NativeSize.Width, GameBase.NativeSize.Height));
        GameBase.Instance.Draw();
        GL.Canvas = null;
        context.Custom(new FramePicture(recorder.EndRecording(), Target, (float)Ratio));
    }

    // Only immutable pictures cross onto Avalonia's compositor thread.
    private sealed class FramePicture(SKPicture picture, Rect target, float ratio) : ICustomDrawOperation
    {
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
            canvas.Save();
            canvas.Translate((float)target.X, (float)target.Y);
            canvas.Scale(ratio);
            canvas.ClipRect(picture.CullRect);
            canvas.DrawPicture(picture);
            canvas.Restore();
        }
    }
}
