using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Osuld;

// Keyboard events don't carry a pointer location. AppKit can supply the
// current position in the window without waiting for another movement event.
internal static class WindowCursor
{
    private const string objc = "/usr/lib/libobjc.A.dylib";
    private static readonly nint location = Selector("mouseLocationOutsideOfEventStream");
    private static readonly nint convert = Selector("convertPoint:fromView:");

    internal static Point? Read(TopLevel top)
    {
        if (top.TryGetPlatformHandle() is not IMacOSTopLevelPlatformHandle handle) return null;
        var window = handle.NSWindow;
        var view = handle.NSView;
        if (window == 0 || view == 0) return null;

        // Avalonia's NSView is flipped, so its client coordinates already
        // start at the top left and are in logical points, including Retina.
        var point = ConvertPoint(view, convert, WindowLocation(window, location), 0);
        return new Point(point.X, point.Y);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NSPoint { public readonly double X, Y; }

    [DllImport(objc, EntryPoint = "sel_registerName")]
    private static extern nint Selector(string name);
    [DllImport(objc, EntryPoint = "objc_msgSend")]
    private static extern NSPoint WindowLocation(nint window, nint selector);
    [DllImport(objc, EntryPoint = "objc_msgSend")]
    private static extern NSPoint ConvertPoint(nint view, nint selector, NSPoint point, nint fromView);
}
