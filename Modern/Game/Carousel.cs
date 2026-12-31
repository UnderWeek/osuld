using System;
using OpenTK;
using OpenTK.Graphics;
using osum.Audio;
using osum.GameModes.Play;
using osum.GameplayElements;
using osum.Graphics.Sprites;
using osum.Helpers;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    // A standard chart has one playable stream. Keep its score independent of
    // which of the three original carousel positions currently represents it.
    private Difficulty DisplayMode
    {
        get
        {
            var song = SelectedTrack;
            if (song?.IsStandard != true) return Player.Difficulty;
            if (song.Count >= 3 && song.Index == 0) return Difficulty.Easy;
            if (song.Count >= 2 && song.Index == song.Count - 1) return Difficulty.Expert;
            return Difficulty.Normal;
        }
    }

    private float dragDistance;
    private int descriptionGeneration;

    private void DragCarousel(float dx)
    {
        dragDistance += dx / GameBase.InputToFixedWidthAlign;
        if (Math.Abs(dragDistance) < 8) return;
        float offset = Math.Clamp(difficultySelectOffset + dragDistance, -mode_button_width, mode_button_width);
        MoveCarousel(offset, 0);
    }

    private void MoveCarousel(float offset, int time)
    {
        var pos = new Vector2(offset, 0);
        s_ModeButtonEasy.MoveTo(pos, time, EasingTypes.In);
        s_ModeButtonStream.MoveTo(pos, time, EasingTypes.In);
        s_ModeButtonExpert.MoveTo(pos, time, EasingTypes.In);
    }

    private void UpdateCarousel()
    {
        if (State != SelectState.DifficultySelect) return;
        if (!Input.InputManager.IsPressed && dragDistance != 0)
        {
            float dx = dragDistance;
            dragDistance = 0;
            if (Math.Abs(dx) >= 55) ChangeVariant(dx < 0 ? 1 : -1);
            MoveCarousel(difficultySelectOffset, 200);
        }
        ScaleButton(s_ModeButtonEasy);
        ScaleButton(s_ModeButtonStream);
        ScaleButton(s_ModeButtonExpert);
    }

    private static void ScaleButton(pSprite button)
    {
        float distance = Math.Abs(button.Offset.X + button.Position.X);
        button.ScaleScalar = MathF.Sqrt(Math.Max(0, 1 - .002f * distance));
    }

    internal void ChangeVariant(int step)
    {
        if (State == SelectState.LoadingPreview && !startAfterPreview)
        {
            previewSteps.Add(step);
            return;
        }
        if (State != SelectState.DifficultySelect || step == 0) return;
        var song = SelectedTrack;
        if (song?.IsStandard != true)
        {
            if (step < 0) onSelectPreviousMode(null, EventArgs.Empty);
            else onSelectNextMode(null, EventArgs.Empty);
            return;
        }

        int target = song.Index + Math.Sign(step);
        if (target < 0 || target >= song.Count) return;
        var previousMode = DisplayMode;
        song.Choose(target);
        SelectedPanel.Beatmap = Player.Beatmap = song.Current;
        if (SelectedPanel.s_Thumbnail is Osuld.Cover cover) cover.Select(song.Current);
        AudioEngine.PlaySample(OsuSamples.ButtonTap);
        if (previousMode == DisplayMode)
        {
            // Multiple middle difficulties share the stream position.
            s_ModeButtonStream.AdditiveFlash(220, .5f);
        }
        bmi = null;
        updateModeSelectionArrows(true);
    }

    private void ApplyChart(ref bool previous, ref bool next, ref string text)
    {
        var song = SelectedTrack;
        if (song?.IsStandard == true)
        {
            var entry = song.Current.Entry;
            previous = song.Index > 0;
            next = song.Index < song.Count - 1;
            var name = entry.Version;
            if (name.Length > 28) name = name[..(char.IsHighSurrogate(name[26]) ? 26 : 27)] + "…";
            text = $"{name}   /   AR {entry.ApproachRate:0.##}";
            s_ModeButtonEasy.Colour = previous || DisplayMode == Difficulty.Easy ? Color4.White : Color4.DarkGray;
            s_ModeButtonExpert.Colour = next || DisplayMode == Difficulty.Expert ? Color4.White : Color4.DarkGray;
        }
        else
        {
            s_ModeButtonEasy.Colour = Color4.White;
            s_ModeButtonExpert.Colour = mapRequiresUnlock ? Color4.Gray : Color4.White;
        }
        dragDistance = 0;
        MoveCarousel(difficultySelectOffset, 200);
    }
}
