using System;
using OpenTK.Graphics;
using Osuld;
using osum.Graphics;
using osum.Graphics.Drawables;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.Input;

namespace osum.GameplayElements.HitObjects.Osu;

internal sealed partial class HitCircle
{
    private double targetDistance = double.PositiveInfinity;
    internal int TargetPoints { get; private set; }
    internal bool IsTarget { get; private set; }

    internal void MakeTarget()
    {
        IsTarget = true;
        SpriteHitCircleText.Bypass = true;
        var ring = new ApproachCircle(Position, .48f, false, .98f, Color4.White) { Clocking = ClockTypes.Audio };
        var dot = new pSprite(TextureManager.Load(OsuTexture.followpoint), FieldTypes.GamefieldSprites, OriginTypes.Centre,
            ClockTypes.Audio, Position, .98f, false, Color4.White) { ScaleScalar = 1.65f };
        foreach (var marker in new pDrawable[] { ring, dot })
        {
            marker.Transform(new TransformationF(TransformationType.Fade, 0, 1, StartTime - DifficultyManager.PreEmpt,
                StartTime - DifficultyManager.PreEmpt + DifficultyManager.FadeIn));
            marker.Transform(new TransformationF(TransformationType.Fade, 1, 0, StartTime, StartTime + 80));
            Sprites.Add(marker);
        }
    }

    internal void AimTarget(TrackingPoint point) =>
        targetDistance = (point.GamefieldPosition - Position).Length / DifficultyManager.HitObjectRadiusSolidGamefieldHittable;

    private ScoreChange JudgeTarget(int error)
    {
        TargetPoints = TargetPractice.Points(targetDistance, (double)error / DifficultyManager.HitWindow50);
        if (TargetPoints > 0) PlaySound();
        return TargetPoints switch
        {
            >= 225 => ScoreChange.Hit300,
            >= 150 => ScoreChange.Hit100,
            > 0 => ScoreChange.Hit50,
            _ => ScoreChange.Miss
        };
    }

    private void ShowTargetPoints()
    {
        int now = Clock.AudioTime;
        var points = new pSpriteText(TargetPoints.ToString(), "score", 0, FieldTypes.GamefieldSprites, OriginTypes.Centre,
            ClockTypes.Audio, Position, .99f, false, Color4.GreenYellow) { ScaleScalar = .56f };
        points.Transform(new TransformationF(TransformationType.Fade, 1, 0, now, now + 400));
        usableSpriteManager.Add(points);
    }
}
