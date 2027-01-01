using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OpenTK.Graphics;
using Osuld;
using Osuld.Library;
using osum.Audio;
using osum.GameModes.Play;
using osum.GameplayElements.Beatmaps;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    // Let file reads, archive decompression and MP3 indexing overlap with the
    // old menu animation. A superseded request must never replace active audio.
    private int previewGeneration;
    private CancellationTokenSource ratingRequest;
    private readonly CancellationTokenSource listLifetime = new();
    private Song ratingSong;
    private Task<MapSet> listRatings;
    private bool startAfterPreview;
    private readonly List<int> previewSteps = new();

    // At most one background calculation for the list. Only start work
    // on a settled, visible row, never on every song in a large collection.
    private void UpdateVisibleRatings()
    {
        if (!Browsing || filterChanged || GameApp.CalculateStars == null || Input.InputManager.IsPressed) return;
        if (listRatings != null)
        {
            if (!listRatings.IsCompleted) return;
            ratingSong.UpdateRatings(listRatings.GetAwaiter().GetResult());
            foreach (var panel in panels)
            {
                if (panel.Track != ratingSong) continue;
                if (Player.Beatmap == panel.Beatmap) Player.Beatmap = ratingSong.Current;
                panel.Beatmap = ratingSong.Current;
            }
            ratingSong = null;
            listRatings = null;
        }

        if (Math.Abs(songSelectOffset - visibleOffset) > 1 || Math.Abs(velocity) > .5f) return;
        foreach (var panel in panels)
        {
            if (panel.Track?.NeedsRatings != true) continue;
            float top = panel.s_BackingPlate.Position.Y;
            if (top + RowStep <= FirstY || top >= GameBase.BaseSize.Y) continue;
            ratingSong = panel.Track;
            listRatings = ratingSong.Set.WithMissingRatingsAsync(GameApp.CalculateStars, listLifetime.Token);
            break;
        }
    }

    private async void PreparePlay()
    {
        int generation = previewGeneration;
        var map = Player.Beatmap;
        bool StillStarting() => generation == previewGeneration && Director.CurrentMode == this &&
            State == SelectState.Starting && Player.Beatmap == map;

        // Hide archive I/O, sorting and timing-point decoding inside the
        // original start animation. Game objects are still created on the UI
        // thread, and an interrupted transition cannot publish an old chart.
        var animation = Task.Delay(800);
        if (!GameHost.Mobile && !Player.Autoplay) Graphics.pTexture.PrepareSheet("ranking");
        StandardBeatmap chart;
        ModernMusic.Prepared playback = null;
        try
        {
            chart = map.IsStandard ? await Task.Run(map.ReadChart) : null;
            if (map.Mods.Has(ModRules.Speed) && StillStarting() && AudioEngine.Music is ModernMusic music)
            {
                var mods = map.Mods;
                string id = map.PlayAudioId;
                playback = await Task.Run(() => music.PrepareTrack(map.GetFileBytes(map.AudioFilename), id, mods));
                if (playback == null)
                {
                    if (!StillStarting()) return;
                    leaveDifficultySelection(null, EventArgs.Empty);
                    GameBase.Notify(SongLibrary.T("Unable to change playback speed.", "Не удалось изменить скорость трека."));
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                   or FormatException or OverflowException or ArgumentException or NotSupportedException)
        {
            if (!StillStarting()) return;
            leaveDifficultySelection(null, EventArgs.Empty);
            GameBase.Notify(Osuld.SongLibrary.T(
                "Could not read this difficulty. Refresh the list or choose another chart.",
                "Не удалось открыть сложность. Обновите список или выберите другую карту."));
            return;
        }
        using (playback)
        {
            await animation;
            if (!StillStarting()) return;
            playback?.Activate();
            map.PreparedChart = chart;
            Director.ChangeMode(OsuMode.Play);
        }
    }

    private async void PrepareSelection(BeatmapPanel panel, bool instant)
    {
        int generation = ++previewGeneration;
        using var request = new CancellationTokenSource();
        ratingRequest = request;
        startAfterPreview = false;
        watchAfterPreview = PlayMods.None;
        previewSteps.Clear();
        var delay = Task.Delay(instant ? 0 : 400);
        var map = panel.Beatmap;
        var song = panel.Track;
        // Opening a song during its background calculation reuses the work.
        var ratings = song.NeedsRatings && GameApp.CalculateStars != null
            ? song == ratingSong ? listRatings.WaitAsync(request.Token)
                : song.Set.WithMissingRatingsAsync(GameApp.CalculateStars, request.Token)
            : null;
        using var prepared = await Prepare(map);
        try
        {
            if (ratings != null)
            {
                var rated = await ratings;
                if (request.IsCancellationRequested || generation != previewGeneration || Director.CurrentMode != this) return;
                song.UpdateRatings(rated);
                map = panel.Beatmap = Player.Beatmap = song.Current;
            }
        }
        catch (OperationCanceledException) { return; }
        finally { if (ratingRequest == request) ratingRequest = null; }
        await delay;
        if (generation != previewGeneration || State != SelectState.LoadingPreview || Player.Beatmap != map ||
            Director.CurrentMode != this) return;
        prepared?.Activate();
        if (AudioEngine.Music.LastLoaded != map.PackageIdentifier)
        {
            leaveDifficultySelection(null, EventArgs.Empty);
            GameBase.Notify(GameHost.Language.TwoLetterISOLanguageName == "ru"
                ? "Не удалось открыть аудио карты. Обновите список или проверьте формат файла."
                : "Cannot open map audio. Refresh the list or check the file format.");
            return;
        }
        showDifficultySelection2(instant);
        // Keep keyboard actions made during the original preview transition
        // local to this selection. Escape invalidates the generation above.
        foreach (var step in previewSteps) ChangeVariant(step);
        if (watchAfterPreview != PlayMods.None) Watch(watchAfterPreview == PlayMods.CM);
        else if (startAfterPreview) StartSelected();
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
