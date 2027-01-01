using System;
using OpenTK;
using OpenTK.Graphics;
using osum.Audio;
using osum.GameModes.Play;
using osum.Graphics;
using osum.Graphics.Drawables;
using osum.Graphics.Sprites;
using osum.Helpers;
using osum.Input;

namespace osum.GameplayElements.HitObjects.Osu
{
    internal class Spinner : HitObjectSpannable
    {
        /// <summary>
        /// Used for the flicker effects on the score metre.
        /// </summary>
        private static readonly Random randomizer = new Random();

        internal readonly ApproachCircle ApproachCircle;
        internal readonly pSprite SpriteBackground;
        internal readonly pSprite SpriteClear;
        private readonly pRectangle spriteScoreMetreBackground;
        private readonly pRectangle spriteScoreMetreForeground;
        internal readonly pSprite SpriteSpin;
        internal pSpriteText spriteBonus;
        protected pSprite spriteCircle;

        /// <summary>
        /// Have we cleared the spinner?
        /// </summary>
        internal bool Cleared;

        /// <summary>
        /// Number of rotations currently spun.
        /// </summary>
        internal double currentRotationCount;

        /// <summary>
        /// Number of scored rotations (last scoring update).
        /// </summary>
        private double lastRotationCount;

        /// <summary>
        /// Number of rotations are required for a "clear".
        /// </summary>
        internal int rotationRequirement;

        /// <summary>
        /// Weighted RPM value (used for display).
        /// </summary>
        private double Rpm;

        /// <summary>
        /// Has the spinner started spinning? (used for hiding SPIN! graphic).
        /// </summary>
        private bool StartedSpinning;

        /// <summary>
        /// Velocity the spinner is visually spinning at.
        /// </summary>
        internal double velocityCurrent;

        /// <summary>
        /// Velocity the cursor is "spinning" at.
        /// </summary>
        internal double velocityFromInputPerMillisecond;

        /// <summary>
        /// Usually scoring is done at every 180 degrees. This will make it happen n times more often.
        /// </summary>
        public const int sensitivity_modifier = 16;

        public static Vector2 SpinnerCentreFromBottom = new Vector2(0, 210);
        public static Vector2 SpinnerCentre;

        internal Spinner(HitObjectManager hitObjectManager, int startTime, int endTime, HitObjectSoundType soundType)
            : base(hitObjectManager, Vector2.Zero, startTime, soundType, true, 0)
        {
#if MODERN
            // The on-screen centre also depends on the current viewport and ruleset.
            if (GameBase.SpriteResolution > 0 && GameBase.BaseSize.Y > 0)
#else
            if (SpinnerCentre == Vector2.Zero)
#endif
                SpinnerCentre = GameBase.StandardToGamefield(new Vector2(GameBase.BaseSizeFixedWidth.X / 2, GameBase.BaseSizeFixedWidth.Y - (GameBase.BaseSizeFixedWidth.Y / GameBase.BaseSize.Y) * SpinnerCentreFromBottom.Y));

            Position = SpinnerCentre;
            EndTime = endTime;
            Type = HitObjectType.Spinner;
            Colour = Color4.Gray;

            Color4 white = Color4.White;

            //Check for a jpg background for beatmap-based skins (used to reduce filesize), then fallback to png.
            SpriteBackground =
                new pSprite(TextureManager.Load(OsuTexture.spinner_background),
                    FieldTypes.StandardSnapBottomCentre, OriginTypes.BottomCentre, ClockTypes.Audio,
                    new Vector2(0, 0), SpriteManager.drawOrderFwdLowPrio(2), false, white);
            Sprites.Add(SpriteBackground);

            spriteCircle =
                new pSprite(TextureManager.Load(OsuTexture.spinner_circle),
                    FieldTypes.StandardSnapBottomCentre, OriginTypes.Centre, ClockTypes.Audio,
                    SpinnerCentreFromBottom, SpriteManager.drawOrderFwdLowPrio(3), false, white) { ExactCoordinates = false };
            Sprites.Add(spriteCircle);

            //todo: possible optimisation by changing the draw method for filling of spinner metres.
            spriteScoreMetreBackground =
                new pRectangle(Vector2.Zero, new Vector2(GameBase.BaseSizeFixedWidth.X, GameBase.BaseSize.Y), false, SpriteManager.drawOrderFwdLowPrio(0), new Color4(20, 20, 20, 255))
                {
                    Clocking = ClockTypes.Audio,
                    Field = FieldTypes.StandardSnapBottomCentre,
                    Origin = OriginTypes.BottomCentre
                };

            Sprites.Add(spriteScoreMetreBackground);

            spriteScoreMetreForeground =
                new pRectangle(Vector2.Zero, new Vector2(GameBase.BaseSizeFixedWidth.X, 0), false, SpriteManager.drawOrderFwdLowPrio(1), Color4.OrangeRed)
                {
                    Clocking = ClockTypes.Audio,
                    Field = FieldTypes.StandardSnapBottomCentre,
                    Origin = OriginTypes.BottomCentre
                };

            Sprites.Add(spriteScoreMetreForeground);

            ApproachCircle = new ApproachCircle(SpinnerCentreFromBottom, 1, false, SpriteManager.drawOrderFwdLowPrio(5), new Color4(77 / 255f, 139 / 255f, 217 / 255f, 1));
            ApproachCircle.Width = 8;
            ApproachCircle.Clocking = ClockTypes.Audio;
            ApproachCircle.Field = FieldTypes.StandardSnapBottomCentre;
            Sprites.Add(ApproachCircle);

            spriteBonus = new pSpriteText("", "score", -5, // SkinManager.Current.FontScore, SkinManager.Current.FontScoreOverlap,
                FieldTypes.StandardSnapBottomCentre, OriginTypes.Centre, ClockTypes.Audio,
                SpinnerCentreFromBottom - new Vector2(0, 80), SpriteManager.drawOrderFwdLowPrio(6), false, white);
            spriteBonus.Additive = true;
            Sprites.Add(spriteBonus);

            foreach (pDrawable p in Sprites)
            {
                p.Transformations.Clear();
                p.Transform(new TransformationF(TransformationType.Fade, 0, 1, StartTime - DifficultyManager.FadeIn, StartTime));
                p.Transform(new TransformationF(TransformationType.Fade, 1, 0, EndTime, EndTime + (spriteScoreMetreForeground == p ? DifficultyManager.FadeOut / 4 : DifficultyManager.FadeOut / 2)));
            }

            SpriteSpin =
                new pSprite(TextureManager.Load(OsuTexture.spinner_spin),
                    FieldTypes.StandardSnapBottomCentre, OriginTypes.Centre, ClockTypes.Audio,
                    SpinnerCentreFromBottom, SpriteManager.drawOrderFwdLowPrio(5), false, white);
            SpriteSpin.Transform(new TransformationF(TransformationType.Fade, 0, 1, StartTime - DifficultyManager.FadeIn / 2, StartTime));
            SpriteSpin.Transform(new TransformationF(TransformationType.Fade, 1, 0, EndTime - Math.Min(400, endTime - startTime), EndTime));
            Sprites.Add(SpriteSpin);

            ApproachCircle.Transform(new TransformationF(TransformationType.Scale, GameBase.BaseSizeFixedWidth.Y * 0.47f, 0.1f, StartTime, EndTime));

            SpriteClear =
                new pSprite(TextureManager.Load(OsuTexture.spinner_clear),
                    FieldTypes.StandardSnapBottomCentre, OriginTypes.Centre, ClockTypes.Audio,
                    SpinnerCentreFromBottom + new Vector2(0, 80), SpriteManager.drawOrderFwdLowPrio(6), false, white);
            SpriteClear.Transform(new TransformationF(TransformationType.Fade, 0, 0, startTime, endTime));
            Sprites.Add(SpriteClear);

            currentRotationCount = 0;
            rotationRequirement = Math.Max(1, (int)((float)(EndTime - StartTime) / 1000 * DifficultyManager.SpinnerRotationRatio) * sensitivity_modifier);
        }

        internal override int ComboNumber
        {
            get => 1;
            set { }
        }

        public override bool IncrementCombo => false;

        public override bool IsVisible
        {
            get
            {
                int now = ClockingNow;
                return now >= StartTime - DifficultyManager.FadeIn && now <= EndTime + DifficultyManager.FadeOut / 2;
            }
        }

        internal override void Shake()
        {
        }

        internal override int HittableEndTime => EndTime;

        private TrackingPoint cursorTrackingPoint;
        private Vector2 cursorTrackingPosition;

        private int lastScoreCheckTime = int.MinValue;
        private int previousMotionTime, scoreTick;
        private double previousRotation, latestRotation;
#if MODERN
        private Osuld.PlayMods SpinMods => m_HitObjectManager?.Mods ?? Osuld.PlayMods.None;
        private bool AutomaticSpin => Player.Autoplay || (SpinMods & Osuld.PlayMods.SO) != 0;
        private bool RelaxSpin => (SpinMods & Osuld.PlayMods.RX) != 0;
        private bool PilotSpin => (SpinMods & Osuld.PlayMods.AP) != 0;
        private double autoplayVelocity => (SpinMods & Osuld.ModRules.Watch) != 0 ? -.05 : .03;
        private TrackingPoint SpinPointer => RelaxSpin ? m_HitObjectManager.AimPoint : InputManager.PrimaryTrackingPoint;
#else
        private const double autoplayVelocity = 0.03;
        private static bool AutomaticSpin => Player.Autoplay;
        private const bool RelaxSpin = false, PilotSpin = false;
        private TrackingPoint SpinPointer => InputManager.PrimaryTrackingPoint;
#endif

        internal override ScoreChange CheckScoring()
        {
            if (IsHit) return ScoreChange.Ignore;
            int now = ClockingNow;
            if (now > lastScoreCheckTime)
            {
                // Integrate pointer motion once per audio timestamp, even if a
                // long frame has several pending score events to dispatch.
                int elapsed = lastScoreCheckTime == int.MinValue ? 0 : now - lastScoreCheckTime;
                previousMotionTime = Math.Max(StartTime, lastScoreCheckTime);
                previousRotation = latestRotation;
                lastScoreCheckTime = now;
                if (elapsed > 0 && now < EndTime) UpdateRotation(now, elapsed);
                latestRotation = currentRotationCount;
            }

            // The original bonus is awarded per 60 Hz tick. Sample that
            // timeline independently of how often the screen is rendered.
            int through = Math.Min(now, EndTime - 1) - StartTime;
            int due = (int)((through * 60L + 30) / 1000);
            while (scoreTick < due)
            {
                int sample = StartTime + (int)((++scoreTick * 1000L + 30) / 60);
                int span = Math.Min(now, EndTime) - previousMotionTime;
                if (span <= 0) continue;
                double amount = (double)(sample - previousMotionTime) / span;
                double rotation = previousRotation + (latestRotation - previousRotation) * amount;
                var score = ScoreRotation(rotation, now);
                if (score != ScoreChange.Ignore) return score;
            }

            hpMultiplier = 1;
            return base.CheckScoring();
        }

        private void UpdateRotation(int now, int elapsed)
        {
            if (!AutomaticSpin)
            {
                velocityFromInputPerMillisecond = 0;

                if (SpinPointer != cursorTrackingPoint)
                {
                    cursorTrackingPoint = SpinPointer;
                    if (cursorTrackingPoint != null) cursorTrackingPosition = cursorTrackingPoint.BasePosition;
                    return;
                }

                if (cursorTrackingPoint == null || (!RelaxSpin && !InputManager.IsPressed))
                {
                    velocityFromInputPerMillisecond = 0;
                }
                else
                {
                    Vector2 centre = spriteCircle.FieldPosition / GameBase.BaseToNativeRatio;

                    Vector2 oldPos = cursorTrackingPosition - centre;

                    //Update to the new mouse position.
                    cursorTrackingPosition = cursorTrackingPoint.BasePosition;

                    Vector2 newPos = cursorTrackingPosition - centre;

                    double oldAngle = Math.Atan2(oldPos.Y, oldPos.X);
                    double newAngle = Math.Atan2(newPos.Y, newPos.X);

                    double angleDiff = newAngle - oldAngle;

                    if (angleDiff < -MathHelper.Pi)
                        angleDiff = (2 * MathHelper.Pi) + angleDiff;
                    else if (angleDiff > MathHelper.Pi)
                        angleDiff -= 2 * MathHelper.Pi;

                    velocityFromInputPerMillisecond = PilotSpin ? -.05 : angleDiff / elapsed * (RelaxSpin ? 2 : 1);
                }
            }

            if (IsActive)
            {
                if (AutomaticSpin)
                    velocityCurrent = autoplayVelocity;
                else
                {
                    // Same response at 60 Hz without overshooting on slow frames.
                    double blend = 1 - Math.Pow(0.5, elapsed / Clock.ELAPSED_AT_SIXTY_FRAMES);
                    velocityCurrent += (velocityFromInputPerMillisecond - velocityCurrent) * blend;
                }

                if (Math.Abs(velocityCurrent) > 0.0001f)
                {
                    if (sourceSpinning == null || !sourceSpinning.Playing)
                        StartSound();
                }
                else
                    StopSound(false);

                //hard rate limit
                velocityCurrent = Math.Max(-0.05, Math.Min(velocityCurrent, 0.05));

                if (!AutomaticSpin)
                {
                    double delta = velocityCurrent * Math.Min(elapsed, now - StartTime);
                    spriteCircle.Rotation += (float)delta;
                    currentRotationCount += Math.Abs(delta) * sensitivity_modifier / (MathHelper.Pi * 2);
                }
            }

            if (currentRotationCount >= rotationRequirement && !Cleared)
            {
                Cleared = true;

                if (SpriteSpin != null)
                {
                    SpriteSpin.FadeOut(100);

                    SpriteClear.Transformations.Clear();
                    SpriteClear.Transform(new TransformationF(TransformationType.Fade, 0, 1, now, Math.Min(EndTime, now + 400), EasingTypes.In));
                    SpriteClear.Transform(new TransformationF(TransformationType.Scale, 2, 0.8f, now, Math.Min(EndTime, now + 240), EasingTypes.In));
                    SpriteClear.Transform(new TransformationF(TransformationType.Scale, 0.8f, 1, Math.Min(EndTime, now + 240), Math.Min(EndTime, now + 400)));
                    SpriteClear.Transform(new TransformationF(TransformationType.Fade, 1, 0, EndTime - 50, EndTime));
                }
            }
        }

        private ScoreChange ScoreRotation(double rotation, int now)
        {
            ScoreChange score = ScoreChange.Ignore;
            if (rotation != lastRotationCount)
            {
                hpMultiplier = Math.Max(1, (int)(rotation - lastRotationCount));

                if (rotation > rotationRequirement + 3 * sensitivity_modifier)
                {
                    score = ScoreChange.SpinnerBonus;

                    spriteBonus.ShowInt((int)BonusScore);

                    if (rotation - lastSamplePlayedRotationCount > sensitivity_modifier)
                    {
                        hpMultiplier = 50;
                        AudioEngine.PlaySample(OsuSamples.SpinnerBonus, SampleSet.SampleSet, SampleSet.Volume);

                        spriteBonus.Transformations.Clear();
                        spriteBonus.Transform(new TransformationF(TransformationType.Scale, 2F, 1.28f, now, now + 600, EasingTypes.In));
                        spriteBonus.Transform(new TransformationF(TransformationType.Fade, 1, 0, now, now + 600, EasingTypes.Out));
                        //Ensure we don't recycle this too early.
                        spriteBonus.Transform(new TransformationF(TransformationType.Fade, 0, 0, EndTime + 800, EndTime + 800));

                        lastSamplePlayedRotationCount += sensitivity_modifier;
                    }
                    else
                    {
                        hpMultiplier *= 10;
                    }

                    BonusScore += hpMultiplier;
                }
                else if (rotation - lastScoredRotationCount > sensitivity_modifier / 4f)
                {
                    score = ScoreChange.SpinnerSpinPoints;
                    lastScoredRotationCount += sensitivity_modifier / 4f;
                    lastSamplePlayedRotationCount = rotation;
                }
            }

            lastRotationCount = rotation;

            return score;
        }

        internal float BonusScore;
        private float hpMultiplier = 1;
        public override float HpMultiplier => hpMultiplier;

        private double lastSamplePlayedRotationCount;
        private double lastScoredRotationCount;

        public override void Update()
        {
            base.Update();

            int now = ClockingNow;

            if (IsHit || now < StartTime)
                return;

            // Integrate exactly the part of the song covered by this
            // spinner, including a frame that skips it completely.
            if (AutomaticSpin)
            {
                double angle = (Math.Min(now, EndTime) - StartTime) * autoplayVelocity;
                spriteCircle.Rotation = (float)angle;
                currentRotationCount = Math.Abs(angle) * sensitivity_modifier / (MathHelper.Pi * 2);
                if (now >= EndTime)
                {
                    Cleared = currentRotationCount >= rotationRequirement;
                    hpMultiplier = 1;
                }
            }

            if (sourceSpinning != null)
                sourceSpinning.Pitch = 0.5f + 0.5f * (float)(currentRotationCount / rotationRequirement);

            double blend = Clock.BlendAt60(0.1);
            Rpm += (Math.Abs(velocityCurrent) * 60000 / (MathHelper.Pi * 2) - Rpm) * blend;

            SetScoreMeter((int)(currentRotationCount / rotationRequirement * 100));

            //Hide the "SPIN!" sprite once we have started spinning.
            if (currentRotationCount > 0 && !StartedSpinning)
            {
                if (SpriteSpin != null)
                {
                    if (now > StartTime + 500)
                    {
                        SpriteSpin.FadeOut(300);
                        StartedSpinning = true;
                    }
                }
            }
        }

        private Source sourceSpinning;

        private void StartSound()
        {
            if (AudioEngine.Effect != null)
            {
                if (sourceSpinning == null || sourceSpinning.BufferId == 0)
                    sourceSpinning = AudioEngine.Effect.LoadBuffer(AudioEngine.LoadSample(OsuSamples.SpinnerSpin), 1, true, true);
                sourceSpinning?.Play();
            }
        }

        internal override void StopSound(bool done = true)
        {
            if (sourceSpinning != null && sourceSpinning.Reserved)
            {
                sourceSpinning.Stop();
                if (done)
                {
                    sourceSpinning.Reserved = false;
                    sourceSpinning = null;
                }
            }
        }

        private void SetScoreMeter(int percent)
        {
            percent = Math.Min(99, percent);

            int randomAmount = percent % 9;
            int barCount = percent / 9;


            if (randomizer.NextDouble() < (float)randomAmount / 9) // || SkinManager.Current.SpinnerNoBlink)
                barCount++;

            spriteScoreMetreForeground.Scale.Y = 38.73f * barCount;
        }

        internal override bool HitTestInitial(TrackingPoint tracking)
        {
            return false;
        }

        protected override ScoreChange HitActionInitial()
        {
            if (ClockingNow < EndTime)
                return ScoreChange.Ignore;

            if (Cleared)
                //a quick hack to reduce fill during fade out. we have cleared so most of the bar is going to be orange already.
                spriteScoreMetreBackground.Bypass = true;

            StopSound();

            ScoreChange val = ScoreChange.Miss;
            if (AutomaticSpin || currentRotationCount > rotationRequirement + 1)
                val = ScoreChange.Hit300;
            else if (currentRotationCount > rotationRequirement)
                val = ScoreChange.Hit100;
            else if (currentRotationCount > rotationRequirement - 1)
                val = ScoreChange.Hit50;

            if (val > ScoreChange.Miss)
                PlaySound();
            return val;
        }
    }
}