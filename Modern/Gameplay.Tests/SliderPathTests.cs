using OpenTK;
using Osuld.Library;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects.Osu;
using osum.Helpers;

internal static class SliderPathTests
{
    internal static void Run(MapEntry entry, MockTrack clock)
    {
        const string paths = """
            osu file format v14

            [TimingPoints]
            0,500,4,1,0,100,1,0

            [HitObjects]
            100,192,1000,2,0,L|200:192|200:192,1,160
            200,192,3000,2,0,L|300:192,1,0.0000001
            256,192,5000,2,0,B|456:192|56:192|256:192,1,230.9401
            120,192,7000,2,0,P|128:184|136:192,1,25.13274
            120,192,9000,2,0,B|220:192|220:192|220:292,1,175
            120,192,11000,2,0,L|220:192,1,150
            100,192,13000,2,0,B|104:190|100:192,1,4.472136
            """;
        using var beatmap = new Beatmap(entry) { PreparedChart = StandardBeatmap.Read(new StringReader(paths)) };
        using var manager = new HitObjectManager(beatmap);
        manager.LoadFile();
        manager.SetActiveStream();
        var sliders = manager.ActiveStreamObjects.Cast<Slider>().ToArray();
        foreach (var slider in sliders)
        {
            clock.Position = slider.EndTime / 1000d;
            Clock.UpdateCustom(.016);
            slider.Update();
            if (!((slider.TrackingPosition - slider.Position2).Length < .01f))
                throw new InvalidOperationException($"Ball misses its own tail at {slider.StartTime}: " +
                    $"{slider.TrackingPosition} vs {slider.Position2}");
        }
        // A repeated endpoint must not send the ball beyond the path.
        CheckEnd(0, new(200, 192));
        clock.Position = (sliders[0].StartTime + sliders[0].EndTime) / 2000d;
        Clock.UpdateCustom(.016);
        sliders[0].Update();
        if (Math.Abs(sliders[0].TrackingPosition.X - 150) > .3f)
            throw new InvalidOperationException("The ball reaches a duplicated endpoint too early");
        CheckEnd(1, new(200, 192));
        // The midpoint of this cubic coincides with both ends. The ball
        // still needs to visit both lobes, at x = 256 +/- 100 / sqrt(3).
        var loop = sliders[2].drawableSegments;
        if (loop.Max(line => line.p2.X) < 313.6f || loop.Min(line => line.p2.X) > 198.4f)
            throw new InvalidOperationException("Collapsed cubic with coincident start, middle and end");
        CheckEnd(2, new(256, 192));
        CheckEnd(3, new(136, 192));
        CheckEnd(4, new(220, 267));
        CheckEnd(5, new(270, 192));
        var fold = sliders[6].drawableSegments;
        if (fold.Count != 2 || fold[0].p2 != new Vector2(102, 191))
            throw new InvalidOperationException("A straight out-and-back curve needs exactly two segments");

        void CheckEnd(int i, Vector2 target)
        {
            if (!((sliders[i].Position2 - target).Length < .15f))
                throw new InvalidOperationException($"Slider {i} ends at {sliders[i].Position2}, expected {target}");
        }
    }
}
