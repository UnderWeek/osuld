using System;
using System.Collections.Generic;
using System.Globalization;
using OpenTK;
using OpenTK.Graphics;
using osum.Audio;
using osum.GameModes.Play;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.Localisation;
using Osuld;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    // Match the native row heights, section gaps and staggered entrance. Keep
    // only visible sprites and a small margin alive, regardless of library size.
    private const float FirstY = 60, RowStep = 63, SectionGap = 20;
    private readonly record struct Row(Song Track, float Top, bool Search = false);
    private readonly List<Row> rows = new();
    private SpriteManager libraryPanels;
    private int keyboardIndex = -1;
    private float visibleOffset;
    private int revision = -1;
    private static int previousRevision = -1;
    private static string query;
    private int nextFilterTime;
    private bool filterChanged;
    private int introStart = -1000;
    internal bool Browsing => !ModsOpen && State == SelectState.SongSelect;
    private Song SelectedTrack => SelectedPanel?.Track;
    internal int VisiblePanelCount => panels.Count;

    private void RebuildRows(bool entering = false)
    {
        if (libraryPanels == null) libraryPanels = new SpriteManager { CheckSpritesAreOnScreenBeforeRendering = true };
        previewGeneration++;
        cancelHoverPreview();
        cancelLockedHoverPreview();
        bool refreshing = !entering && !filterChanged && revision != SongLibrary.Revision;
        var focusedChart = refreshing && keyboardIndex >= 0 ? rows[keyboardIndex].Track?.Current : null;
        keyboardIndex = -1;
        filterChanged = false;
        if (entering && previousRevision != SongLibrary.Revision)
        {
            query = null;
            songSelectOffset = 0;
        }
        if (!entering)
        {
            if (!refreshing) songSelectOffset = 0;
            velocity = 0;
            Player.Beatmap = null;
        }
        previousRevision = revision = SongLibrary.Revision;
        foreach (var panel in panels)
            if (panel.Beatmap != Player.Beatmap) panel.Beatmap?.Dispose();
        libraryPanels.Clear();
        panels.Clear();
        rows.Clear();

        float top = FirstY;
        string lastPack = null;
        if (query != null)
        {
            rows.Add(new Row(null, top, true));
            top += RowStep;
        }
        string[] words = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int returning = -1, focused = -1;
        foreach (var song in SongLibrary.Songs)
        {
            if (!song.Matches(words, out int difficulty)) continue;
            if (Player.Beatmap != null && song.SelectReturning(Player.Beatmap))
                returning = rows.Count;
            else if (focusedChart != null && song.SelectReturning(focusedChart))
                focused = rows.Count;
            else if (words.Length > 0) song.Choose(difficulty);
            if (lastPack != song.PackId) top += SectionGap;
            lastPack = song.PackId;
            rows.Add(new Row(song, top));
            top += RowStep;
        }
        rows.Add(new Row(null, top + SectionGap)); // Library settings remain accessible even with an empty list.
        if (returning < 0) Player.Beatmap = null;
        else Reveal(returning);
        if (focused >= 0) Reveal(focused);
        visibleOffset = songSelectOffset = offsetBound;
        LayoutPanels();
        if (focused >= 0) Highlight(focused);
    }

    private void CheckLibrary()
    {
        if (Browsing && (revision != SongLibrary.Revision || filterChanged && Clock.Time >= nextFilterTime))
            RebuildRows();
        UpdateVisibleRatings();
    }

    private int RowAt(float y)
    {
        int lo = 0, hi = rows.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (rows[mid].Top <= y) lo = mid + 1;
            else hi = mid;
        }
        return Math.Max(0, lo - 1);
    }

    private BeatmapPanel CreatePanel(int index)
    {
        var row = rows[index];
        BeatmapPanel panel;
        if (row.Track != null)
        {
            panel = new BeatmapPanel(row.Track.Current, panelSelected, index % 12);
            panel.BindTrack(row.Track);
        }
        else if (row.Search)
        {
            // Search uses one ordinary row inside the scrollable list. It only
            // exists while typing, and activating it restores the full library.
            panel = new BeatmapPanel(null, (_, _) => EndSearch(), 0);
            panel.s_Text.TextBounds.X = 480;
            panel.s_Text.TextAlignment = Graphics.Renderers.TextAlignment.Path;
            panel.s_Text.Text = string.IsNullOrEmpty(query) ? SongLibrary.T("Search", "Поиск") : query;
            panel.s_TextArtist.Text = $"{rows.Count - 2}   ·   Esc";
            panel.s_Thumbnail.Texture = Graphics.TextureManager.Load(Graphics.OsuTexture.songselect_thumb_restore);
        }
        else
        {
            panel = new BeatmapPanel(null, (_, _) => OpenLibrary(), 0) { NewSection = true };
            panel.s_Text.Text = SongLibrary.T("Beatmap sources", "Источники карт");
            panel.s_Text.Offset.Y += 16;
            panelDownloadMore = panel;
        }
        panel.RowIndex = index;
        panel.PositionAt(new Vector2(0, row.Top + visibleOffset));
        libraryPanels.Add(panel);
        return panel;
    }

    private void RemovePanel(int i)
    {
        var panel = panels[i];
        if (SelectedPanel == panel) cancelHoverPreview();
        if (PreviewingPanel == panel) cancelLockedHoverPreview();
        if (panel == panelDownloadMore) panelDownloadMore = null;
        foreach (var sprite in panel.Sprites)
        {
            libraryPanels.Sprites.Remove(sprite);
            sprite.Dispose();
        }
        panel.Beatmap?.Dispose();
        panels.RemoveAt(i);
    }

    private void LayoutPanels()
    {
        float lerp = 1 - MathF.Exp(-(float)Clock.ElapsedMilliseconds / (touchingBegun ? 30 : 80));
        visibleOffset += (songSelectOffset - visibleOffset) * lerp;
        if (Math.Abs(songSelectOffset - visibleOffset) < .1f) visibleOffset = songSelectOffset;
        int first = Math.Max(0, RowAt(-visibleOffset) - 1);
        int last = Math.Min(rows.Count - 1, RowAt(GameBase.BaseSize.Y - visibleOffset) + 1);
        for (int i = panels.Count - 1; i >= 0; i--)
            if (panels[i].RowIndex < first || panels[i].RowIndex > last) RemovePanel(i);

        float intro = 1 - Math.Clamp((Clock.ModeTime - introStart) / 300f, 0, 1);
        for (int index = first; index <= last; index++)
        {
            int i = index - first;
            if (i >= panels.Count || panels[i].RowIndex != index) panels.Insert(i, CreatePanel(index));
            var panel = panels[i];
            var pos = panel.s_BackingPlate.Position;
            float y = rows[index].Top + visibleOffset;
            if (intro > 0)
                pos.X = (400 + 300 * i) * intro * intro;
            else pos.X *= 1 - lerp;
            if (Math.Abs(pos.X) < .1f) pos.X = 0;
            // Direct movement on scroll. Ease back from the difficulty screen.
            pos.Y = panel == SelectedPanel && Math.Abs(y - pos.Y) > 1 ? pos.Y + (y - pos.Y) * lerp : y;
            if (panel.s_BackingPlate.Position != pos) panel.PositionAt(pos);
        }
    }

    private void Highlight(int index)
    {
        if (keyboardIndex == index) return;
        foreach (var panel in panels)
        {
            var plate = panel.s_BackingPlate2;
            if (panel.RowIndex == keyboardIndex) plate.FadeColour(Color4.Transparent, 80);
            if (panel.RowIndex == index) plate.FadeColour(BeatmapPanel.BACKGROUND_COLOUR, 80);
        }
        keyboardIndex = index;
    }

    private void Reveal(int index)
    {
        float y = rows[index].Top + songSelectOffset;
        if (y < FirstY) songSelectOffset += FirstY - y;
        float bottom = GameBase.BaseSize.Y - RowStep - 12;
        if (y > bottom) songSelectOffset += bottom - y;
        visibleOffset = songSelectOffset = offsetBound;
    }

    internal void Navigate(int step)
    {
        if (State == SelectState.DifficultySelect && SelectedTrack?.IsStandard == true)
        {
            int current = SelectedTrack.Index, last = SelectedTrack.Count - 1;
            ChooseChart(step == int.MinValue ? 0 : step == int.MaxValue ? last : Math.Clamp(current + step, 0, last));
            return;
        }
        if (!Browsing) return;
        if (filterChanged) RebuildRows();
        int firstTrack = query == null ? 0 : 1;
        int start = keyboardIndex < 0 ? Math.Max(firstTrack, RowAt(FirstY + RowStep/2 - visibleOffset)) : keyboardIndex;
        int index = step switch
        {
            int.MinValue => firstTrack,
            int.MaxValue => rows.Count - 1,
            _ => Math.Clamp(keyboardIndex < 0 && Math.Abs(step) == 1 ? start : start + step, firstTrack, rows.Count - 1)
        };
        FocusRow(index);
    }

    internal void RandomSong()
    {
        if (!Browsing) return;
        if (filterChanged) RebuildRows();
        int first = query == null ? 0 : 1;
        int count = rows.Count - first - 1; // Exclude the library settings row.
        if (count < 1) return;
        bool skipCurrent = count > 1 && keyboardIndex >= first && keyboardIndex < first + count;
        int index = first + Random.Shared.Next(skipCurrent ? count - 1 : count);
        if (skipCurrent && index >= keyboardIndex) index++;
        FocusRow(index);
    }

    private void FocusRow(int index)
    {
        velocity = 0;
        introStart = -1000;
        Reveal(index);
        LayoutPanels();
        Highlight(index);
    }

    internal void Resize()
    {
        if (ModsOpen) modPage.Layout();
        RefreshModButton();
        songSelectOffset = visibleOffset = offsetBound;
        circles?.Layout();
        if (State == SelectState.SongInfo)
            foreach (var sprite in songInfoSpriteManager.Sprites)
                if (sprite is Cover cover) cover.ScaleScalar = ChartCoverScale;
        foreach (var panel in panels) panel.Difficulties?.Layout(panel.s_TextArtist);
        if (rankingSpriteManager != null && rankingScores != null)
            rankingSpriteManager.FitContent(50 + (ScorePanel.PANEL_HEIGHT + 3) * rankingScores.Count);
    }

    internal void Scroll(float delta)
    {
        if (ModsOpen) return;
        if (State == SelectState.DifficultySelect) { ScrollVariants(delta); return; }
        if (State == SelectState.RankingDisplay) { rankingSpriteManager?.ScrollBy(delta * RowStep); return; }
        if (!Browsing) return;
        Highlight(-1);
        velocity = 0;
        touchingBegun = true;
        introStart = -1000;
        songSelectOffset = Math.Clamp(songSelectOffset + delta * RowStep, offset_min, 0);
    }

    internal void OpenLibrary()
    {
        if (!Browsing) return;
        AudioEngine.PlaySample(OsuSamples.MenuHit);
        State = SelectState.Exiting;
        Player.Beatmap = null;
        osum.GameModes.Options.Options.OpenLibrary();
    }

    internal void BeginSearch()
    {
        if (!Browsing) return;
        query = "";
        QueueFilter(0);
    }

    internal void TypeSearch(string input)
    {
        if (!Browsing || string.IsNullOrWhiteSpace(input) && (query == null || input != " ")) return;
        string next = (query ?? "") + input.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
        if (next.Length > 96) next = next[..(char.IsHighSurrogate(next[95]) ? 95 : 96)];
        if (next != query)
        {
            query = next;
            QueueFilter(80);
        }
    }

    private void QueueFilter(int delay)
    {
        introStart = -1000;
        nextFilterTime = Clock.Time + delay;
        filterChanged = true;
    }

    internal void Backspace()
    {
        if (!Browsing || query == null) return;
        if (query.Length == 0) { EndSearch(); return; }
        query = query[..StringInfo.ParseCombiningCharacters(query)[^1]];
        QueueFilter(50);
    }

    private void EndSearch()
    {
        query = null;
        QueueFilter(0);
    }

    internal void ClearSearch()
    {
        if (Browsing && query != null) EndSearch();
    }

    internal void GoBack() => onBackPressed(null, EventArgs.Empty);

    internal void StartSelected()
    {
        if (State == SelectState.LoadingPreview) startAfterPreview = true;
        else if (State == SelectState.DifficultySelect) onStartButtonPressed(null, EventArgs.Empty);
        else if (Browsing)
        {
            if (filterChanged) RebuildRows();
            if (query != null && rows.Count == 2) return;
            if (keyboardIndex < 0) Navigate(1);
            if (keyboardIndex == rows.Count - 1) { OpenLibrary(); return; }
            var panel = panels.Find(p => p.RowIndex == keyboardIndex);
            if (panel?.Beatmap == null) return;
            lastDownTime = Clock.ModeTime;
            showDifficultySelection(panel);
        }
    }
}
