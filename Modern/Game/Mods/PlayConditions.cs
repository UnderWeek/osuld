using System;
using OpenTK;
using OpenTK.Graphics;
using Osuld;
using osum.Audio;
using osum.GameModes.Play.Components;
using osum.GameModes.Results;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects;
using osum.GameplayElements.HitObjects.Osu;
using osum.Graphics;
using osum.Graphics.Sprites;
using osum.Helpers;
using static Osuld.PlayMods;

namespace osum.GameModes.Play;

public partial class Player
{
    internal int ExtraLives { get; private set; }
    internal bool Recovering => recovery > 0;
    internal bool Watching => Mods.Has(ModRules.Watch);
    internal bool Cinema => Mods.Has(CM);
    internal bool Assisted => Mods.Has(ModRules.Assisted);
    internal bool AssistHud { get; set; }
    private double recovery;
    private pText lifeLabel;
    private bool failPending, retryPending, targetMissed;
    private int beatIndex, lastBeat = int.MinValue;
    private ControlPoint pulse;
    private Flashlight flashlight;
    private pSprite pilot, pilotRing;

    private void InitConditions()
    {
        if (Mods.Has(TP)) scoreDisplay.s_Accuracy.Bypass = true;
        if (Mods.Has(FL) && !Cinema) flashlight = new Flashlight();
        if (Mods.Has(AP))
        {
            pilot = Pointer(OsuTexture.finger_inner, Color4.Yellow, .97f);
            pilotRing = Pointer(OsuTexture.finger_outer, Color4.White, .96f);
            pSprite Pointer(OsuTexture texture, Color4 colour, float depth)
            {
                var sprite = new pSprite(TextureManager.Load(texture), FieldTypes.GamefieldSprites, OriginTypes.Centre,
                    ClockTypes.Game, new Vector2(256, 192), depth, true, colour) { ScaleScalar = .6f, ExactCoordinates = false };
                topMostSpriteManager.Add(sprite);
                return sprite;
            }
        }
        if (Mods.Has(EZ) && !Mods.Has(NF) && !Assisted && !Autoplay)
        {
            ExtraLives = 2;
            lifeLabel = new pText("", 24, Vector2.Zero, .97f, true, Color4.GreenYellow)
            {
                Field = FieldTypes.StandardSnapCentre, Origin = OriginTypes.Centre, Alpha = 0, TextShadow = true
            };
            topMostSpriteManager.Add(lifeLabel);
        }
        if (Cinema)
        {
            mapBackgroundImage.Transformations.Clear();
            mapBackgroundImage.Bypass = false;
            mapBackgroundImage.Alpha = 1;
            mapBackgroundImage.Colour = Color4.White;
            mapBackgroundImage.Additive = false;
            playfieldBackground.Bypass = true;
            _ = LoadScene();
        }
    }

    private void UpdateAimEffects()
    {
        if (pilot != null)
        {
            pilot.Position = pilotRing.Position = HitObjectManager.CursorAt(Clock.AudioTime);
            pilot.Bypass = pilotRing.Bypass = IsPaused;
        }
        flashlight?.Update(comboCounter?.currentCombo ?? 0,
            HitObjectManager.ActiveObject is Slider { IsTracking: true }, Clock.ElapsedMilliseconds);
    }

    private void CheckCondition(ScoreChange change, HitObject note)
    {
        if (Autoplay || Failed || Completed) return;
        var hit = change & ~ScoreChange.ComboAddition;
        bool miss = hit is ScoreChange.Miss or ScoreChange.MissMinor;
        if (Mods.Has(PF) && (miss || hit is ScoreChange.Hit50 or ScoreChange.Hit100 ||
            hit == ScoreChange.SliderEnd && note is Slider slider && slider.HitCircleStart.hitValue != ScoreChange.Hit300))
            retryPending = true;
        if (Mods.Has(SD) && miss) failPending = true;
        if (Mods.Has(TP) && miss) targetMissed = true;
    }

    private void BeginFailure()
    {
        if (Completed) return;
        Completed = true;
        showFailScreen();
        if (menu == null) return;
        menu.Failed = true;
        GameBase.Scheduler.Add(delegate
        {
            if (Director.CurrentMode != this) return;
            Results.Results.RankableScore = CurrentScore;
            menu.ShowFailMenu();
        }, 1500);
    }

    // Do not change modes from the middle of a hit object's scoring loop.
    // In particular a miss on the last object must win over normal completion.
    private bool FinishModFrame()
    {
        if (Completed || Failed) return false;
        if (retryPending || failPending || targetMissed)
        {
            if (Director.IsTransitioning) return true;
            if (retryPending)
            {
                Completed = true;
                HitObjectManager.StopAllSounds();
                Director.ChangeMode(OsuMode.Play);
            }
            else if (targetMissed)
            {
                Completed = true;
                Results.Results.RankableScore = CurrentScore;
                Director.ChangeMode(OsuMode.Results, new ResultTransition());
            }
            else BeginFailure();
            return true;
        }
        if (ExtraLives > 0 && !Recovering && healthBar?.CurrentHp == 0 && !HitObjectManager.AllNotesHit)
        {
            ExtraLives--;
            recovery = 1000;
            beatmapClock?.Pause();
            HitObjectManager.StopAllSounds();
            lifeLabel.Text = SongLibrary.T($"Easy   •   Extra lives {ExtraLives}", $"Лёгкий   •   Доп. жизни {ExtraLives}");
            lifeLabel.Alpha = 1;
            AudioEngine.PlaySample(OsuSamples.count1);
        }
        return Recovering;
    }

    private void UpdateConditions()
    {
        if (Completed || Failed || IsPaused) return;
        if (Cinema) scene?.Update(Clock.AudioTime);
        if (Recovering)
        {
            recovery = Math.Max(0, recovery - Clock.ElapsedMilliseconds);
            healthBar.SetCurrentHp(HealthBar.HP_BAR_MAXIMUM * .8 * (1 - recovery / 1000));
            if (!Recovering)
            {
                lifeLabel.FadeOut(180);
                AudioEngine.PlaySample(OsuSamples.countgo);
                beatmapClock?.Play();
            }
        }
        else if (Mods.Has(NC | TP)) PlayBeat();
    }

    private void PlayBeat()
    {
        int now = Clock.AudioTime;
        var timing = Beatmap.ControlPoints;
        while (beatIndex < timing.Count && timing[beatIndex].offset <= now)
        {
            var point = timing[beatIndex++];
            if (!point.TimingChange) continue;
            pulse = point;
            lastBeat = int.MinValue;
        }
        if (pulse == null || now < 0 || now > lastObjectTime) return;
        int beat = (int)Math.Floor((now - pulse.offset) / pulse.beatLength);
        if (beat == lastBeat) return;
        lastBeat = beat;
        int bar = Math.Clamp((int)pulse.timeSignature, 1, 16);
        // Keep the beat independent of the hit sample debounce. A chart
        // is allowed to play the same drum sample on this exact beat.
        static void Pulse(OsuSamples sound, SampleSet set, float volume)
        {
            if (AudioEngine.Effect == null) return;
            int sample = AudioEngine.LoadSample(sound, set);
            if (sample != -1) AudioEngine.Effect.LoadBuffer(sample, volume)?.Play();
        }
        if (Mods.Has(TP))
            Pulse(OsuSamples.SliderTick, SampleSet.Normal, .6f);
        else
        {
            Pulse(beat % bar % 2 == 0 ? OsuSamples.HitNormal : OsuSamples.HitClap, SampleSet.Drum, .4f);
            if (beat % (4 * bar) == 0) Pulse(OsuSamples.HitFinish, SampleSet.Drum, .28f);
        }
    }
}
