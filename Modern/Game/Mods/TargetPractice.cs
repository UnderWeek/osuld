using System;
using System.Collections.Generic;
using OpenTK;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects;

namespace Osuld;

// Construct four equally spaced targets per two beats. Rotating each
// group and growing the chord length keeps the pattern inside the field.
internal static class TargetPractice
{
    internal static List<StandardBeatmap.Note> Build(StandardBeatmap chart)
    {
        var result = new List<StandardBeatmap.Note>();
        int start = chart.Notes[0].Time, end = start;
        foreach (var note in chart.Notes) end = Math.Max(end, note.EndTime);
        var timing = chart.Timing;
        int group = 0;
        for (int i = 0; i < timing.Count; i++)
        {
            var point = timing[i];
            if (!point.TimingChange) continue;
            int next = i + 1;
            while (next < timing.Count && !timing[next].TimingChange) next++;
            double stop = next == timing.Count ? end + 1d : Math.Min(end + 1d, timing[next].offset);
            double beat = point.beatLength;
            double first = point.offset + Math.Ceiling((start - point.offset) / beat - 1e-8) * beat;
            if (i > 0) first = Math.Max(point.offset, first);
            // Bound pathological BPM declarations while staying on the beat grid.
            double step = beat * .5 * Math.Max(1, Math.Ceiling(180 / beat));
            int n = 0;
            for (double t = first; t < stop && result.Count < 50000; t += step)
            {
                if (result.Count > 0 && t - result[^1].Time < 60) continue;
                if (n % 4 == 0) group++;
                float radius = Math.Min(112, 52 + (group - 1) * 2);
                float phase = group * 2.399963f;
                var centre = new Vector2(256 + 78 * MathF.Sin(phase), 192 + 16 * MathF.Cos(phase));
                float a = phase + n % 4 * (group % 2 == 0 ? 1 : -1) * MathF.PI / 2;
                Add(centre + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius, (int)Math.Round(t), n++ % 4 == 0);
            }
            if (stop > end || result.Count == 50000) break;
        }
        if (result.Count == 0) Add(new Vector2(256, 192), start, true);
        return result;

        void Add(Vector2 p, int time, bool groupStart)
        {
            result.Add(new StandardBeatmap.Note(p, time, groupStart ? HitObjectType.NormalNewCombo : HitObjectType.Circle,
                HitObjectSoundType.Normal, chart.Notes[0].Samples, time, null));
        }
    }

    internal static int Points(double distance, double timing)
    {
        if (distance > 1 || timing >= 1) return 0;
        return Math.Clamp((int)Math.Round(250 * (1 - .6 * distance - .4 * timing)), 1, 250);
    }
}
