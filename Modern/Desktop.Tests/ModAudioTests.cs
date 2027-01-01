using System.Diagnostics;
using Osuld;
using osum.Audio;

internal static class ModAudioTests
{
    // Use silence and source-time deltas. A decoder which only changes
    // displayed BPM or double-scales a seek fails this test.
    internal static void Run()
    {
        var music = new ModernMusic { MaxVolume = 0 };
        try
        {
            foreach (var mod in new[] { PlayMods.DT, PlayMods.HT, PlayMods.NC, PlayMods.None })
            {
                using var track = music.PrepareTrack(LibraryFixture.Silence(), mod.ToString(), mod);
                if (track == null) throw new Exception($"Could not create {mod} stream");
                track.Activate();
                if (!music.SeekTo(1000) || Math.Abs(music.CurrentTime - 1) > .005 || !music.Play())
                    throw new Exception($"Cannot seek or play {mod}");
                Thread.Sleep(180);
                double first = music.CurrentTime;
                var timer = Stopwatch.StartNew();
                Thread.Sleep(520);
                double rate = (music.CurrentTime - first) / timer.Elapsed.TotalSeconds;
                if (Math.Abs(rate - mod.Rate()) > .065) throw new Exception($"Unexpected {mod} speed {rate:0.000}");
                if (!music.Pause() || music.IsElapsing) throw new Exception($"Pause {mod}");
                Thread.Sleep(60); // Let the already queued device buffer drain.
                double paused = music.CurrentTime;
                Thread.Sleep(60);
                if (music.CurrentTime != paused) throw new Exception($"Drift {mod}: {paused} -> {music.CurrentTime}");
                if (!music.Stop() || Math.Abs(music.CurrentTime) > .005)
                    throw new Exception($"Restart {mod} at {music.CurrentTime}");
                Console.WriteLine($"{mod} measured {rate:F3}x");
            }
        }
        finally
        {
            music.Unload();
            ModernAudio.Shutdown();
        }
    }
}
