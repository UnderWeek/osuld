using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Osuld;

// Sleep on the render thread only. Millisecond rounding is significant
// at 240 FPS, where one frame lasts just over four milliseconds.
internal sealed class FrameWait : IDisposable
{
    private readonly SafeWaitHandle timer;

    internal FrameWait()
    {
        if (!OperatingSystem.IsWindows()) return;
        const uint highResolution = 2, modifyAndSynchronize = 0x100002;
        timer = CreateWaitableTimerExW(0, 0, highResolution, modifyAndSynchronize);
    }

    internal void Sleep(long ticks)
    {
        double seconds = ticks / (double)Stopwatch.Frequency;
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())
        {
            // All supported caps have sub-second intervals. The caller
            // rechecks the deadline if a signal interrupts nanosleep.
            var duration = new Timespec { Nanoseconds = (nint)Math.Ceiling(seconds * 1_000_000_000) };
            nanosleep(in duration, 0);
            return;
        }
        else if (timer is { IsInvalid: false })
        {
            long due = -(long)Math.Ceiling(seconds * 10_000_000);
            if (SetWaitableTimer(timer, in due, 0, 0, 0, false))
            {
                WaitForSingleObject(timer, 100);
                return;
            }
        }
        Thread.Sleep((int)Math.Ceiling(seconds * 1000));
    }

    public void Dispose() => timer?.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec { public nint Seconds, Nanoseconds; }

    [DllImport("libc")]
    private static extern int nanosleep(in Timespec duration, nint remainder);
    [DllImport("kernel32", ExactSpelling = true)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);
    [DllImport("kernel32")]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period, nint callback, nint argument, bool resume);
    [DllImport("kernel32")]
    private static extern uint WaitForSingleObject(SafeWaitHandle handle, uint timeout);
}
