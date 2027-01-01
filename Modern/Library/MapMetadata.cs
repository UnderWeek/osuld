using System.Security.Cryptography;

namespace Osuld.Library;

internal sealed record MapMetadata(string Id, string Title, string Artist, string Creator, string Version,
                                   double ApproachRate, double OverallDifficulty, double CircleSize, double DrainRate,
                                   double SliderMultiplier, double SliderTickRate, int PreviewTime,
                                   string AudioFilename, string? BackgroundFilename,
                                   string? TitleUnicode, string? ArtistUnicode, string? Source)
{
    internal static MapMetadata? Parse(Stream stream)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        string title = "", artist = "", creator = "", version = "", section = "";
        string? audio = null, background = null, nativeTitle = null, nativeArtist = null, source = null;
        var difficulty = new DifficultyFields();
        int preview = -1, offset = 0;

        while (reader.ReadLine() is { } raw)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (line[0] == '[')
            {
                section = line;
                continue;
            }

            switch (section)
            {
                case "":
                    const string header = "osu file format v";
                    if (line.StartsWith(header, StringComparison.Ordinal) &&
                        int.TryParse(line.AsSpan(header.Length), out int format) && format < 5)
                        offset = 24;
                    continue;
                case "[Events]":
                    if (line.StartsWith("0,", StringComparison.Ordinal) || line.StartsWith("Background,", StringComparison.Ordinal))
                    {
                        // A quoted background filename may itself contain commas.
                        string[] fields = line.Split(',', 3);
                        if (fields.Length == 3)
                        {
                            string rest = fields[2].Trim();
                            int end = rest.StartsWith('"') ? rest.IndexOf('"', 1) : rest.IndexOf(',');
                            background = MapFiles.Normalize((end < 0 ? rest : rest[..end]).Trim('"'));
                        }
                    }
                    continue;
                case "[HitObjects]":
                    if (audio == null || line.Count(c => c == ',') < 4)
                        return null;

                    stream.Position = 0;
                    return new MapMetadata(Convert.ToHexString(SHA256.HashData(stream)), title, artist, creator, version,
                        difficulty.ApproachRate, difficulty.OverallDifficulty, difficulty.CircleSize, difficulty.DrainRate,
                        difficulty.SliderMultiplier, difficulty.SliderTickRate, preview == -1 ? preview : preview + offset,
                        audio, background, nativeTitle, nativeArtist, source);
            }

            int colon = line.IndexOf(':');
            if (colon < 0)
                continue;

            string key = line[..colon].Trim();
            string value = line[(colon + 1)..].Trim();
            if (value.Length == 0)
                continue;
            if ((section is "[General]" or "[Difficulty]") && difficulty.Read(key, value))
                continue;
            switch (section, key)
            {
                case ("[General]", "Mode") when value != "0": return null;
                case ("[General]", "AudioFilename"): audio = MapFiles.Normalize(value.Trim('"')); break;
                case ("[General]", "PreviewTime") when int.TryParse(value, out int ms): preview = ms; break;
                case ("[Metadata]", "Title"): title = value; break;
                case ("[Metadata]", "Artist"): artist = value; break;
                case ("[Metadata]", "TitleUnicode"): nativeTitle = value; break;
                case ("[Metadata]", "ArtistUnicode"): nativeArtist = value; break;
                case ("[Metadata]", "Source"): source = value; break;
                case ("[Metadata]", "Creator"): creator = value; break;
                case ("[Metadata]", "Version"): version = value; break;
            }
        }

        return null;
    }
}
