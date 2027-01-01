using System.Drawing;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using Osuld;
using Osuld.Library;
using osum;
using osum.GameModes.Play;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.GameplayElements.HitObjects.Osu;
using osum.Helpers;
using osum.Input;
using SkiaSharp;
using static Osuld.PlayMods;

internal static class ModEffectsTests
{
    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    internal static void Run(MapEntry entry, MockTrack clock, SKCanvas canvas, SKBitmap bitmap)
    {
        var input = new Controls();
        InputManager.AddSource(input);
        Player.Autoplay = false;
        GL.Canvas = canvas;
        try
        {
            foreach (var mods in new[] { RX, AP, SO, HD, FL, AT, CM, TP })
            {
                Player.Autoplay = mods.Has(ModRules.Watch);
                using var map = new Beatmap(entry) { Mods = mods };
                using var manager = new HitObjectManager(map);
                manager.LoadFile();
                manager.SetActiveStream();
                var notes = manager.ActiveStreamObjects;
                var circle = (HitCircle)notes[0];
                var slider = notes[1] as Slider;
                var spinner = notes[^1] as Spinner;
                void Frame(int time, float x = 0, float y = 0)
                {
                    clock.Position = time / 1000d;
                    Clock.UpdateCustom(.016);
                    GameBase.Scheduler.Update();
                    manager.SetAim(new PointF(x, y));
                    manager.Update();
                }
                if (mods == TP)
                {
                    var stats = ChartStatistics.From(map.ReadChart(), TP);
                    Check(stats.Circles == notes.Count && notes.All(n => n is HitCircle { IsTarget: true }),
                        "Target Practice replaces the original chart and matches Song Info");
                    Frame(circle.StartTime);
                    Check(manager.HandlePressAt(new TrackingPoint(new PointF(circle.Position.X, circle.Position.Y))) &&
                        circle.TargetPoints == 250, "perfect target hit");
                    var second = (HitCircle)notes[1];
                    Frame(second.StartTime + 24);
                    Check(manager.HandlePressAt(new TrackingPoint(new PointF(second.Position.X + 11, second.Position.Y))) &&
                        second.TargetPoints is > 0 and < 250, "both radial distance and timing affect target score");
                    Check(TargetPractice.Points(.5, 0) < TargetPractice.Points(0, 0) &&
                        TargetPractice.Points(0, .5) < TargetPractice.Points(0, 0), "independent target penalties");
                }
                if (mods == RX)
                {
                    Frame(0, 40, 100);
                    Check(!circle.IsHit, "Relax never teleports to a note");
                    Frame(8, 256, 192);
                    Check(circle.IsHit && circle.hitValue == ScoreChange.Hit300 && !InputManager.IsPressed, "Relax taps on hover");
                    Frame(500, 100, 200);
                    Check(slider.IsTracking && slider.HitCircleStart.IsHit, "Relax acquires slider head");
                    Frame(750, 240, 200);
                    Check(slider.IsTracking, "Relax follows movement");
                    Frame(800, 25, 50);
                    Check(!slider.IsTracking, "Relax loses a distant slider");
                }
                if (mods == AP)
                {
                    var far = new TrackingPoint(new PointF(10, 10));
                    Frame(-300);
                    Check(!manager.HandlePressAt(far), "Autopilot still checks time");
                    Frame(0);
                    Check(!circle.IsHit && manager.HandlePressAt(far) && circle.IsHit, "Autopilot aims only");
                    Frame(500);
                    input.Down(1, new PointF(0, 0));
                    GameBase.Scheduler.Update();
                    Check(manager.HandlePressAt(far), "Autopilot hits a slider head");
                    Frame(750);
                    Check(slider.IsTracking && Math.Abs(manager.CursorAt(750).X - 240) < 1, "Autopilot tracks on hold");
                    input.Up(1);
                    Frame(800);
                    Check(!slider.IsTracking, "Autopilot respects key release");
                }
                if (mods == HD)
                {
                    Frame(-325);
                    Check(!circle.SpriteApproachCircle.Bypass && slider.HitCircleStart.SpriteApproachCircle.Bypass,
                        "Hidden gives just the first approach cue");
                    Check(circle.SpriteHitCircle1.Alpha > .5f, "Hidden fade in");
                    Frame(-80);
                    Check(circle.SpriteHitCircle1.Alpha == 0, "Hidden fades before judgement");
                    Frame(0);
                    Check(manager.HandlePressAt(new TrackingPoint(new PointF(256, 192))), "Hidden remains hittable");
                }
                if (mods == FL)
                {
                    using var light = new Flashlight();
                    var centre = new Vector2(256, 192);
                    canvas.Clear(SKColors.White);
                    light.Draw(centre);
                    Check(bitmap.GetPixel(256, 192).Red == 255 && bitmap.GetPixel(0, 0).Red == 0, "spotlight position");
                    light.Update(100, false, 1000);
                    Check(Math.Abs(light.Radius - 120) < .1, "light narrows at 100");
                    light.Update(200, true, 1000);
                    canvas.Clear(SKColors.White);
                    light.Draw(centre);
                    Check(Math.Abs(light.Radius - 80) < .1 && bitmap.GetPixel(256, 192).Red is > 100 and < 220, "darker during a slider");
                    light.Update(0, false, 1000);
                    Check(Math.Abs(light.Radius - 160) < .1, "combo break restores vision");
                }
                if (mods is SO or AT or CM)
                {
                    int great = 0;
                    manager.OnScoreChanged += (value, _) => { if ((value & ScoreChange.Hit300) != 0) great++; };
                    for (int i = -500; i <= 5200; i += 10) Frame(i);
                    Check(manager.AllNotesHit && spinner.IsHit && great == (mods == SO ? 1 : notes.Count),
                        $"spinner and Auto judgements {mods} {great}/{notes.Count}");
                }
            }
        }
        finally
        {
            GL.Canvas = null;
            Player.Autoplay = false;
            input.ReleaseAll();
            GameBase.Scheduler.Update();
            InputManager.RegisteredSources.Remove(input);
        }
    }
}
