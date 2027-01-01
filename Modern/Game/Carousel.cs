using System;
using OpenTK;
using OpenTK.Graphics;
using Osuld;
using osum.Audio;
using osum.GameModes.Play;
using osum.Graphics.Sprites;
using osum.Helpers;

namespace osum.GameModes.SongSelect;

public partial class SongSelectMode
{
    private DifficultyCircles circles;
    private float dragDistance, wheel;
    private int descriptionGeneration, lastWheel;

    internal int VisibleCircles => State == SelectState.DifficultySelect ? circles?.VisibleCount ?? 0 : 0;
    internal int FirstCircle => circles?.First ?? 0;

    private void DragCarousel(float dx)
    {
        dragDistance += dx / GameBase.InputToFixedWidthAlign;
        if (Math.Abs(dragDistance) < 8 || SelectedTrack?.IsStandard == true) return;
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
            if (SelectedTrack?.IsStandard == true)
            {
                if (Math.Abs(dx) >= circles.Pitch * .55f)
                    ChooseChart(Math.Clamp(SelectedTrack.Index - (int)Math.Round(dx / circles.Pitch), 0, SelectedTrack.Count - 1));
            }
            else
            {
                if (Math.Abs(dx) >= 55) ChangeVariant(dx < 0 ? 1 : -1);
                MoveCarousel(difficultySelectOffset, 200);
            }
        }
        if (SelectedTrack?.IsStandard == true) return;
        ScaleButton(s_ModeButtonEasy);
        ScaleButton(s_ModeButtonStream);
        ScaleButton(s_ModeButtonExpert);
    }

    private static void ScaleButton(pSprite button)
    {
        float distance = Math.Abs(button.Offset.X + button.Position.X);
        button.ScaleScalar = MathF.Sqrt(Math.Max(0, 1 - .002f * distance));
    }

    internal void HoverChart(float x, float y)
    {
        if (ModsOpen) { modPage.PointAt(x, y); return; }
        if (modButton != null)
        {
            float left = x / GameBase.BaseToNativeRatioAligned;
            float bottom = GameBase.BaseSize.Y - y / GameBase.BaseToNativeRatioAligned;
            modButton.Pointed = State == SelectState.DifficultySelect && left > 77 &&
                left < GameBase.BaseSize.X - ModRibbon.RankingEdge && bottom is >= 0 and <= 48;
        }
        if (State == SelectState.DifficultySelect)
            circles?.Hover(new Vector2(x, y) / GameBase.BaseToNativeRatio);
    }

    private void ScrollVariants(float delta)
    {
        if (Clock.Time - lastWheel > 180 || Math.Sign(wheel) != Math.Sign(delta)) wheel = 0;
        lastWheel = Clock.Time;
        wheel += delta;
        if (Math.Abs(wheel) < .75f) return;
        ChangeVariant(-Math.Sign(wheel));
        wheel = 0;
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

        ChooseChart(song.Index + Math.Sign(step));
    }

    private void ActivateCircle(int index)
    {
        if (State != SelectState.DifficultySelect || Math.Abs(dragDistance) > 16) return;
        if (index == SelectedTrack?.Index) StartSelected();
        else ChooseChart(index);
    }

    private void ChooseChart(int target)
    {
        var song = SelectedTrack;
        if (song?.IsStandard != true || target < 0 || target >= song.Count || target == song.Index) return;
        song.Choose(target);
        SelectedPanel.Beatmap = Player.Beatmap = song.Current;
        if (SelectedPanel.s_Thumbnail is Cover cover) cover.Select(song.Current);
        AudioEngine.PlaySample(OsuSamples.ButtonTap);
        bmi = null;
        updateModeSelectionArrows(true);
    }

    private void ApplyChart(ref bool previous, ref bool next)
    {
        var song = SelectedTrack;
        bool standard = song?.IsStandard == true;
        s_ModeButtonEasy.Bypass = s_ModeButtonStream.Bypass = s_ModeButtonExpert.Bypass =
            s_ModeDescriptionText.Bypass = standard;
        circles.Bind(standard ? song : null);
        dragDistance = wheel = 0;
        if (standard)
        {
            BindMods();
            previous = song.Index > 0;
            next = song.Index < song.Count - 1;
        }
        else
        {
            RefreshModButton();
            s_ModeButtonEasy.Colour = Color4.White;
            s_ModeButtonExpert.Colour = mapRequiresUnlock ? Color4.Gray : Color4.White;
            MoveCarousel(difficultySelectOffset, 200);
        }
    }
}
