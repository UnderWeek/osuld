using System;
using System.Diagnostics;

using osum;
using osum.Helpers;

namespace Osuld;

// Opt in with OSULD_PROFILE=1. Samples actual compositor callbacks, including
// time spent waiting on the UI thread, GPU and display.
internal static class FrameProbe
{
    private static readonly bool enabled = Environment.GetEnvironmentVariable("OSULD_PROFILE") == "1";
    private static readonly double[] times = new double[120];
    private static int index;
    private static long last, bytes;
    internal static long Start() => enabled ? Stopwatch.GetTimestamp() : 0;
    internal static void End(long start, string stage)
    {
        if (!enabled) return;
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (ms > 8)
            Console.WriteLine($"{Director.CurrentOsuMode} {Clock.ModeTime} ms: {stage} {ms:F1} ms");
    }

    public static void Present(string backend)
    {
        if (!enabled) return;
        long now = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(last, now).TotalMilliseconds;
        last = now;
        if (index == 0) bytes = GC.GetTotalAllocatedBytes();
        if (elapsed is >= 30 and < 10000)
            Console.WriteLine($"{Director.CurrentOsuMode} {Clock.ModeTime} ms: frame interval {elapsed:F1} ms");
        if (elapsed < 10000) times[index++] = elapsed;
        if (index < times.Length) return;
        double total = 0;
        foreach (var time in times) total += time;
        Array.Sort(times);
        Console.WriteLine($"{Director.CurrentOsuMode} {backend}: {index*1000/total:F1} fps, " +
            $"p95 {times[113]:F1} ms, max {times[^1]:F1} ms, {(GC.GetTotalAllocatedBytes()-bytes) / index} B/frame");
        index = 0;
    }
}
