using System;
using System.Drawing;
using OpenTK;
using Osuld;
using osum.GameplayElements.HitObjects;
using osum.GameplayElements.HitObjects.Osu;
using osum.Helpers;
using osum.Input;
using static Osuld.PlayMods;

namespace osum.GameplayElements;

public partial class HitObjectManager
{
    // Hover never joins the global list of pressed contacts. This avoids
    // ghost taps, and allows a tablet to aim with the tip lifted.
    private TrackingPoint hover;
    private bool inWindow;
    private int aimIndex;
    internal TrackingPoint AimPoint => inWindow ? hover : InputManager.PrimaryTrackingPoint;

    internal void SetAim(PointF? point)
    {
        inWindow = point.HasValue;
        if (point is not { } p) return;
        if (hover == null) hover = new TrackingPoint(p);
        else hover.Location = p;
    }

    private bool RelaxPress(HitObject note, int now)
        => Mods.Has(RX) && now >= note.StartTime && AimPoint is { } aim && note.HitTestInitial(aim);

    private bool CanTap(HitObject note, TrackingPoint point)
    {
        if (Mods.Has(RX)) return false;
        if (!Mods.Has(AP)) return note.HitTestInitial(point);
        // Autopilot only removes the spatial requirement. A mistimed
        // press or a key released during a slider still loses points.
        return note is not Spinner && !note.IsHit && (note is not Slider slider || !slider.HitCircleStart.IsHit)
            && Math.Abs(Clock.AudioTimeInputAdjust - note.StartTime) < DifficultyManager.HitWindow50;
    }

    internal Vector2 CursorAt(int now)
    {
        var centre = new Vector2(256, 192);
        if (!Mods.Has(AP) && !GameModes.Play.Player.Autoplay)
            return AimPoint?.GamefieldPosition ?? centre;
        var notes = ActiveStreamObjects;
        if (notes == null || notes.Count == 0) return centre;
        while (aimIndex + 1 < notes.Count && now > notes[aimIndex].EndTime) aimIndex++;
        var next = notes[aimIndex];
        if (now >= next.StartTime)
        {
            if (next is Spinner)
            {
                float angle = (now - next.StartTime) * -.05f;
                return centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 65;
            }
            return next.TrackingPosition;
        }

        var last = aimIndex == 0 ? null : notes[aimIndex - 1];
        int start = Math.Max(last?.EndTime ?? int.MinValue, next.StartTime - 300);
        float t = Math.Clamp((float)(now - start) / Math.Max(1, next.StartTime - start), 0, 1);
        t = t * t * (3 - 2 * t);
        return Vector2.Lerp(last?.EndPosition ?? centre, next.Position, t);
    }
}
