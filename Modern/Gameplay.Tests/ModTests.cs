using Osuld;
using Osuld.Library;
using osum.GameModes.Play;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects.Osu;
using osum.GameplayElements.Scoring;
using static Osuld.PlayMods;

internal static class ModTests
{
    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    internal static void Run(MapEntry entry)
    {
        Check(ModRules.Order.Distinct().Count() == 17, "standard mod list");
        foreach (var first in ModRules.Order)
        foreach (var second in ModRules.Order)
        {
            var next = first.Toggle(second);
            Check(next.IsValid() && (first == second ? next == None : next.Has(second)), "last choice wins");
            Check(next.Has(first) == second.Toggle(first).Has(second), $"symmetric mod conflict {first}/{second}");
        }
        Check((HD | HT | NF).Toggle(NC) == (HD | NC | NF) && NC.Rate() == DT.Rate(), "nightcore replaces half time");
        Check(!((EZ | HR).IsValid()) && !((HD | (PlayMods)65536).IsValid()), "invalid flags");
        Check(AT.Toggle(CM) == CM && NF.Toggle(PF) == PF && (HD | SD | DT).Toggle(RX) == (HD | DT | RX), "assist conflicts");
        Check(Math.Abs((HD | HR | DT | FL | SO).Multiplier() - 1.06 * 1.06 * 1.12 * 1.12 * .9) < 1e-8, "product multiplier");
        Check((NC | EZ | NF).Multiplier() == .28 && (HT | NF).Multiplier() == .15 && AP.Multiplier() == 0, "reductions and unranked");
        Check(NC.RatingMask() == (uint)(NC | DT), "legacy parent bits for the star calculator");

        using var source = new Beatmap(entry);
        var raw = source.ReadChart();
        Player.Difficulty = Difficulty.Normal;
        foreach (var mods in new[] { HR, EZ, HR | DT, None })
        {
            using var map = new Beatmap(entry) { PreparedChart = raw, Mods = mods };
            using var manager = new HitObjectManager(map);
            manager.LoadFile();
            manager.SetActiveStream();
            var active = manager.ActiveStreamObjects;
            var profile = DifficultyManager.Standard;
            Check(profile == mods.Apply(raw.Difficulty), "gameplay profile");
            bool flip = mods.Has(HR);
            var slider = (Slider)active[1];
            Check(slider.Position.Y == (flip ? 184 : 200) && Math.Abs(slider.Position2.Y - slider.Position.Y) < .02,
                "mirror both slider endpoints exactly once");
            Check(raw.Notes[1].Slider.Points[^1].Y == 200, "do not mutate a chart on retry");
            if (flip) Check(profile.ApproachRate == 10 && profile.OverallDifficulty == 10 &&
                Math.Abs(profile.CircleSize - 5.85) < .001 && Math.Abs(profile.DrainRate - 7.7) < .001, "HR scaling and caps");
            if (mods == EZ) Check(profile.ApproachRate == 4.75 && profile.OverallDifficulty == 3.75 &&
                profile.CircleSize == 2.25 && profile.DrainRate == 2.75, "EZ scales four settings");
        }
        foreach (var mod in new[] { HT, DT, NC })
        {
            var track = new MockTrack();
            var clock = new BeatmapClock(track, 1500, mod.Rate());
            clock.Play();
            clock.Advance(.5);
            Check(clock.CurrentTime == -1.5 + .5 * mod.Rate(), "scaled lead-in");
            clock.Advance(3);
            track.Position = 1.25;
            clock.Advance(.25);
            Check(clock.CurrentTime == track.Position, "source time is not scaled twice");
            track.Stop();
            clock.Advance(.25);
            Check(clock.CurrentTime == 1.25 + .25 * mod.Rate(), "scaled tail");
        }
        Check((HR | DT).Parameters(entry).StartsWith("AR 11    CS 5.85    OD 11.11"), "effective AR/OD at 1.5x");
        var result = new Score { hitScore = 1000, spinnerBonusScore = 100, comboBonusScore = 300,
            count300 = 1, Mods = HR | HD | DT };
        Check(result.totalScore == Math.Round(401400 * result.Mods.Multiplier()) &&
            result.AdjustedHits + result.AdjustedCombo + result.AdjustedAccuracy + result.AdjustedSpin == result.totalScore,
            "apply the multiplier once including the results breakdown");
        using var beatmap = new Beatmap(entry) { Mods = V2 };
        using var scorer = new HitObjectManager(beatmap);
        scorer.LoadFile();
        scorer.SetActiveStream();
        var v2 = new ScoreV2(scorer.ActiveStreamObjects);
        var score = new Score { Mods = V2 };
        foreach (var note in scorer.ActiveStreamObjects)
        {
            if (note is Slider slider)
                for (int i = 0; i < slider.RepeatCount + slider.TickCount; i++) v2.Judge(score, ScoreChange.SliderTick);
            score.count300++;
            v2.Judge(score, ScoreChange.Hit300);
        }
        Check(score.totalScore == 1000000 && score.accuracyBonusScore == 300000 && !score.Ranked, "perfect ScoreV2");
        score.spinnerBonusScore = 100;
        Check(score.totalScore == 1000100, "spinner bonus on top of ScoreV2");
    }
}
