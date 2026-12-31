using System;
using System.Linq;
using OpenTK;
using osum.GameModes.Play;
using osum.GameplayElements.Beatmaps;
using osum.Graphics.Sprites;
using Osuld;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    private readonly SpriteManager libraryPanels = new() { CheckSpritesAreOnScreenBeforeRendering = true };
    private int keyboardIndex = -1;
    internal long LoadedRevision { get; private set; } = -1;
    internal bool Browsing => State == SelectState.SongSelect;

    internal static string Shorten(string text, int length) =>
        text.Length > length ? text[..length] + "…" : text;

    internal void RefreshPage(bool entering = false)
    {
        if (!Browsing) return;
        keyboardIndex = -1;
        previewGeneration++;
        cancelHoverPreview();
        cancelLockedHoverPreview();
        GameBase.Scheduler.Cancel(previewDelegate);
        if (!entering)
        {
            songSelectOffset = velocity = 0;
            Player.Beatmap = null;
        }
        foreach (var map in maps)
            if (map != Player.Beatmap) map.Dispose();
        libraryPanels.Clear();
        panels.Clear();
        maps.Clear();
        foreach (Beatmap map in LibraryBar.VisibleMaps())
        {
            maps.Add(map);
            var panel = new BeatmapPanel(map, panelSelected, panels.Count);
            // No thumbnail requests for off-screen rows during page setup.
            foreach (var sprite in panel.Sprites) sprite.Position = new Vector2(0, 60 + panels.Count * 63);
            libraryPanels.Add(panel);
            panels.Add(panel);
        }
        if (Player.Beatmap != null && !maps.Any(m => m.ContainerFilename == Player.Beatmap.ContainerFilename))
            Player.Beatmap = null;
        songSelectOffset = offsetBound;
        LoadedRevision = LibraryBar.PageRevision;
    }

    // Retargeting every sprite tween on every scroll event produced heavy GC
    // pressure. Smooth the row once, then move its child sprites as a unit.
    private void LayoutPanels()
    {
        float target = 60 + songSelectOffset;
        float lerp = 1 - MathF.Exp(-(float)Helpers.Clock.ElapsedMilliseconds / (touchingBegun ? 30 : 80));
        foreach (var panel in panels)
        {
            Vector2 pos = panel.s_BackingPlate.Position;
            pos.X *= 1 - lerp;
            pos.Y += (target - pos.Y) * lerp;
            if (Math.Abs(pos.X) < .1f) pos.X = 0;
            if (Math.Abs(target - pos.Y) < .1f) pos.Y = target;
            if (pos != panel.s_BackingPlate.Position)
                foreach (var sprite in panel.Sprites) sprite.Position = pos;
            target += 63;
        }
    }

    private void Highlight(int index)
    {
        if (keyboardIndex == index) return;
        if (keyboardIndex >= 0) panels[keyboardIndex].s_BackingPlate2.Alpha = 0;
        keyboardIndex = index;
        if (index >= 0)
        {
            var plate = panels[index].s_BackingPlate2;
            plate.Transformations.Clear();
            plate.Colour = OpenTK.Graphics.Color4.White;
            plate.Alpha = 1;
        }
    }

    internal void Navigate(int step)
    {
        if (!Browsing || panels.Count == 0) return;
        int first = Math.Max(0, (int)Math.Ceiling(-songSelectOffset / 63));
        int index = Math.Clamp(keyboardIndex < 0 ? first : keyboardIndex + step, 0, panels.Count-1);
        Highlight(index);
        velocity = 0;
        float y = index * 63 + songSelectOffset;
        if (y < 0) songSelectOffset = -index * 63;
        if (y > 229) songSelectOffset = 229 - index * 63;
        songSelectOffset = offsetBound;
    }

    internal void Scroll(float delta)
    {
        if (!Browsing) return;
        Highlight(-1);
        velocity = 0;
        touchingBegun = true;
        songSelectOffset = Math.Clamp(songSelectOffset + delta * 63, offset_min, 0);
    }

    internal void GoBack() => onBackPressed(null, EventArgs.Empty);
    internal void StartSelected()
    {
        if (State == SelectState.DifficultySelect) onStartButtonPressed(null, EventArgs.Empty);
        else if (Browsing && panels.Count > 0)
        {
            lastDownTime = Helpers.Clock.ModeTime;
            showDifficultySelection(panels[keyboardIndex >= 0 ? keyboardIndex : Math.Clamp((int)Math.Round(-songSelectOffset / 63), 0, panels.Count - 1)]);
        }
    }
}
