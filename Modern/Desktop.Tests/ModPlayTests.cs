using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Osuld;
using osum;
using osum.GameModes;
using osum.GameModes.Play;
using osum.GameModes.Results;
using osum.GameplayElements;
using osum.GameplayElements.Beatmaps;
using osum.Helpers;
using static Osuld.PlayMods;

internal static class ModPlayTests
{
    internal static void Run(Window window, Action tick, Action<string> capture)
    {
        var entry = SongLibrary.Songs.Single(s => s.IsStandard && s.Current.Title == LibraryFixture.Featured).Current.Entry;
        var view = window.GetVisualDescendants().OfType<GameView>().Single();
        void Wait(Func<bool> done, string reason)
        {
            var timer = Stopwatch.StartNew();
            while (!done())
            {
                if (timer.ElapsedMilliseconds > 12000)
                    throw new TimeoutException($"{reason} at {Clock.AudioTime} in {Director.CurrentOsuMode}");
                tick();
            }
        }
        void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException($"{reason} at {Clock.AudioTime}");
        }
        Player Start(PlayMods mods)
        {
            Wait(() => !Director.IsTransitioning, "finish transition");
            Director.ChangeMode(OsuMode.Empty, null);
            Player.Autoplay = mods.Has(ModRules.Watch);
            Player.Beatmap = new Beatmap(entry) { Mods = mods };
            Director.ChangeMode(OsuMode.Play, null);
            tick();
            var active = (Player)Director.CurrentMode;
            Check(active.Mods == mods, "preserve selected mods");
            return active;
        }
        void Tap(Point? position = null)
        {
            if (position.HasValue) GameApp.CursorPosition = _ => position;
            view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.D, PhysicalKey = PhysicalKey.D });
            view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.D, PhysicalKey = PhysicalKey.D });
            GameApp.CursorPosition = null;
        }
        Point Field(float x, float y) => new(568 + (x - 256) * 640d / 480, 320 + (y - 192) * 640d / 480);

        var play = Start(NF);
        play.CurrentScore.countMiss = 1;
        play.healthBar.SetCurrentHp(0);
        tick();
        Check(!play.Completed && !play.menu.Failed, "No Fail continues at zero");
        play = Start(EZ);
        play.CurrentScore.countMiss = 1;
        for (int remaining = 1; remaining >= 0; remaining--)
        {
            play.healthBar.SetCurrentHp(0);
            tick();
            Check(play.ExtraLives == remaining && play.Recovering, "Easy life consumed");
            var at = Clock.AudioTime;
            if (remaining == 1) capture("easy");
            Wait(() => !play.Recovering, "revive");
            Check(!play.Completed && Math.Abs(play.healthBar.CurrentHp - 160) < 1 &&
                Math.Abs(Clock.AudioTime - at) < 50, "revive pauses the map and restores 80% HP");
        }
        play.healthBar.SetCurrentHp(0);
        tick();
        Check(play.Completed && play.menu.Failed, "Easy fails after both revives");

        play = Start(SD);
        Wait(() => play.Completed, "Sudden Death");
        Check(play.menu.Failed && play.CurrentScore.countMiss == 1, "first miss fails");
        play = Start(PF);
        Wait(() => Clock.AudioTime >= 1850, "time a non-perfect hit");
        Tap(Field(32, 358));
        Check(play.CurrentScore.count100 + play.CurrentScore.count50 == 1, "intentional imperfect hit");
        Wait(() => Director.CurrentMode is Player next && next != play && !Director.IsTransitioning, "Perfect restart");
        Check(Director.CurrentMode is Player { Mods: PF, Completed: false }, "retry retains PF");
        play = Start(HD | FL);
        GameApp.CursorPosition = _ => Field(256, 192);
        Wait(() => Clock.AudioTime >= 2070, "HD + FL");
        capture("hidden-light");
        GameApp.CursorPosition = null;

        play = Start(RX);
        GameApp.CursorPosition = _ => Field(32, 358);
        Wait(() => Clock.AudioTime >= 1850, "Relax hover");
        GameApp.CursorPosition = null;
        Check(play.CurrentScore.totalSuccessfulHits == 1 && !play.CurrentScore.Ranked, "Relax taps only on aim");
        play = Start(AP);
        Wait(() => Clock.AudioTime >= 1610, "pilot aim");
        capture("pilot");
        Wait(() => Clock.AudioTime >= 1795, "pilot tap");
        Tap();
        Check(play.CurrentScore.totalSuccessfulHits == 1 && !play.CurrentScore.Ranked, "pilot accepts a key without mouse motion");
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        Check(play.AssistHud && GameHost.Controls.ShowHud, "assist HUD setting remains local");

        play = Start(NC | AT | V2);
        Wait(() => Clock.AudioTime >= 5550, "Nightcore Auto");
        Check(play.CurrentScore.count300 == 4 && play.CurrentScore.maxCombo == 6, "autoplay has a perfect combo at 1.5x");
        Check(play.CurrentScore.comboBonusScore == 700000 && play.CurrentScore.accuracyBonusScore == 300000 &&
            play.CurrentScore.totalScore == 1120000, $"perfect ScoreV2 with NC at 1.12x {play.CurrentScore.totalScore}");
        Wait(() => Director.CurrentOsuMode == OsuMode.SongSelect && !Director.IsTransitioning, "return after Auto");
        play = Start(CM);
        Wait(() => Clock.AudioTime >= 1600, "Cinema");
        capture("cinema");
        using (var picture = window.CaptureRenderedFrame())
        using (var bytes = new MemoryStream())
        {
            picture.Save(bytes);
            bytes.Position = 0;
            using var frame = SkiaSharp.SKBitmap.Decode(bytes);
            Check(frame.GetPixel(568, 320) is { Green: > 230, Blue: > 230, Red: < 20 }, "storyboard over the cover");
            Check(frame.GetPixel(1090, 620) == SkiaSharp.SKColors.Red, "Cinema hides the FPS plate");
        }
        Check(play.Watching && play.Cinema, "Cinema active");
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Wait(() => Director.CurrentOsuMode == OsuMode.SongSelect && !Director.IsTransitioning, "leave Cinema");

        play = Start(TP);
        var target = play.HitObjectManager.ActiveStreamObjects.First();
        Wait(() => Clock.AudioTime >= target.StartTime - 300, "target approach");
        capture("targets");
        Wait(() => Clock.AudioTime >= target.StartTime - 10, "target tap");
        Tap(Field(target.Position.X, target.Position.Y));
        Check(play.CurrentScore.TargetPoints is > 160 and <= 250, "target timing and aim");
        Wait(() => Director.CurrentOsuMode == OsuMode.Results && !Director.IsTransitioning, "first missed target ends practice");
        Check(Results.RankableScore.countMiss == 1 && Results.RankableScore.Mods == TP,
            $"practice results {Results.RankableScore.countMiss} misses / {Results.RankableScore.Mods}");
        Check(LocalScores.Load(Player.Beatmap, Player.Difficulty).Count == 0, "practice does not enter the ranking");
        Wait(() => Clock.ModeTime > 2550, "practice result display");
        capture("practice-results");
    }
}
