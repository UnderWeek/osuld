using System.Globalization;

namespace Osuld.Library;

// Both the lightweight indexer and gameplay decode these fields. Resolve
// missing AR only after reading OD, regardless of the order in the file.
internal struct DifficultyFields
{
    private double? approachRate;
    internal readonly double ApproachRate => approachRate ?? OverallDifficulty;
    internal double OverallDifficulty { get; private set; } = 5;
    internal double CircleSize { get; private set; } = 5;
    internal double DrainRate { get; private set; } = 5;
    internal double SliderMultiplier { get; private set; } = 1.4;
    internal double SliderTickRate { get; private set; } = 1;

    public DifficultyFields() { }

    internal bool Read(string key, string value)
    {
        double Number(double min, double max)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) || !double.IsFinite(n))
                throw new InvalidDataException($"Invalid beatmap difficulty field {key}.");
            return Math.Clamp(n, min, max);
        }

        switch (key)
        {
            case "ApproachRate": approachRate = Number(0, 10); break;
            case "OverallDifficulty": OverallDifficulty = Number(0, 10); break;
            case "CircleSize": CircleSize = Number(0, 10); break;
            case "HPDrainRate": DrainRate = Number(0, 10); break;
            case "SliderMultiplier": SliderMultiplier = Number(.4, 3.6); break;
            case "SliderTickRate": SliderTickRate = Number(.5, 8); break;
            default: return false;
        }
        return true;
    }
}
