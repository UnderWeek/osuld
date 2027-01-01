using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;

// The desktop OpenGL backend composes paint alpha and image filters
// differently from the software renderer. Run the same pixel tests there
// without opening a window, changing a display or requiring a sound device.
internal static class MacTrackTests
{
    private const string framework = "/System/Library/Frameworks/OpenGL.framework/OpenGL";
    [DllImport(framework)] private static extern int CGLChoosePixelFormat(int[] attributes, out nint format, out int count);
    [DllImport(framework)] private static extern void CGLReleasePixelFormat(nint format);
    [DllImport(framework)] private static extern int CGLCreateContext(nint format, nint share, out nint context);
    [DllImport(framework)] private static extern int CGLSetCurrentContext(nint context);
    [DllImport(framework)] private static extern nint CGLGetCurrentContext();
    [DllImport(framework)] private static extern void CGLReleaseContext(nint context);

    internal static void Run(SKBitmap output)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("The --gpu test requires macOS.");
        var previousCanvas = GL.Canvas;
        var previousContext = CGLGetCurrentContext();
        const int accelerated = 73, offline = 96, profile = 99, core32 = 0x3200;
        if (CGLChoosePixelFormat([accelerated, offline, profile, core32, 0], out var format, out int count) != 0 || count == 0)
            throw new InvalidOperationException("No accelerated pixel format.");
        try
        {
            if (CGLCreateContext(format, 0, out var context) != 0)
                throw new InvalidOperationException("Cannot create OpenGL context.");
            try
            {
                if (CGLSetCurrentContext(context) != 0)
                    throw new InvalidOperationException("Cannot activate OpenGL context.");
                using var gpu = GRContext.CreateGl() ?? throw new InvalidOperationException("Cannot start Skia GPU backend.");
                using var surface = SKSurface.Create(gpu, false, output.Info);
                GL.Canvas = surface.Canvas;
                TrackTests.Run(output, surface.Canvas, () =>
                {
                    surface.Canvas.Flush();
                    if (!surface.ReadPixels(output.Info, output.GetPixels(), output.RowBytes, 0, 0))
                        throw new InvalidOperationException("GPU readback failed.");
                });
                Console.WriteLine($"Passed slider pixel tests on {gpu.Backend}.");
            }
            finally
            {
                GL.Canvas = previousCanvas;
                CGLSetCurrentContext(previousContext);
                CGLReleaseContext(context);
            }
        }
        finally { CGLReleasePixelFormat(format); }
    }
}
