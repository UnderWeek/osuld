using System;
using OpenTK;
using Osuld;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects;
using osum.GameplayElements.HitObjects.Osu;

namespace osum.GameplayElements
{
    public partial class HitObjectManager
    {
        internal int AudioLeadIn { get; private set; }
        internal PlayMods Mods => beatmap?.Mods ?? PlayMods.None;

        private void LoadStandard()
        {
            // The picker normally supplies a decoded chart. Retries and tests can
            // also start directly, without retaining mutable data from a prior run.
            var map = beatmap.PreparedChart ?? beatmap.ReadChart();
            beatmap.PreparedChart = null;

            // Set the timing profile before constructing sprites. They bake preempt
            // and fade durations into their transformations in the constructor.
            var profile = DifficultyManager.Standard = Mods.Apply(map.Difficulty);
            beatmap.ControlPoints.AddRange(map.Timing);
            beatmap.DifficultySliderMultiplier = map.SliderMultiplier;
            beatmap.DifficultySliderTickRate = map.TickRate;
            beatmap.StackLeniency = map.StackLeniency;
            beatmap.CountdownOffset = map.CountdownOffset;
            beatmap.DifficultyCircleSize = (byte)Math.Round(profile.CircleSize);
            beatmap.DifficultyOverall = (byte)Math.Round(profile.OverallDifficulty);
            beatmap.DifficultyHpDrainRate = (byte)Math.Round(profile.DrainRate);

            var notes = Mods.Has(PlayMods.TP) ? TargetPractice.Build(map) : map.Notes;
            int first = notes[0].Time;
            CountdownTime = map.Countdown ? first : 0;
            AudioLeadIn = Math.Max(map.AudioLeadIn, profile.Preempt - first);

            bool mirror = Mods.Has(PlayMods.HR);
            static Vector2 Flip(Vector2 p) => new(p.X, 384 - p.Y);
            bool forceCombo = true;
            foreach (var note in notes)
            {
                bool newCombo = forceCombo || note.Type.HasFlag(HitObjectType.NewCombo);
                int comboOffset = newCombo ? ((int)note.Type >> 4) & 7 : 0;
                var position = mirror ? Flip(note.Position) : note.Position;
                HitObject obj;
                if (note.Type.HasFlag(HitObjectType.Spinner))
                    obj = hitFactory.CreateSpinner(note.Time, note.EndTime, note.Sound);
                else if (note.Slider is { } slider)
                    obj = hitFactory.CreateSlider(position, note.Time, newCombo, note.Sound, slider.Curve,
                        slider.Spans, slider.Length, mirror ? slider.Points.ConvertAll(Flip) : slider.Points, slider.Sounds, comboOffset,
                        slider.Velocity, slider.TickDistance, slider.Samples);
                else
                    obj = hitFactory.CreateHitCircle(position, note.Time, newCombo, note.Sound, comboOffset);

                if (Mods.Has(PlayMods.TP) && obj is HitCircle target) target.MakeTarget();
                if (Mods.Has(PlayMods.HD))
                {
                    bool firstObject = note == map.Notes[0];
                    if (obj is Slider path) path.ApplyHidden(firstObject);
                    if (obj is HitCircle circle) circle.ApplyHidden(firstObject);
                }
                obj.SampleSet = note.Samples;
                Add(obj, Difficulty.Normal);
                forceCombo = obj is Spinner;
            }
        }
    }
}
