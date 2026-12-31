using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;
using Avalonia.Android;

namespace Osuld.Mobile;

[Activity(MainLauncher = true, Exported = true, Theme = "@style/OsuldTheme",
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
                           ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode |
                           ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class MainActivity : AvaloniaMainActivity<GameApp>
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Load via Java first so BASS gets the Java VM via JNI_OnLoad.
        Java.Lang.JavaSystem.LoadLibrary("bass");
        base.OnCreate(savedInstanceState);
        BackRequested += (_, e) => e.Handled = e.Handled || GameApp.Back();
        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (!hasFocus || Window is not { } window) return;
        var controller = WindowCompat.GetInsetsController(window, window.DecorView);
        controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
        controller.Hide(WindowInsetsCompat.Type.SystemBars());
    }

    protected override void OnResume()
    {
        base.OnResume();
        GameApp.Resume();
    }

    protected override void OnPause()
    {
        // Avalonia can reuse the game view even after Activity destruction.
        // Leave the native audio device alive until the process exits.
        GameApp.Suspend();
        base.OnPause();
    }
}
