using System;
using System.Diagnostics;
using System.Threading;
using Avalonia;
using Avalonia.Rendering;

namespace Osuld;

// Drive Avalonia's actual compositor. The game still uses its existing
// RequestAnimationFrame -> update -> record -> draw pipeline and backpressure.
internal sealed class DesktopRenderTimer : IRenderTimer, IDesktopFrameScheduler, IDisposable
{
    private readonly AutoResetEvent wake = new(false);
    private readonly bool profile = Environment.GetEnvironmentVariable("OSULD_PROFILE") == "1";
    private Thread worker;
    private Action<TimeSpan> tick;
    private volatile int limit = 60;
    private volatile bool stopping;
    private int rendered;

    internal void Install(AppBuilder app)
    {
        // Avalonia creates the compositor *during* platform setup. Scope
        // only its timer lookup, retaining all normal platform registrations.
        var initialize = app.WindowingSubsystemInitializer;
        app.UseWindowingSubsystem(() =>
        {
            var original = AvaloniaLocator.Current;
            AvaloniaLocator.Current = new AvaloniaLocator(original).Bind<IRenderTimer>().ToConstant(this);
            try { initialize(); }
            finally { AvaloniaLocator.Current = original; }
        }, app.WindowingSubsystemName);
    }

    public bool RunsInBackground => true;

    public event Action<TimeSpan> Tick
    {
        add
        {
            tick += value;
            if (worker == null)
            {
                worker = new Thread(Run) { IsBackground = true, Name = "osuld renderer" };
                worker.Start();
            }
            wake.Set();
        }
        remove
        {
            tick -= value;
            wake.Set();
        }
    }

    public void SetLimit(int framesPerSecond)
    {
        if (profile) Console.WriteLine($"Render cap {framesPerSecond}");
        limit = framesPerSecond;
        wake.Set();
    }

    public void FrameRendered() => Interlocked.Increment(ref rendered);

    private void Run()
    {
        using var sleeper = new FrameWait();
        var clock = Stopwatch.StartNew();
        var schedule = new FrameSchedule();
        int idle = 0;
        while (!stopping)
        {
            var draw = Volatile.Read(ref tick);
            if (draw == null)
            {
                wake.WaitOne();
                schedule = default;
                continue;
            }

            int cap = limit;
            long delay = schedule.Delay(clock.ElapsedTicks, cap);
            if (delay > 0)
            {
                sleeper.Sleep(delay);
                continue;
            }

            int before = Volatile.Read(ref rendered);
            draw(clock.Elapsed);
            if (cap == 0 && before == Volatile.Read(ref rendered))
            {
                // No picture was available (e.g. hidden or waiting for the
                // UI). Back off instead of polling an empty queue at 100% CPU.
                wake.WaitOne(1 << idle);
                idle = Math.Min(4, idle + 1);
            }
            else idle = 0;
        }
    }

    public void Dispose()
    {
        stopping = true;
        wake.Set();
        if (worker == null || worker.Join(1000)) wake.Dispose();
    }
}
