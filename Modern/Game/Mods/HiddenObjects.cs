using Osuld;
using osum.Graphics.Sprites;

namespace osum.GameplayElements.HitObjects.Osu;

internal sealed partial class HitCircle
{
    internal void ApplyHidden(bool first)
    {
        SpriteApproachCircle.Bypass = !first;
        Hide(SpriteHitCircle1, StartTime);
        Hide(SpriteHitCircleText, StartTime);
    }

    internal static void Hide(pDrawable sprite, int hitTime, int? until = null)
    {
        int ar = DifficultyManager.PreEmpt;
        int start = hitTime - ar;
        int peak = start + (int)(ar * .4);
        int end = until ?? peak + (int)(ar * .3);
        sprite.Transformations.RemoveAll(t => t.Type == TransformationType.Fade);
        sprite.Transform(new TransformationF(TransformationType.Fade, 0, 1, start, peak));
        sprite.Transform(new TransformationF(TransformationType.Fade, 1, 0, peak, end));
    }
}

public partial class Slider
{
    private bool assistedTracking;
    internal void ApplyHidden(bool first)
    {
        HitCircleStart.ApplyHidden(first);
        HitCircle.Hide(spriteSliderBody, StartTime, EndTime);
        HitCircle.Hide(spriteCollectionStart[0], StartTime);
        HitCircle.Hide(spriteCollectionEnd[0], StartTime, EndTime);
    }

    private bool TrackAssist()
    {
        if (m_HitObjectManager == null) return false;
        var mods = m_HitObjectManager.Mods;
        if (mods.Has(PlayMods.AP))
            assistedTracking = Input.InputManager.IsPressed;
        else if (mods.Has(PlayMods.RX))
        {
            float radius = DifficultyManager.HitObjectRadiusSolidGamefieldHittable * (assistedTracking ? 2.4f : 1);
            assistedTracking = m_HitObjectManager.AimPoint is { } aim &&
                (aim.GamefieldPosition - TrackingPosition).LengthSquared <= radius * radius;
        }
        else return false;
        return true;
    }
}
