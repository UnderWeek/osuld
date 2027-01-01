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

    public Task<MapSet> WithMissingRatingsAsync(Func<MapEntry, double?> calculate, CancellationToken token)
    {
        if (Difficulties.All(d => d.StarRating.HasValue)) return Task.FromResult(this);
        return Task.Run(() =>
        {
            var rated = new List<MapEntry>(Difficulties.Count);
            foreach (var chart in Difficulties)
            {
                token.ThrowIfCancellationRequested();
                double? stars = chart.StarRating ?? calculate(chart);
                rated.Add(chart with { StarRating = stars });
            }
            return new MapSet(rated);
        }, token);
    }

    public static IEnumerable<MapSet> Group(IEnumerable<MapEntry> entries) =>
        entries.GroupBy(m => m.TrackKey).Select(g => new MapSet(g));
}
