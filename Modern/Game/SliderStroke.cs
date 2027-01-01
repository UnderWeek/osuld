using System;
using OpenTK;
using osum.Helpers;
using OpenTK.Graphics;
using osum.Graphics.Sprites;

namespace osum.GameplayElements.HitObjects.Osu;

public partial class Slider
{
    // Keep the entire scoring path. Only the displayed interval changes.
    // The approach reveals the path from the head, and the final pass
    // removes the part behind the ball (from the opposite end on a return).
    private void UpdateStroke()
    {
        if (IsHit || ClockingNow <= snakingBegin) return;
        bool finalPass = DifficultyManager.IsStandard && progressCurrent >= RepeatCount - 1
            && HitCircleStart.hitValue > ScoreChange.Miss;
        if (!finalPass && lengthDrawn >= PathLength && sliderBodyTexture?.IsDisposed == false) return;
        if (sliderBodyTexture == null || sliderBodyTexture.IsDisposed) CreatePathTexture();
        if (sliderBodyTexture == null) return;

        int first = 0, last = drawableSegments.Count;
        Vector2 start = drawableSegments[0].p1;
        Vector2 end = drawableSegments[^1].p2;

        if (finalPass)
        {
            double at = normalizeProgress(progressCurrent);
            int segment = SegmentAt(at * PathLength);
            if ((RepeatCount & 1) != 0)
            {
                first = segment;
                start = trackingPosition;
                spriteCollectionStart[0].Bypass = true;
            }
            else
            {
                last = segment;
                end = trackingPosition;
                spriteCollectionEnd[0].Bypass = true;
            }
        }
        else if (ClockingNow < snakingEnd)
        {
            double fraction = (ClockingNow - snakingBegin) / (double)(snakingEnd - snakingBegin);
            last = SegmentAt(fraction * PathLength);
            end = positionAtProgress(fraction, last, out _);
        }

        lengthDrawn = ClockingNow >= snakingEnd ? PathLength
            : PathLength * (ClockingNow - snakingBegin) / (snakingEnd - snakingBegin);
        lastDrawnSegmentIndex = Math.Min(last, drawableSegments.Count - 1);
        SnakingEndPosition = end;
        foreach (pDrawable sprite in spriteCollectionEnd) sprite.Position = end;
        ((TrackSprite)spriteSliderBody).SetRange(first, start, last, end);
    }

    private int SegmentAt(double distance)
    {
        int i = cumulativeLengths.BinarySearch(distance);
        return Math.Min(i >= 0 ? i : ~i, cumulativeLengths.Count - 1);
    }

    // Only build the texture when a frame is actually drawn. Multiple input
    // or simulation steps between two frames should have no raster cost.
    private sealed class TrackSprite(Slider owner) : pSprite(null, FieldTypes.NativeScaled, OriginTypes.TopLeft,
        ClockTypes.Audio, Vector2.Zero, GameBase.IsSlowDevice ? .01f : SpriteManager.drawOrderBwd(owner.EndTime + 14),
        false, Color4.White)
    {
        private Vector2 from, to;
        private int first, last;
        private bool dirty;

        internal void SetRange(int firstSegment, Vector2 start, int endSegment, Vector2 end)
        {
            if (first == firstSegment && last == endSegment && from == start && to == end &&
                owner.sliderBodyTexture?.TextureGl?.Track != null) return;
            first = firstSegment;
            last = endSegment;
            from = start;
            to = end;
            dirty = true;
        }

        public override bool Draw()
        {
            if (dirty && owner.sliderBodyTexture?.TextureGl is { } target)
            {
                owner.m_HitObjectManager.sliderTrackRenderer.Draw(target, owner.drawableSegments, first, from,
                    last, to, owner.trackBounds, DifficultyManager.HitObjectRadiusGamefield, owner.ColourIndex);
                dirty = false;
            }
            return base.Draw();
        }
    }
}
