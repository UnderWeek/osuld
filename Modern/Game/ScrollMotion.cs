using System;

namespace Osuld;

// Match the old menu's 60 Hz response at other refresh rates. Long frames
// must never reverse the drag velocity or overshoot the return to a bound.
internal static class ScrollMotion
{
    internal static float Approach(float value, float target, float frames)
    {
        float remaining = (value - target) * MathF.Pow(.8f, frames);
        return Math.Abs(remaining) < .05f ? target : target + remaining;
    }

    internal static void Advance(ref float value, ref float velocity, float bound, float frames)
    {
        if (value == bound && velocity == 0) return;
        float decay = MathF.Pow(.7f, frames);
        value = Approach(value, bound, frames) + velocity * (1 - decay) / .3f;
        velocity *= decay;
        if (Math.Abs(velocity) < .01f) velocity = 0;
    }
}
