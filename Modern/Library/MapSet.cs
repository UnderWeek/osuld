namespace Osuld.Library;

/// <summary>One song in the original track list, with its real playable charts.</summary>
public sealed class MapSet
{
    private MapSet(IEnumerable<MapEntry> maps)
    {
        Difficulties = maps.OrderBy(m => m.StarRating ?? double.PositiveInfinity)
                           .ThenBy(m => m.ApproachRate)
                           .ThenBy(m => m.OverallDifficulty)
                           .ThenBy(m => m.Version, StringComparer.OrdinalIgnoreCase)
                           .ThenBy(m => m.Id, StringComparer.Ordinal).ToArray();
    }

    public IReadOnlyList<MapEntry> Difficulties { get; }

    public static IEnumerable<MapSet> Group(IEnumerable<MapEntry> entries) =>
        entries.GroupBy(m => m.TrackKey).Select(g => new MapSet(g));
}
