using System;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects;

namespace Osuld;

internal readonly record struct ChartStatistics(int Duration, double MinBpm, double MaxBpm,
    int Circles, int Sliders, int Spinners, int MaxCombo)
{
    internal static ChartStatistics From(StandardBeatmap chart, PlayMods mods = PlayMods.None)
    {
        var notes = mods.Has(PlayMods.TP) ? TargetPractice.Build(chart) : chart.Notes;
        int start = notes[0].Time, end = start;
        int sliders = 0, spinners = 0, combo = notes.Count;
        foreach (var note in notes)
        {
            end = Math.Max(end, note.EndTime);
            if (note.Slider is { } slider)
            {
                sliders++;
                // Each object already contributes one hit. Each slider
                // span also contributes its ticks and the repeat or tail.
                combo += slider.Spans * (1 + slider.TicksPerSpan);
            }
            else if ((note.Type & HitObjectType.Spinner) != 0) spinners++;
        }

        // Include only tempos in effect while the chart is playable.
        // Inherited timing points change slider velocity, not BPM.
        double low = double.PositiveInfinity, high = 0;
        double bpm = chart.Timing[0].bpm, from = start;
        foreach (var point in chart.Timing)
        {
            if (point.offset > end) break;
            if (!point.TimingChange) continue;
            if (point.offset > from)
            {
                low = Math.Min(low, bpm);
                high = Math.Max(high, bpm);
                from = point.offset;
            }
            bpm = point.bpm;
        }
        return new ChartStatistics(end - start, Math.Min(low, bpm), Math.Max(high, bpm),
            notes.Count - sliders - spinners, sliders, spinners, combo);
    }
}
