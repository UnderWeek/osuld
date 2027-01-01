using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using OpenTK;
using OpenTK.Graphics;
using Osuld;
using osum.GameplayElements.Beatmaps;
using osum.Graphics.Renderers;
using osum.Graphics.Sprites;
using static Osuld.SongLibrary;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    private static float ChartCoverScale =>
        Math.Max(GameBase.BaseSize.X / 512, GameBase.BaseSize.Y / 288) / GameBase.SpriteToBaseRatio;

    private void AddChartInfo(Beatmap map)
    {
        var entry = map.Entry;
        var light = new Color4(202, 217, 229, 255);
        bool extraTitle = entry.TitleUnicode != null && entry.TitleUnicode != entry.Title;
        bool extraArtist = entry.ArtistUnicode != null && entry.ArtistUnicode != entry.Artist;
        float y = -119 - (extraTitle ? 15 : 0) - (extraArtist ? 14 : 0) - (entry.Source != null ? 14 : 0);

        Line(entry.Title, y, 29, Color4.White, 365);
        if (extraTitle) Line(entry.TitleUnicode, y += 31, 19, light, 365);
        Line(T("by ", "") + entry.Artist, y += 32, 22, Color4.White, 365);
        if (extraArtist) Line(entry.ArtistUnicode, y += 27, 18, light, 365);
        if (entry.Source != null) Line(entry.Source, y + 28, 18, light);

        Line(SelectedMods == PlayMods.None ? entry.Version : $"{SelectedMods.Codes()}   {entry.Version}", 0, 25, Color4.SkyBlue);
        Line(DifficultyCircles.Parameters(entry), 32, 20, Color4.White);
        var timing = Line("", 63, 19, Color4.White);
        var objects = Line("", 92, 18, Color4.White);
        string speed = entry.SliderMultiplier.ToString("0.###", CultureInfo.InvariantCulture);
        string rate = entry.SliderTickRate.ToString("0.###", CultureInfo.InvariantCulture);
        if (SelectedMods.Has(PlayMods.TP))
            Line(T("Hit the centre in time for 250 points.", "За точное попадание в центр — 250 очков."), 120, 17, light);
        else Line(T($"Slider multiplier {speed}×    Tick rate {rate}", $"Множитель слайдера {speed}×    Тиков на долю {rate}"),
                120, 17, light);
        if (!string.IsNullOrWhiteSpace(entry.Creator))
            Line(T("Level design by ", "Автор карты — ") + entry.Creator, 164, 18, Color4.White, 385);

        _ = LoadChartStatistics(map, timing, objects);

        pText Line(string value, float offset, int size, Color4 colour, float width = 470)
        {
            var line = new pText(value, size, new Vector2(0, offset), 1, true, colour)
            {
                Field = FieldTypes.StandardSnapCentre, Origin = OriginTypes.Centre, TextShadow = true,
                TextAlignment = TextAlignment.LeftFixed, TextBounds = new Vector2(width, 0)
            };
            songInfoSpriteManager.Add(line);
            return line;
        }
    }

    // The full object list is only needed on Song Info. Never decode it
    // on the render thread or while scrolling the song list.
    private async Task LoadChartStatistics(Beatmap map, pText timing, pText objects)
    {
        var token = listLifetime.Token;
        var mods = SelectedMods;
        bool Current() => !token.IsCancellationRequested && State == SelectState.SongInfo &&
            SelectedPanel?.Beatmap == map && songInfoSpriteManager.Sprites.Contains(timing);
        ChartStatistics stats;
        try
        {
            stats = await Task.Run(() => ChartStatistics.From(map.ReadChart(), mods), token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                   or FormatException or OverflowException or ArgumentException or NotSupportedException)
        {
            if (Current()) timing.Text = T("Chart details unavailable", "Подробности карты недоступны");
            return;
        }
        if (!Current()) return;

        double speed = mods.Rate();
        int seconds = (int)(stats.Duration / speed / 1000);
        string low = (stats.MinBpm * speed).ToString("0.##", CultureInfo.InvariantCulture);
        string high = (stats.MaxBpm * speed).ToString("0.##", CultureInfo.InvariantCulture);
        string bpm = low == high ? low : $"{low}–{high}";
        timing.Text = $"{seconds / 60}:{seconds % 60:00}    {bpm} BPM    {T("Max combo", "Макс. комбо")} {stats.MaxCombo}×";
        objects.Text = mods.Has(PlayMods.TP)
            ? T($"Targets {stats.Circles}", $"Мишени {stats.Circles}")
            : T($"Circles {stats.Circles}    Sliders {stats.Sliders}    Spinners {stats.Spinners}",
                $"Круги {stats.Circles}    Слайдеры {stats.Sliders}    Спиннеры {stats.Spinners}");
    }
}
