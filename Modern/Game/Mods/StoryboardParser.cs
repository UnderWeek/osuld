using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Osuld.Library;
using osum.GameplayElements.HitObjects;
using SkiaSharp;
using static Osuld.StoryProperty;

namespace Osuld;

// Parse on the Cinema worker. Keep the source charts and the storyboard
// separate: variables and command blocks do not cross file boundaries.
internal sealed class StoryboardParser(Storyboard scene, MapEntry map, IReadOnlyList<CinemaCue> notes, CancellationToken token)
{
    private const int maxTime = 86_400_000;
    private const int maxKeys = 2000000;
    private readonly Dictionary<string, string> variables = new();
    private readonly List<StoryKey> commands = new(), nested = new();
    private int keyCount, order, loopCount, blockStart, blockEnd;
    private string trigger;
    private StorySprite sprite;
    private int timeOffset;

    internal void Read(Stream data)
    {
        if (data == null) return;
        variables.Clear();
        using var reader = new StreamReader(data);
        string section = "";
        while (reader.ReadLine() is { } raw)
        {
            token.ThrowIfCancellationRequested();
            if (raw.Length > 16384) continue;
            var line = raw.TrimEnd();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line[0] == '[')
            {
                Finish();
                section = line;
                if (line == "[HitObjects]") break;
                continue;
            }
            if (section == "" && line.StartsWith("osu file format v", StringComparison.OrdinalIgnoreCase))
                timeOffset = Integer(line[17..], 14) < 5 ? 24 : 0;
            if (section == "[Variables]" && variables.Count < 128 && line[0] == '$' && line.IndexOf('=') is > 1 and < 256)
            {
                int index = line.IndexOf('=');
                variables[line[..index].Trim()] = line[(index + 1)..].Trim();
            }
            if (section != "[Events]") continue;
            if (line.Contains('$'))
            {
                foreach (var pair in variables)
                {
                    if (line.Length > 16384 || (long)line.Length * pair.Value.Length > 1000000) break;
                    line = line.Replace(pair.Key, pair.Value);
                }
                if (line.Length > 16384) continue;
            }
            int depth = 0;
            while (depth < line.Length && line[depth] is ' ' or '\t' or '_') depth++;
            if (depth == line.Length) continue;
            if (depth == 0)
            {
                Finish();
                Event(Columns(line));
            }
            else if (sprite != null)
            {
                if (depth == 1) FlushBlock();
                var f = line[depth..].Split(',', StringSplitOptions.TrimEntries);
                if (f.Length < 3) continue;
                if (f[0] == "L")
                {
                    FlushBlock();
                    blockStart = Time(f[1]);
                    loopCount = Math.Clamp(Integer(f[2]), 0, 100000);
                }
                else if (f[0] == "T")
                {
                    FlushBlock();
                    trigger = f[1];
                    blockStart = Time(f[2]);
                    blockEnd = f.Length > 3 ? Time(f[3]) : maxTime;
                }
                else if (f.Length >= 5) Command(f);
            }
        }
        Finish();
    }

    private static string[] Columns(string line)
    {
        if (!line.Contains('"')) return line.Split(',', StringSplitOptions.TrimEntries);
        var values = new List<string>();
        bool quoted = false;
        int from = 0;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            if (quoted || line[i] != ',') continue;
            values.Add(line[from..i].Trim().Trim('"'));
            from = i + 1;
        }
        values.Add(line[from..].Trim().Trim('"'));
        return values.ToArray();
    }

    private static int Integer(string text, int fallback = 0) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : fallback;
    private static int Time(string s) => Math.Clamp(Integer(s), -maxTime, maxTime);
    private static float Number(string text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
        out float n) && float.IsFinite(n) ? Math.Clamp(n, -100000, 100000) : 0;

    private void Event(string[] f)
    {
        if (f.Length < 3) return;
        if (f[0] is "Video" or "1")
        {
            if (scene.Video == null && GameApp.OpenVideo != null)
                scene.Video = new CinemaVideo(map, f[2], Time(f[1]) + timeOffset);
            return;
        }
        if (f[0] is "Sample" or "5")
        {
            if (f.Length >= 4 && f[2] is not ("1" or "Fail"))
                scene.AddSound(f[3], Time(f[1]) + timeOffset, f.Length > 4 ? Integer(f[4], 100) : 100);
            return;
        }
        if (f.Length < 6 || f[0] is not ("Sprite" or "Animation" or "4" or "6")) return;
        if (++order > 80000) throw new InvalidDataException("Too many storyboard sprites.");
        int layer = f[1] switch
        {
            "Background" or "0" => 0, "Pass" or "2" => 2, "Foreground" or "3" => 3,
            "Overlay" or "4" => 4, _ => -1
        };
        if (layer < 0) return; // A Cinema replay never enters the Fail layer.
        var origin = f[2] switch
        {
            "TopLeft" or "0" or "Custom" or "6" => new SKPoint(0, 0),
            "CentreLeft" or "2" => new SKPoint(0, .5f),
            "TopRight" or "3" => new SKPoint(1, 0),
            "BottomCentre" or "4" => new SKPoint(.5f, 1),
            "TopCentre" or "5" => new SKPoint(.5f, 0),
            "CentreRight" or "7" => new SKPoint(1, .5f),
            "BottomLeft" or "8" => new SKPoint(0, 1),
            "BottomRight" or "9" => new SKPoint(1, 1),
            _ => new SKPoint(.5f, .5f)
        };
        bool animation = f[0] is "Animation" or "6";
        if (animation && f.Length < 8) return;
        int count = animation ? Math.Clamp(Integer(f[6]), 1, 1024) : 1;
        var images = scene.Images(f[3], animation, count);
        if (images == null) return;
        sprite = new StorySprite(layer * 100000 + order, origin, new SKPoint(Number(f[4]), Number(f[5])),
            images, animation ? Math.Max(1, Number(f[7])) : 1, f.Length < 9 || f[8] is not ("LoopOnce" or "1"));
    }

    private void Command(string[] fields)
    {
        int ease = Integer(fields[1]);
        int start = Time(fields[2]), end = fields[3] == "" ? start : Math.Max(start, Time(fields[3]));
        var keys = loopCount > 0 || trigger != null ? nested : commands;
        if (fields[0] == "P")
        {
            var flag = fields[4] switch { "A" => Add, "H" => FlipX, "V" => FlipY, _ => (StoryProperty?)null };
            if (flag.HasValue) Append(keys, new StoryKey(flag.Value, start, end, 1, 1, 0));
            return;
        }
        int width = fields[0] switch { "M" or "V" => 2, "C" => 3, _ => 1 };
        int duration = end - start;
        for (int i = 4; i + width <= fields.Length; i += width)
        {
            int next = i + 2 * width <= fields.Length ? i + width : i;
            void Channel(StoryProperty property, int offset = 0) =>
                Append(keys, new StoryKey(property, start, end, Number(fields[i + offset]), Number(fields[next + offset]), ease));
            switch (fields[0])
            {
                case "F": Channel(Fade); break;
                case "M": Channel(X); Channel(Y, 1); break;
                case "MX": Channel(X); break;
                case "MY": Channel(Y); break;
                case "S": Channel(ScaleX); Channel(ScaleY); break;
                case "V": Channel(ScaleX); Channel(ScaleY, 1); break;
                case "R": Channel(Rotation); break;
                case "C": Channel(Red); Channel(Green, 1); Channel(Blue, 2); break;
            }
            if (next == i || next + 2 * width > fields.Length || (long)end + duration > maxTime) break;
            start = end;
            end += duration;
        }
    }

    private void Append(List<StoryKey> keys, StoryKey key)
    {
        if (++keyCount > maxKeys) throw new InvalidDataException("Too many storyboard commands.");
        keys.Add(key);
    }

    private void FlushBlock()
    {
        if (nested.Count > 0)
        {
            int duration = 0;
            foreach (var key in nested) duration = Math.Max(duration, key.End);
            void Emit(int at)
            {
                foreach (var key in nested)
                    Append(commands, key with { Start = at + key.Start, End = at + key.End });
            }

            if (trigger == null)
            {
                for (long n = 0; n < loopCount && blockStart + n * duration <= maxTime; n++)
                {
                    Emit(blockStart + (int)(n * duration));
                    if (duration == 0) break;
                }
            }
            else if (trigger == "Passing" && blockStart <= 0) Emit(0);
            else if (trigger.StartsWith("HitSound", StringComparison.Ordinal))
            {
                HitObjectSoundType sound = trigger.EndsWith("Clap") ? HitObjectSoundType.Clap :
                    trigger.EndsWith("Finish") ? HitObjectSoundType.Finish :
                    trigger.EndsWith("Whistle") ? HitObjectSoundType.Whistle : 0;
                foreach (var note in notes)
                {
                    if (note.StartTime > blockEnd) break;
                    if (note.StartTime >= blockStart && (note.SoundType & sound) == sound) Emit(note.StartTime);
                }
            }
            nested.Clear();
        }
        loopCount = 0;
        trigger = null;
    }

    private void Finish()
    {
        FlushBlock();
        if (sprite != null && commands.Count > 0)
        {
            sprite.Compile(commands);
            scene.Sprites.Add(sprite);
        }
        commands.Clear();
        sprite = null;
    }
}
