using System.Diagnostics;
using System.Threading;

namespace Osuld;

// One writer on the compositor, one reader on the game thread. Measure
// completed pictures, independent of the song clock or the update rate.
internal sealed class FrameMeter
{
    private long first, previous = -1;
    private int frames;
    private double fps;

    internal double Rate => Volatile.Read(ref fps);

    internal void Present(long now)
    {
        if (previous < 0 || now < previous || now - previous >= 2 * Stopwatch.Frequency)
        {
            first = previous = now;
            frames = 0;
            Volatile.Write(ref fps, 0);
            return;
        }

        previous = now;
        frames++;
        if (now - first < Stopwatch.Frequency / 2) return;
        Volatile.Write(ref fps, frames * (double)Stopwatch.Frequency / (now - first));
        first = now;
        frames = 0;
    }
}
