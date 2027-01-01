using System;
using osum.Audio;
using osum.Support;

namespace osum.GameplayElements
{
    // Audio has no samples at negative timestamps or after the last sample.
    // Extend it at both ends so the first approach circle and final judgement
    // receive their complete windows, including on maps starting at t=0.
    internal sealed class BeatmapClock : ITimeSource
    {
        private readonly BackgroundAudioPlayer track;
        private bool started;
        private bool finished;

        public double CurrentTime { get; private set; }
        public bool IsElapsing { get; private set; }

        public double Rate { get; }

        public BeatmapClock(BackgroundAudioPlayer track, int leadInMilliseconds, double rate = 1)
        {
            this.track = track;
            Rate = rate;
            CurrentTime = -leadInMilliseconds / 1000d;
        }

        public void Play()
        {
            if (IsElapsing) return;
            IsElapsing = true;
            if (CurrentTime >= 0 && !finished)
            {
                started = true;
                track.Play();
            }
        }

        public void Pause()
        {
            IsElapsing = false;
            if (started && !finished) track.Pause();
        }

        public void Advance(double elapsed)
        {
            if (!IsElapsing) return;
            if (!started)
            {
                CurrentTime = Math.Min(0, CurrentTime + elapsed * Rate);
                if (CurrentTime < 0) return;
                started = true;
                track.Play();
                return;
            }

            if (!finished && track.IsElapsing)
                CurrentTime = Math.Max(CurrentTime, track.CurrentTime);
            else
            {
                finished = true;
                CurrentTime += elapsed * Rate;
            }
        }
    }
}
