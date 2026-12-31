using System;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects;
using osum.GameplayElements.HitObjects.Osu;

namespace osum.GameplayElements
{
    public partial class HitObjectManager
    {
        internal int AudioLeadIn { get; private set; }

        private void LoadStandard()
        {
            // The picker normally supplies a decoded chart. Retries and tests can
            // also start directly, without retaining mutable data from a prior run.
            var map = beatmap.PreparedChart ?? beatmap.ReadChart();
            beatmap.PreparedChart = null;

            // Set the timing profile before constructing sprites. They bake preempt
            // and fade durations into their transformations in the constructor.
            DifficultyManager.Standard = map.Difficulty;
            beatmap.ControlPoints.AddRange(map.Timing);
            beatmap.DifficultySliderMultiplier = map.SliderMultiplier;
            beatmap.DifficultySliderTickRate = map.TickRate;
            beatmap.StackLeniency = map.StackLeniency;
            beatmap.CountdownOffset = map.CountdownOffset;
            beatmap.DifficultyCircleSize = (byte)Math.Round(map.Difficulty.CircleSize);
            beatmap.DifficultyOverall = (byte)Math.Round(map.Difficulty.OverallDifficulty);
            beatmap.DifficultyHpDrainRate = (byte)Math.Round(map.Difficulty.DrainRate);

            int first = map.Notes[0].Time;
            CountdownTime = map.Countdown ? first : 0;
            AudioLeadIn = Math.Max(map.AudioLeadIn, map.Difficulty.Preempt - first);

            bool forceCombo = true;
            foreach (var note in map.Notes)
            {
                bool newCombo = forceCombo || note.Type.HasFlag(HitObjectType.NewCombo);
                int comboOffset = newCombo ? ((int)note.Type >> 4) & 7 : 0;
                HitObject obj;
                if (note.Type.HasFlag(HitObjectType.Spinner))
                    obj = hitFactory.CreateSpinner(note.Time, note.EndTime, note.Sound);
                else if (note.Slider is { } slider)
                    obj = hitFactory.CreateSlider(note.Position, note.Time, newCombo, note.Sound, slider.Curve,
                        slider.Spans, slider.Length, slider.Points, slider.Sounds, comboOffset,
                        slider.Velocity, slider.TickDistance, slider.Samples);
                else
                    obj = hitFactory.CreateHitCircle(note.Position, note.Time, newCombo, note.Sound, comboOffset);

                obj.SampleSet = note.Samples;
                Add(obj, Difficulty.Normal);
                forceCombo = obj is Spinner;
            }
        }
    }
}
