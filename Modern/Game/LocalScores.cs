using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using osum;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.Scoring;

namespace Osuld;

// The legacy DB keeps a single record. Store the local ranking separately so
// older profiles still open, and never query the retired ranking service.
internal static class LocalScores
{
    internal const int Limit = 50;

    private static string FileFor(Beatmap map, Difficulty difficulty)
    {
        string key = map.Entry?.Id ?? Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(Path.GetFileName(map.ContainerFilename))));
        return Path.Join(GameBase.Instance.PathConfig, "scores", $"{key}-{(int)difficulty}.json");
    }

    private static List<ScoreRecord> Read(string path, Score previous)
    {
        try
        {
            if (File.Exists(path))
            {
                using var input = File.OpenRead(path);
                if (input.Length <= 128 * 1024)
                {
                    var history = JsonSerializer.Deserialize(input, ScoreContext.Default.ListScoreRecord);
                    if (history != null && history.Count <= Limit && history.All(e => e?.Valid == true)) return history;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // The original high score remains available if history is damaged.
        }

        return previous?.totalHits > 0 ? new List<ScoreRecord> { new(previous, null) } : new List<ScoreRecord>();
    }

    internal static void Record(Beatmap map, Difficulty difficulty, Score score, Score previous)
    {
        if (!score.Ranked || score.totalHits == 0) return;
        try
        {
            string path = FileFor(map, difficulty);
            var history = Read(path, previous);
            history.Add(new ScoreRecord(score, DateTime.UtcNow));
            history = history.OrderByDescending(s => s.Total).ThenByDescending(s => s.PlayedAt).Take(Limit).ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var output = File.Create(path + ".tmp"))
                JsonSerializer.Serialize(output, history, ScoreContext.Default.ListScoreRecord);
            File.Move(path + ".tmp", path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Unable to save the local ranking.");
        }
    }

    internal static List<Score> Load(Beatmap map, Difficulty difficulty)
    {
        var best = BeatmapDatabase.GetDifficultyInfo(map, difficulty)?.HighScore;
        return Read(FileFor(map, difficulty), best).Select((entry, i) => entry.ToScore(i + 1)).ToList();
    }
}

[method: JsonConstructor]
internal sealed record ScoreRecord(DateTime? PlayedAt, ushort Great, ushort Ok, ushort Meh, ushort Misses,
    ushort MaxCombo, int Hit, int Combo, int Spin, int Offset, int OffsetCount, PlayMods Mods = PlayMods.None)
{
    internal ScoreRecord(Score s, DateTime? playedAt) : this(playedAt, s.count300, s.count100, s.count50,
        s.countMiss, s.maxCombo, s.hitScore, s.comboBonusScore, s.spinnerBonusScore,
        s.hitOffsetMilliseconds, s.hitOffsetCount, s.Mods) { }

    internal bool Valid => Mods.IsValid() && !Mods.Has(ModRules.Practice) &&
                           Great + Ok + Meh + Misses > 0 && Hit >= 0 && Combo >= 0 && Spin >= 0 &&
                           (long)Hit + Combo + Spin + Score.ACCURACY_BONUS_AMOUNT < int.MaxValue;
    internal int Total => ToScore(0).totalScore;

    internal Score ToScore(int position) => new()
    {
        date = PlayedAt?.ToLocalTime() ?? default,
        count300 = Great, count100 = Ok, count50 = Meh, countMiss = Misses, maxCombo = MaxCombo,
        hitScore = Hit, comboBonusScore = Combo, spinnerBonusScore = Spin,
        hitOffsetMilliseconds = Offset, hitOffsetCount = OffsetCount,
        OnlineRank = position, guest = true, Mods = Mods
    };
}

[JsonSerializable(typeof(List<ScoreRecord>))]
internal partial class ScoreContext : JsonSerializerContext;
