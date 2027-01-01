using System.Diagnostics;
using Osuld;
using osum.Helpers;

// Headless Avalonia owns its test clock. Observe the commands sent by the
// actual UI and exercise the desktop scheduler independently of host speed.
internal sealed class FrameLimitTests : IDesktopFrameScheduler
{
    internal int Limit { get; private set; } = -1;
    public void SetLimit(int framesPerSecond) => Limit = framesPerSecond;
    public void FrameRendered() { }

    internal static void Run(string root)
    {
        var schedule = new FrameSchedule();
        long freq = Stopwatch.Frequency;
        long now = freq;
        foreach (int limit in new[] { 60, 120, 144, 240, 0, 60 })
        {
            Check(schedule.Delay(now, limit) == 0, "change cap without waiting on the old deadline");
            if (limit == 0)
            {
                for (int i = 0; i < 10_000; i++) Check(schedule.Delay(++now, 0) == 0, "uncapped");
                continue;
            }

            long start = now;
            for (int i = 1; i <= 30 * limit; i++)
            {
                var delay = schedule.Delay(now, limit);
                Check(delay > 0, "one frame per deadline");
                long due = now + delay;
                Check(Math.Abs(due - start - i * (double)freq / limit) <= 2, $"drift at {limit} FPS");
                // Simulate variable wake-up delays without sleeping in the test.
                now = due + (i % 7) * (freq / 10000);
                Check(schedule.Delay(now, limit) == 0, "render on wake-up");
            }

            now += freq;
            Check(schedule.Delay(now, limit) == 0 && schedule.Delay(now, limit) >= freq / limit,
                "a stall must not create a burst of frames");
        }

        var path = Path.Join(root, "frame-limit-test.cfg");
        foreach (string value in new[] { "0", "60", "120", "144", "240", "-1", "99", "abc" })
        {
            File.WriteAllText(path, $"FpsLimit = {value}\n");
            using var config = new pConfigManager(path);
            int expected = value is "-1" or "99" or "abc" ? 60 : int.Parse(value);
            Check(new DesktopSettings(config).FrameLimit == expected, $"restore saved cap {value}");
        }
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
