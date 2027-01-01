using Osuld;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.Scoring;
using osum.Helpers;
using static Osuld.PlayMods;

internal static class ModResultTests
{
    internal static void LegacyFile(string root)
    {
        using var writer = new SerializationWriter(File.Create(Path.Join(root, "osu!.db")));
        writer.Write(12);
        writer.Write(1);
        writer.Write("old-chart.osu");
        foreach (var level in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Expert })
        {
            writer.Write(true);
            new Score { hitScore = 100 * (int)level, count300 = 1 }.WriteToStream(writer);
            writer.Write((ushort)12);
        }
    }

    internal static void Verify(string root, Beatmap map)
    {
        static void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException(reason);
        }

        var database = Path.Join(root, "osu!.db");
        var old = BeatmapDatabase.BeatmapInfo.Single(m => m.Filename == "old-chart.osu");
        Check(old.DifficultyScores.Values.All(s => s.HighScore is { Mods: None } && s.Playcount == 12), "load v12 scores");
        var score = new Score { Mods = HR | HD | DT, hitScore = 7313, comboBonusScore = 54182, spinnerBonusScore = 101,
            count300 = 50, count100 = 4, count50 = 1, maxCombo = 44 };
        var best = BeatmapDatabase.GetDifficultyInfo(map, Difficulty.Normal);
        best.HighScore = score;
        LocalScores.Record(map, Difficulty.Normal, score, null);
        BeatmapDatabase.Write();
        Check(File.Exists(database + ".pre-mods"), "preserve v12 profile");
        using (var oldReader = new SerializationReader(File.OpenRead(database)))
        {
            Check(oldReader.ReadInt32() == BeatmapDatabase.DATABASE_VERSION, "new database version");
            BeatmapDatabase.Version = 12;
            var oldLayout = oldReader.ReadBList<BeatmapInfo>();
            Check(oldLayout.Count == BeatmapDatabase.BeatmapInfo.Count &&
                oldLayout.Single(m => m.Filename == "old-chart.osu").DifficultyScores.Values.All(s =>
                    s.Playcount == 12 && s.HighScore.count300 == 1) &&
                oldLayout.Single(m => m.Filename == map.ContainerFilename).DifficultyScores[Difficulty.Normal].HighScore.hitScore == score.hitScore,
                "previous readers can still read every row without consuming the mod table");
        }
        BeatmapDatabase.BeatmapInfo = null;
        BeatmapDatabase.Initialize();
        Check(BeatmapDatabase.BeatmapInfo.Single(m => m.Filename == "old-chart.osu")
            .DifficultyScores.Values.All(s => s.HighScore.count300 == 1), "v12 record retained");
        var loaded = BeatmapDatabase.GetDifficultyInfo(map, Difficulty.Normal).HighScore;
        Check(loaded.Mods == score.Mods && loaded.totalScore == score.totalScore, "modified best survives restart");
        foreach (var mod in new[] { RX, AP, AT, CM, TP, V2 })
            LocalScores.Record(map, Difficulty.Normal, new Score { Mods = mod, count300 = 6 }, score);
        var history = LocalScores.Load(map, Difficulty.Normal);
        Check(history.Count == 1 && history[0].Mods == score.Mods && history[0].totalScore == score.totalScore,
            "ranked local score only");
    }
}
