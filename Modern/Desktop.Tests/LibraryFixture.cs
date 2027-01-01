using System.Globalization;
using System.IO.Compression;
using SkiaSharp;

internal static class LibraryFixture
{
    // Use synthetic charts and a silent PCM track. No installed data is needed.
    public const int SongCount = 250;
    public const string Featured = "Glass shoreline";
    public const string Folder = "A large music library containing a full Songs directory";

    // Controlled fixtures for the colour scale, wide selection and pagination.
    // The regular desktop flow uses the real offline calculator.
    internal static void WriteCircleSets(string root)
    {
        File.WriteAllBytes(Path.Join(root, "silence.wav"), Silence());
        foreach (var (title, count) in new[]
                 { ("Solstice", 1), ("Arches", 2), ("Spectrum", 15), ("Marathon", 40), ("Parade", 57) })
            for (int i = 0; i < count; i++)
            {
                string version = count switch
                {
                    1 => "Очень длинное название сложности для проверки отступов и букв",
                    2 => i == 0 ? "Arles" : "Midnight",
                    _ => $"Chart {i + 1}"
                };
                var chart = Chart(title, version, count == 2 ? 9.3 : 1 + 9d * i / count);
                // Same AR, different CS/OD/HP. A stale caption is easy to
                // overlook when only the name and star badge are changing.
                if (version == "Midnight")
                    chart = chart.Replace("CircleSize:4", "CircleSize:3.75")
                        .Replace("OverallDifficulty:6.5", "OverallDifficulty:9.25")
                        .Replace("HPDrainRate:3", "HPDrainRate:5.5")
                        .Replace("SliderMultiplier:1.4", "SliderMultiplier:1.75")
                        .Replace("SliderTickRate:1", "SliderTickRate:2");
                File.WriteAllText(Path.Join(root, $"{title}-{i}.osu"), chart.Replace(
                    "A long artist name for checking the native difficulty meter and the score screen", "Stream tests"));
            }
    }

    internal static double? Stars(Osuld.Library.MapEntry map)
    {
        int i = int.Parse(Path.GetFileNameWithoutExtension(map.Filename).Split('-')[1]);
        return map.Title switch
        {
            "Solstice" => null,
            "Arches" => i == 0 ? 8.51 : 8.92,
            "Spectrum" => 1.15 + i * .53,
            _ => .7 + i * .25
        };
    }

    public static string Write(string root, bool includeSlider = false)
    {
        string stable = Path.Join(root, Folder);
        var songs = Directory.CreateDirectory(Path.Join(stable, "Songs")).FullName;
        var silence = Silence();
        File.WriteAllBytes(Path.Join(songs, "silence.wav"), silence);
        for (int i = 0; i < SongCount - 1; i++)
            File.WriteAllText(Path.Join(songs, $"{i:D4}.osu"), Chart($"Song {i:D4}", "Demo", 8));
        string[] difficulties = ["Low", "First", "Second", "Third", "Extreme"];
        double[] rates = [3, 5, 7.5, 9.5, 10];
        WriteCover("lower.png", SKColors.Red);
        WriteCover("upper.png", SKColors.Lime);

        void WriteCover(string name, SKColor colour)
        {
            using var bitmap = new SKBitmap(8, 8);
            bitmap.Erase(colour);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var output = File.Create(Path.Join(songs, name));
            data.SaveTo(output);
        }

        for (int i = 0; i < difficulties.Length; i++)
        {
            string chart = Chart(Featured, difficulties[i], rates[i]);
            if (includeSlider) chart += "\n116,192,4500,2,0,L|396:192,1,280\n";
            File.WriteAllText(Path.Join(songs, $"{difficulties[i]}.osu"), chart);
        }

        using (var zip = ZipFile.Open(Path.Join(root, "import.osz"), ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("nested/local.osu").Open()))
                writer.Write(Chart("Archive only", "Normal", 6));
            using var audio = zip.CreateEntry("nested/silence.wav").Open();
            audio.Write(silence);
        }
        return stable;
    }

    internal static byte[] Silence()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        const int rate = 22050, bytes = rate * 2 * 7;
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        writer.Write(new byte[bytes]);
        return buffer.ToArray();
    }

    private static string Chart(string title, string difficulty, double ar) => $"""
        osu file format v14

        [General]
        AudioFilename: silence.wav
        Mode: 0

        [Metadata]
        Title:{title}
        TitleUnicode:Проверка длинного названия на русском языке со знаками препинания и специальными символами
        Artist:A long artist name for checking the native difficulty meter and the score screen
        ArtistUnicode:Тестовый исполнитель
        Creator:Local test
        Version:{difficulty}
        Source:Game tests

        [Difficulty]
        ApproachRate:{ar.ToString(CultureInfo.InvariantCulture)}
        OverallDifficulty:6.5
        CircleSize:4
        HPDrainRate:3
        SliderMultiplier:1.4
        SliderTickRate:1

        [Events]
        {(title == Featured ? $"0,0,\"{(ar <= 7.5 ? "lower" : "upper")}.png\",0,0" : "")}

        [TimingPoints]
        0,500,4,1,0,85,1,0

        [HitObjects]
        32,358,1800,1,0,0:0:0:0:
        256,192,2500,1,0,0:0:0:0:
        489,32,3600,1,0,0:0:0:0:
        """;
}
