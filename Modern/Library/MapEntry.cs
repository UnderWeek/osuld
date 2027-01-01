namespace Osuld.Library;

public enum MapSource { Local, Stable, Lazer }

/// <summary>One playable osu!standard difficulty. Dispose each returned stream after use.</summary>
public sealed record MapEntry
{
    private readonly MapFiles files;
    private readonly MapMetadata metadata;
    private readonly string path;

    internal MapEntry(MapFiles files, string path, MapMetadata metadata, double? stars)
    {
        this.files = files;
        this.path = path;
        this.metadata = metadata;
        StarRating = stars;
    }

    /// <summary>Content identifier shared by identical difficulties across installations.</summary>
    public string Id => metadata.Id;
    public string Title => metadata.Title;
    public string Artist => metadata.Artist;
    public string Creator => metadata.Creator;
    public string Version => metadata.Version;
    public string? TitleUnicode => metadata.TitleUnicode;
    public string? ArtistUnicode => metadata.ArtistUnicode;
    public string? Source => metadata.Source;
    public double ApproachRate => metadata.ApproachRate;
    public double CircleSize => metadata.CircleSize;
    public double OverallDifficulty => metadata.OverallDifficulty;
    public double DrainRate => metadata.DrainRate;
    public double SliderMultiplier => metadata.SliderMultiplier;
    public double SliderTickRate => metadata.SliderTickRate;
    public string Filename => Path.GetFileName(path);
    public double? StarRating { get; internal init; }
    public int PreviewTime => metadata.PreviewTime;
    public string AudioFilename => metadata.AudioFilename;
    public string? BackgroundFilename => metadata.BackgroundFilename;

    // A FolderFiles spans the whole installation, an ArchiveFiles or LazerFiles
    // represents just one set. Include the relative audio path so unrelated
    // folders with the same title (and files named audio.mp3) remain separate.
    internal (MapFiles, string, string, string) TrackKey =>
        (files, ResolveFile(AudioFilename)!.ToUpperInvariant(), Artist.ToUpperInvariant(), Title.ToUpperInvariant());

    public Stream OpenMap() => files.Open(path, MapFiles.MapSizeLimit)
        ?? throw new FileNotFoundException("Map no longer available. Refresh the library.", Filename);

    /// <summary>Open a shared .osb only from the chart's own directory.</summary>
    public Stream? OpenStoryboard() => files.OpenStoryboard(path);

    public Stream? OpenFile(string name) => OpenAsset(name, MapFiles.MediaSizeLimit);

    internal Stream? OpenAsset(string name, int limit)
    {
        var relative = ResolveFile(name);
        return relative == null ? null : files.Open(relative, Math.Min(limit, MapFiles.MediaSizeLimit));
    }

    internal string? ResolveFile(string name)
    {
        string? normalized = MapFiles.Normalize(name);
        if (normalized == null)
            return null;

        string? directory = Path.GetDirectoryName(path);
        return string.IsNullOrEmpty(directory)
            ? normalized
            : Path.Join(directory, normalized).Replace('\\', '/');
    }
}
