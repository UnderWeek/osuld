using System;
using Avalonia;
using Osuld;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        GameApp.CalculateStars = DesktopRatings.Calculate;
        GameApp.CalculateModStars = DesktopRatings.Calculate;
        GameApp.OpenVideo = VideoDecoder.Open;
        if (OperatingSystem.IsMacOS()) GameApp.CursorPosition = WindowCursor.Read;
        using var renderTimer = new DesktopRenderTimer();
        GameApp.FrameScheduler = renderTimer;
        var app = AppBuilder.Configure<GameApp>()
            .UsePlatformDetect()
            .With(new AvaloniaNativePlatformOptions
            {
                RenderingMode = [AvaloniaNativeRenderingMode.OpenGl, AvaloniaNativeRenderingMode.Metal, AvaloniaNativeRenderingMode.Software]
            })
            .With(new SkiaOptions { MaxGpuResourceSizeBytes = 256L * 1024 * 1024 });
        renderTimer.Install(app);
        app.StartWithClassicDesktopLifetime(args);
    }
}
