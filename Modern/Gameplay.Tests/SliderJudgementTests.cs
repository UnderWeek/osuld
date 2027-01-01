using System.Drawing;
using Osuld;
using Osuld.Library;
using osum;
using osum.GameModes.Play;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects.Osu;
using osum.Helpers;
using osum.Input;

internal static class SliderJudgementTests
{
    internal static void Run(MapEntry entry, MockTrack clock)
    {
        var input = new Controls();
        InputManager.AddSource(input);
        try
        {
            // The test slider runs 100 -> 380 -> 100 from 500 to 1500 ms.
            // Each span has a single tick at x = 240.
            Check(RunSlider(0, true) == ScoreChange.Hit300, "a long frame must not skip ticks or the reversal");
            Check(RunSlider(0, false) == ScoreChange.Hit300, "held slider and button handoff");
            Check(RunSlider(37, false) == ScoreChange.Hit100, "early release still loses the tail");
            Check(RunSlider(36, false) == ScoreChange.Hit300, "release at the last 36 ms keeps the tail");
        }
        finally
        {
            Player.Autoplay = false;
            input.ReleaseAll();
            GameBase.Scheduler.Update();
            InputManager.RegisteredSources.Remove(input);
        }

        ScoreChange RunSlider(int releaseEarly, bool autoplay)
        {
            Player.Autoplay = autoplay;
            using var beatmap = new Beatmap(entry);
            using var manager = new HitObjectManager(beatmap);
            manager.LoadFile();
            manager.SetActiveStream();
            var slider = (Slider)manager.ActiveStreamObjects[1];
            var events = new List<ScoreChange>();
            manager.OnScoreChanged += (value, obj) =>
            {
                if (obj == slider) events.Add(value & ~ScoreChange.ComboAddition);
            };

            void Frame(int ms)
            {
                clock.Position = ms / 1000d;
                Clock.UpdateCustom(.016);
                GameBase.Scheduler.Update();
                manager.Update();
            }

            Frame(500);
            if (!autoplay)
            {
                input.Down(1, new PointF(100, 200));
                GameBase.Scheduler.Update();
                Check(manager.HandlePressAt(InputManager.TrackingPoints.Single()), "press slider head");
                input.Move(1, new PointF(101, 200));
                Frame(502);
                Check(slider.IsTracking, "acquire on the ball");
                input.Move(1, new PointF(234, 200));
                Frame(740);
                // Releasing the tracked button must pick up the other
                // already held button before judging the tick.
                input.Down(2, new PointF(240, 200));
                input.Up(1);
                Frame(750);
                Check(slider.IsTracking, "seamless handoff on a tick");
                input.Move(2, new PointF(380, 200));
                Frame(1000);
                input.Move(2, new PointF(240, 200));
                Frame(1250);
                input.Move(2, new PointF(100 + releaseEarly * .56f, 200));
                if (releaseEarly > 0)
                {
                    Frame(1500 - releaseEarly);
                    input.Up(2);
                    Frame(1501 - releaseEarly);
                }
            }
            Frame(1500);
            input.ReleaseAll();
            GameBase.Scheduler.Update();
            Check(events.Count == 5 && events[0] == ScoreChange.SliderEnd && events[1] == ScoreChange.SliderTick
                && events[2] == ScoreChange.SliderRepeat && events[3] == ScoreChange.SliderTick,
                "checkpoint order: " + string.Join(", ", events));
            return events[^1];
        }
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
