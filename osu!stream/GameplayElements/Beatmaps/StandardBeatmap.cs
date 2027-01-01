using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenTK;
using osum.GameplayElements.HitObjects;
using osum.GameplayElements.HitObjects.Osu;

namespace osum.GameplayElements.Beatmaps
{
    // Match osu!lazer's OsuHitObject.ApplyDefaultsToSelf and OsuHitWindows.
    // Beatmap difficulties are floats but the interpolation uses double precision.
    internal sealed record StandardDifficulty(float ApproachRate, float OverallDifficulty, float CircleSize, float DrainRate)
    {
        public int Preempt => (int)(1200 + (ApproachRate < 5 ? -600 : -750) * ((ApproachRate - 5d) / 5));
        public int FadeIn => (int)(400 * Math.Min(1, Preempt / 450d));
        public float Radius => 32 * (float)(1 - 0.7f * ((CircleSize - 5d) / 5)) * 1.00041f;

        // The engine compares integer absolute offsets with '<', equivalent to the
        // floored lazer windows minus half a millisecond on an integer clock.
        private int Window(int centre, int range) => (int)Math.Floor(centre - range * ((OverallDifficulty - 5d) / 5));
        public int Great => Window(50, 30);
        public int Ok => Window(100, 40);
        public int Meh => Window(150, 50);
    }

    // Decode ordinary .osu data separately from the stream package format, which
    // prefixes objects with stream/sample fields and stores precalculated velocities.
    internal sealed class StandardBeatmap
    {
        public StandardDifficulty Difficulty { get; private set; }
        public double SliderMultiplier { get; private set; } = 1.4;
        public double TickRate { get; private set; } = 1;
        public float StackLeniency { get; private set; } = 0.7f;
        public int AudioLeadIn { get; private set; }
        public int CountdownOffset { get; private set; }
        public bool Countdown { get; private set; }
        public List<ControlPoint> Timing { get; } = new();
        public List<Note> Notes { get; } = new();

        internal sealed record Note(Vector2 Position, int Time, HitObjectType Type, HitObjectSoundType Sound,
            SampleSetInfo Samples, int EndTime, SliderData Slider);

        internal sealed record SliderData(CurveTypes Curve, List<Vector2> Points, int Spans, double Length,
            double Velocity, double TickDistance, List<HitObjectSoundType> Sounds, List<SampleSetInfo> Samples);

        private SampleSet sampleBank = SampleSet.Normal;
        private int sampleVolume = 100;
        private int formatVersion = 14;
        // Limit expansion of compact repeat and tick declarations on mobile.
        private int remainingSliderElements = 200_000;
        private int TimeOffset => formatVersion < 5 ? 24 : 0;
        private const int maxTime = 86_400_000;
        // The legacy osu! decoder bounds a slider's declared length before
        // decoding its path. Reject that individual record, not the whole song.
        private const int maxCoordinate = 131_072;
        private const int maxPathPoints = 32_768;
        private const int maxLineLength = 1_048_576;

        private static double Number(string s)
        {
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value))
                return value;
            throw new InvalidDataException("Invalid number in beatmap.");
        }

        private static int Int(string s) => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);

        private static int OptionalInt(string[] fields, int index, int fallback = 0)
            => index < fields.Length && int.TryParse(fields[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : fallback;

        private static SampleSet Bank(int n, SampleSet fallback) => n is >= 1 and <= 3 ? (SampleSet)n : fallback;

        private static float Rating(string value) => (float)Math.Clamp(Number(value), 0, 10);

        public static StandardBeatmap Read(TextReader reader)
        {
            var map = new StandardBeatmap();
            string section = "";
            float? ar = null;
            float od = 5, cs = 5, hp = 5;
            var objects = new List<string[]>();
            while (reader.ReadLine() is { } raw)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                if (line.StartsWith("osu file format v", StringComparison.OrdinalIgnoreCase))
                {
                    map.formatVersion = Int(line["osu file format v".Length..]);
                    continue;
                }

                if (line.StartsWith('['))
                {
                    section = line;
                    continue;
                }

                if (section == "[TimingPoints]")
                {
                    if (map.Timing.Count >= 100_000) throw new InvalidDataException("Too many timing points.");
                    map.ReadTiming(line.Split(','));
                }
                else if (section == "[HitObjects]")
                {
                    if (objects.Count >= 50_000) throw new InvalidDataException("Beatmap exceeds object limits.");
                    if (line.Length > maxLineLength) continue;
                    var fields = line.Split(',', 12);
                    if (fields.Length < 5) continue;
                    if ((Int(fields[3]) & (int)HitObjectType.Slider) != 0 &&
                        (fields.Length < 8 || Math.Abs(Number(fields[7])) > maxCoordinate))
                        continue;
                    objects.Add(fields);
                }
                else if (section is "[General]" or "[Difficulty]")
                {
                    int split = line.IndexOf(':');
                    if (split < 0) continue;
                    string value = line[(split + 1)..].Trim();
                    if (value.Length == 0) continue;
                    switch (line[..split].Trim())
                    {
                        case "Mode":
                            if (Int(value) != 0) throw new InvalidDataException("Only osu!standard is supported.");
                            break;
                        case "ApproachRate": ar = Rating(value); break;
                        case "OverallDifficulty": od = Rating(value); break;
                        case "CircleSize": cs = Rating(value); break;
                        case "HPDrainRate": hp = Rating(value); break;
                        case "StackLeniency": map.StackLeniency = (float)Math.Clamp(Number(value), 0, 1); break;
                        case "SliderMultiplier": map.SliderMultiplier = Math.Clamp(Number(value), 0.4, 3.6); break;
                        case "SliderTickRate": map.TickRate = Math.Clamp(Number(value), 0.5, 8); break;
                        case "AudioLeadIn": map.AudioLeadIn = Math.Clamp(Int(value), 0, 60_000); break;
                        case "Countdown": map.Countdown = Int(value) != 0; break;
                        case "CountdownOffset": map.CountdownOffset = Math.Clamp(Int(value), -100, 100); break;
                        case "SampleSet":
                            if (Enum.TryParse(value, true, out SampleSet bank)) map.sampleBank = Bank((int)bank, SampleSet.Normal);
                            break;
                        case "SampleVolume": map.sampleVolume = Math.Clamp(Int(value), 0, 100); break;
                    }
                }
            }

            map.Difficulty = new StandardDifficulty(ar ?? od, od, cs, hp);
            if (objects.Count == 0) throw new InvalidDataException("No playable objects.");
            if (!map.Timing.Any(t => t.TimingChange))
                map.Timing.Add(new ControlPoint(0, 500, TimeSignatures.SimpleQuadruple, map.sampleBank, 0, map.sampleVolume, true, false));

            // Stable ordering is significant when red and green lines share a time.
            var points = map.Timing.OrderBy(t => t.offset).ThenByDescending(t => t.TimingChange).ToArray();
            map.Timing.Clear();
            if (!points[0].TimingChange)
                map.Timing.Add(new ControlPoint(points[0].offset, 500, TimeSignatures.SimpleQuadruple, map.sampleBank, 0, map.sampleVolume, true, false));
            map.Timing.AddRange(points);

            var ordered = objects.OrderBy(fields => Number(fields[2]));
            int index = 0;
            ControlPoint current = map.Timing[0];
            double beatLength = current.beatLength;
            foreach (var fields in ordered)
            {
                int time = map.Timestamp(fields[2]);
                while (index < map.Timing.Count && map.Timing[index].offset <= time)
                {
                    current = map.Timing[index++];
                    if (current.TimingChange) beatLength = current.beatLength;
                }
                map.ReadNote(fields, time, current, beatLength);
            }

            return map;
        }

        private int Timestamp(string s)
        {
            double ms = Number(s) + TimeOffset;
            if (ms < -60_000 || ms > maxTime) throw new InvalidDataException("Timestamp out of range.");
            return (int)ms;
        }

        private void ReadTiming(string[] fields)
        {
            if (fields.Length < 2) throw new InvalidDataException("Incomplete timing point.");
            double offset = Number(fields[0]) + TimeOffset;
            bool red = OptionalInt(fields, 6, 1) == 1;
            double length = !red && fields[1].Trim().Equals("NaN", StringComparison.OrdinalIgnoreCase)
                ? double.NaN : Number(fields[1]);
            // Match lazer's TimingControlPoint.BeatLengthBindable bounds.
            if (red) length = Math.Clamp(length, 6, 60_000);
            if (Math.Abs(offset) > maxTime)
                throw new InvalidDataException("Timing point out of range.");
            Timing.Add(new ControlPoint(offset, length, (TimeSignatures)Math.Max(1, OptionalInt(fields, 2, 4)),
                Bank(OptionalInt(fields, 3), sampleBank), CustomSampleSet.Default,
                Math.Clamp(OptionalInt(fields, 5, sampleVolume), 0, 100), red, (OptionalInt(fields, 7) & 1) != 0));
        }

        private static SampleSetInfo Samples(string text, SampleSet bank, float volume)
        {
            var parts = text.Split(':');
            SampleSet normal = Bank(OptionalInt(parts, 0), bank);
            int level = OptionalInt(parts, 3);
            return new SampleSetInfo
            {
                SampleSet = normal,
                AdditionSampleSet = Bank(OptionalInt(parts, 1), normal),
                Volume = level > 0 ? Math.Min(level, 100) / 100f : volume
            };
        }

        private static Vector2 Point(string x, string y)
            => new((float)Math.Clamp(Number(x), -4096, 4096), (float)Math.Clamp(Number(y), -4096, 4096));

        private void ReadNote(string[] fields, int time, ControlPoint current, double beatLength)
        {
            var position = Point(fields[0], fields[1]);
            var type = (HitObjectType)Int(fields[3]);
            var sound = (HitObjectSoundType)Int(fields[4]);
            int end = time;
            SliderData slider = null;
            bool isSlider = type.HasFlag(HitObjectType.Slider);
            bool isSpinner = type.HasFlag(HitObjectType.Spinner);
            int sampleIndex = isSlider ? 10 : isSpinner ? 6 : 5;
            var samples = Samples(fields.Length > sampleIndex ? fields[sampleIndex] : "", current.sampleSet, current.volume / 100f);
            if (isSpinner)
            {
                if (fields.Length < 6) throw new InvalidDataException("Incomplete spinner.");
                end = Math.Max(time + 1, Timestamp(fields[5]));
            }
            else if (isSlider)
            {
                slider = ReadSlider(fields, current, beatLength, position, sound, samples);
                if (slider != null)
                {
                    double duration = slider.Length * 1000 / slider.Velocity * slider.Spans;
                    if (duration > maxTime) throw new InvalidDataException("Slider duration out of range.");
                    end = time + Math.Max(1, (int)duration);
                }
            }
            else if (!type.HasFlag(HitObjectType.Circle))
                throw new InvalidDataException("Unsupported hit object.");
            Notes.Add(new Note(position, time, type, sound, samples, end, slider));
        }

        private SliderData ReadSlider(string[] fields, ControlPoint current, double beatLength, Vector2 start,
            HitObjectSoundType sound, SampleSetInfo samples)
        {
            if (fields.Length < 8) throw new InvalidDataException("Incomplete slider.");
            var path = fields[5].Split('|');
            CurveTypes curve = path[0] switch
            {
                "L" => CurveTypes.Linear,
                "P" => CurveTypes.PerfectCurve,
                "C" => CurveTypes.Catmull,
                _ => CurveTypes.Bezier
            };

            int spans = Math.Max(1, Int(fields[6]));
            double length = Number(fields[7]);
            if (spans > 9000 || path.Length > maxPathPoints)
                throw new InvalidDataException("Slider exceeds path limits.");

            var points = new List<Vector2>();
            Vector2 previous = start;
            int degree = 0;
            double polygonLength = 0;
            foreach (string part in path.Skip(1))
            {
                var coords = part.Split(':');
                if (coords.Length != 2) continue;
                var point = Point(coords[0], coords[1]);
                // A duplicated point begins a new Bezier segment. Evaluating a
                // single very high-degree curve with de Casteljau is quadratic.
                polygonLength += (point - previous).Length;
                degree = point == previous ? 0 : degree + 1;
                if (degree > 128 && curve is CurveTypes.Bezier or CurveTypes.PerfectCurve)
                    throw new InvalidDataException("Bezier segment exceeds point limit.");
                points.Add(point);
                previous = point;
            }
            // A dense path of short segments is cheap. A few thousand large
            // jumps can otherwise create millions of intermediate vertices.
            if (polygonLength > maxCoordinate * 4)
                throw new InvalidDataException("Slider control polygon exceeds the supported length.");
            // Degenerate paths have no playable length. Keep their head as a tap.
            if (length <= 0 || points.All(p => p == start)) return null;

            bool ticks = !double.IsNaN(current.beatLength);
            double speed = current.beatLength < 0 ? Math.Clamp(-100 / current.beatLength, 0.1, 10) : 1;
            double scoringDistance = SliderMultiplier * 100 * speed;
            double velocity = scoringDistance * 1000 / beatLength;
            double tickDistance = ticks ? scoringDistance / TickRate / (formatVersion < 8 ? speed : 1) : double.PositiveInfinity;
            // Bound tick generation while preserving the original end time.
            if (length > 100_000) tickDistance *= length / 100_000;
            if (length / tickDistance > 10_000) throw new InvalidDataException("Slider has too many ticks.");
            // The score loop may consume several spans in a single frame.
            // Bound the total number of tick events, including repetitions.
            int tickCount = Math.Max(0, (int)Math.Ceiling((length - velocity * 0.01) / tickDistance) - 1);
            remainingSliderElements -= spans + points.Count + tickCount * spans;
            if (remainingSliderElements < 0) throw new InvalidDataException("Too many slider elements.");

            var sounds = new List<HitObjectSoundType>();
            var banks = new List<SampleSetInfo>();
            var edges = fields.Length > 8 ? fields[8].Split('|') : Array.Empty<string>();
            var edgeBanks = fields.Length > 9 ? fields[9].Split('|') : Array.Empty<string>();
            for (int i = 0; i <= spans; i++)
            {
                sounds.Add((HitObjectSoundType)OptionalInt(edges, i, (int)sound));
                banks.Add(i < edgeBanks.Length ? Samples(edgeBanks[i], samples.SampleSet, samples.Volume) : samples);
            }
            return new SliderData(curve, points, spans, length, velocity, tickDistance, sounds, banks);
        }
    }
}
