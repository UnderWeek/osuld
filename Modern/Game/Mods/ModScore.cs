using System;
using System.Collections.Generic;
using Osuld;
using osum.GameplayElements.HitObjects;
using osum.GameplayElements.HitObjects.Osu;

namespace osum.GameplayElements.Scoring;

public partial class Score
{
    internal PlayMods Mods;
    internal bool Ranked => !Mods.Has(ModRules.Practice);
    internal int ModAccuracyBonus;
    internal int TargetPoints;

    internal float ModAccuracy => totalHits == 0 ? 0 :
        Mods.Has(PlayMods.TP) ? (float)TargetPoints / (250 * totalHits) :
        (float)(count300 * 6 + count100 * 2 + count50) / (6 * totalHits);

    // Score records keep the raw component values. Round cumulative totals
    // so the four rows on the result screen sum to the exact final score.
    private int Adjust(long score) => (int)Math.Clamp(Math.Round(score * Mods.Multiplier()), 0, int.MaxValue);
    internal int AdjustedHits => Adjust(hitScore);
    internal int AdjustedCombo => Adjust((long)hitScore + comboBonusScore) - AdjustedHits;
    internal int AdjustedAccuracy => Adjust((long)hitScore + comboBonusScore + accuracyBonusScore)
        - Adjust((long)hitScore + comboBonusScore);
    internal int AdjustedSpin => totalScore - Adjust((long)hitScore + comboBonusScore + accuracyBonusScore);
}

internal sealed class ScoreV2
{
    private readonly double maximum;
    private readonly int count;
    private double earned;
    private int combo;

    internal ScoreV2(IReadOnlyList<HitObject> notes)
    {
        count = notes.Count;
        int fullCombo = 0;
        foreach (var note in notes)
        {
            if (note is Slider slider) fullCombo += slider.RepeatCount + slider.TickCount;
            maximum += 300d * (10 + fullCombo++);
        }
    }

    internal void Judge(Score score, ScoreChange value)
    {
        value &= ~ScoreChange.ComboAddition;
        if (value is ScoreChange.Miss or ScoreChange.MissMinor) combo = 0;
        else if (value is ScoreChange.SliderEnd or ScoreChange.SliderTick or ScoreChange.SliderRepeat) combo++;
        else if (value is ScoreChange.Hit300 or ScoreChange.Hit100 or ScoreChange.Hit50)
        {
            int points = value == ScoreChange.Hit300 ? 300 : value == ScoreChange.Hit100 ? 100 : 50;
            earned += points * (double)(10 + combo++);
        }
        // The spinner bonus is independent of the normalized million.
        score.hitScore = 0;
        score.comboBonusScore = maximum <= 0 ? 0 : (int)Math.Round(700000 * Math.Min(1, earned / maximum));
        score.ModAccuracyBonus = count == 0 ? 0 :
            (int)Math.Round(300000 * Math.Pow(score.accuracy, 10) * score.totalHits / count);
    }
}
