using System;
using System.Diagnostics;

namespace Osuld;

// Absolute deadlines retain the fractional part of 1/144 s and 1/240 s.
// Missed deadlines must not create a burst of catch-up renders.
internal struct FrameSchedule
{
    private double next;
    private int current;

    internal long Delay(long now, int limit)
    {
        if (limit != current)
        {
            current = limit;
            next = now;
        }
        if (limit == 0) return 0;
        if (next > now) return (long)Math.Ceiling(next - now);
        double period = (double)Stopwatch.Frequency / limit;
        if (now - next > period / 2) next = now;
        next += period;
        return 0;
    }
}
