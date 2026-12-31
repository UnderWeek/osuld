using Avalonia.iOS;
using Foundation;
using UIKit;

namespace Osuld.Mobile;

[Register("AppDelegate")]
public partial class AppDelegate : AvaloniaAppDelegate<GameApp>
{
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

    [Export("applicationWillResignActive:")]
    public void OnResignActivation(UIApplication application)
    {
        GameApp.Suspend();
        application.IdleTimerDisabled = false;
    }

    [Export("applicationDidBecomeActive:")]
    public void OnActivated(UIApplication application)
    {
        application.IdleTimerDisabled = true;
        GameApp.Resume();
    }

    [Export("applicationWillTerminate:")]
    public void WillTerminate(UIApplication application) => GameApp.Shutdown();
}
