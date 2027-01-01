using Realms;

internal partial class BeatmapSet : IRealmObject
{
    [PrimaryKey]
    public Guid ID { get; set; }
    public bool DeletePending { get; set; }
    public IList<RealmNamedFileUsage> Files { get; } = null!;
    public IList<BeatmapInfo> Beatmaps { get; } = null!;
}

internal partial class BeatmapInfo : IRealmObject
{
    [PrimaryKey]
    public string Hash { get; set; } = "";
    public double StarRating { get; set; }
}

internal partial class RealmNamedFileUsage : IEmbeddedObject
{
    public string Filename { get; set; } = "";
    public RealmFile? File { get; set; }
}

[MapTo("File")]
internal partial class RealmFile : IRealmObject
{
    [PrimaryKey]
    public string Hash { get; set; } = "";
}
