using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenTK.Graphics;
using osum.Audio;
using osum.GameModes.Play;
using osum.GameplayElements.Beatmaps;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    // Let file reads, archive decompression and MP3 indexing overlap with the
    // old menu animation. A superseded request must never replace active audio.
    private int previewGeneration;
    private bool startAfterPreview;
    private readonly List<int> previewSteps = new();

    private async void PrepareSelection(BeatmapPanel panel, bool instant)
    {
        int generation = ++previewGeneration;
        startAfterPreview = false;
        previewSteps.Clear();
        var delay = Task.Delay(instant ? 0 : 400);
        var map = panel.Beatmap;
        using var prepared = await Prepare(map);
        await delay;
        if (generation != previewGeneration || State != SelectState.LoadingPreview || Player.Beatmap != map ||
            Director.CurrentMode != this) return;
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
        // Keep keyboard actions made during the original preview transition
        // local to this selection. Escape invalidates the generation above.
        foreach (var step in previewSteps) ChangeVariant(step);
        if (startAfterPreview) StartSelected();
    }

    private async void PrepareHover(BeatmapPanel panel)
    {
        int generation = ++previewGeneration;
        using var prepared = await Prepare(panel.Beatmap);
        if (generation != previewGeneration || SelectedPanel != panel || State != SelectState.SongSelect ||
            SelectedPanelHoverGlow == null || Director.CurrentMode != this) return;
        if (prepared == null)
        {
            cancelHoverPreview();
            return;
        }
        prepared.Activate();
        playFromPreview();

        // End the volume ducking as soon as the preview starts, and let the
        // existing cycling highlight follow its row until another song wins.
        var glow = SelectedPanelHoverGlow;
        glow.Transformations.Clear();
        glow.Alpha = 1;
        glow.Colour = Color4.White;
        glow.FadeOut(500, .8f);
        glow.Transformations[0].Looping = true;
        panel.Add(glow);
        SelectedPanelHoverGlowLockedIn = glow;
        SelectedPanelHoverGlow = null;
        PreviewingPanel = panel;
    }

    private static readonly SemaphoreSlim decoding = new(1);

    private async Task<ModernMusic.Prepared> Prepare(Beatmap map)
    {
        var music = (ModernMusic)AudioEngine.Music;
        string id = map.PackageIdentifier;
        if (id == music.LastLoaded) return null;
        int generation = previewGeneration;
        await decoding.WaitAsync();
        try
        {
            if (generation != previewGeneration) return null;
            return await Task.Run(() =>
            {
                // A classic package has one shared file position. Open another
                // reader for audio so a thumbnail read cannot disturb it.
                using var independent = map.IsStandard ? null : new Beatmap(map.ContainerFilename);
                var input = independent ?? map;
                return music.PrepareTrack(input.GetFileBytes(input.AudioFilename), id);
            });
        }
        finally { decoding.Release(); }
    }
}
