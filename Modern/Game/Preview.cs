using System;
using System.Threading.Tasks;
using osum.Audio;
using osum.GameModes.Play;
using osum.GameplayElements.Beatmaps;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    // Let file reads, archive decompression and MP3 indexing overlap with the
    // old menu animation. A superseded request must never replace active audio.
    private int previewGeneration;

    private async void PrepareSelection(BeatmapPanel panel, bool instant)
    {
        int generation = ++previewGeneration;
        var delay = Task.Delay(instant ? 0 : 400);
        var map = panel.Beatmap;
        using var prepared = await Prepare(map);
        await delay;
        if (generation != previewGeneration || State != SelectState.LoadingPreview || Player.Beatmap != map) return;
        prepared?.Activate();
        if (AudioEngine.Music.LastLoaded != map.PackageIdentifier)
        {
            leaveDifficultySelection(null, EventArgs.Empty);
            GameBase.Notify(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru"
                ? "Не удалось открыть аудио карты. Обновите список или проверьте формат файла."
                : "Cannot open map audio. Refresh the list or check the file format.");
            return;
        }
        showDifficultySelection2(instant);
    }

    private async void PrepareHover(BeatmapPanel panel)
    {
        int generation = ++previewGeneration;
        using var prepared = await Prepare(panel.Beatmap);
        if (generation != previewGeneration || SelectedPanel != panel || State != SelectState.SongSelect || prepared == null) return;
        prepared.Activate();
        playFromPreview();
        PreviewingPanel = panel;
    }

    private static Task<ModernMusic.Prepared> Prepare(Beatmap map)
    {
        var music = (ModernMusic)AudioEngine.Music;
        if (map.PackageIdentifier == music.LastLoaded) return Task.FromResult<ModernMusic.Prepared>(null);
        return Task.Run(() => music.PrepareTrack(map.GetFileBytes(map.AudioFilename), map.PackageIdentifier));
    }
}
