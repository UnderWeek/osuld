using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Osuld.Library;
using osum.Audio;
using osum.GameplayElements.HitObjects;
using SkiaSharp;

namespace Osuld;

internal readonly record struct CinemaCue(int StartTime, HitObjectSoundType SoundType);

internal sealed class Storyboard : IDisposable
{
    internal CinemaVideo Video;
    internal readonly List<StorySprite> Sprites = new();
    private readonly Dictionary<(string, bool, int), SKImage[]> sequences = new();
    private readonly Dictionary<string, SKImage> images = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<SKColor, SKColorFilter> filters = new();
    private readonly Dictionary<string, int> samples = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(int Time, int Sample, float Gain)> sounds = new();
    private readonly List<StorySprite> visible = new();
    private static readonly IComparer<StorySprite> drawOrder =
        Comparer<StorySprite>.Create((a, b) => a.Order.CompareTo(b.Order));
    private readonly SKPaint paint = new() { FilterQuality = SKFilterQuality.Low, IsAntialias = true };
    private readonly Func<SKColor, SKColorFilter> tint;
    private readonly MapEntry map;
    private readonly CancellationToken token;
    private int nextSprite, nextSound, last = int.MinValue;
    private long fileBytes, decodedBytes;

    private Storyboard(MapEntry map, CancellationToken token)
    {
        this.map = map;
        this.token = token;
        tint = Tint;
    }

    internal static Storyboard Load(MapEntry map, IReadOnlyList<CinemaCue> notes, CancellationToken token)
    {
        var scene = new Storyboard(map, token);
        try
        {
            var parser = new StoryboardParser(scene, map, notes, token);
            using (var chart = map.OpenMap()) parser.Read(chart);
            using (var board = map.OpenStoryboard()) parser.Read(board);
            scene.Sprites.Sort((a, b) => a.Start.CompareTo(b.Start));
            scene.sounds.Sort((a, b) => a.Time.CompareTo(b.Time));
            return scene;
        }
        catch
        {
            scene.Dispose();
            throw;
        }
    }

    internal SKImage[] Images(string name, bool animated, int count)
    {
        var key = (name, animated, count);
        if (sequences.TryGetValue(key, out var frames)) return frames;
        if (sequences.Count >= 2048 || name.Length > 1024) return null;
        frames = new SKImage[count];
        string suffix = Path.GetExtension(name);
        string prefix = name[..(name.Length - suffix.Length)];
        bool any = false;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            string path = animated ? prefix + i + suffix : name;
            if (!images.TryGetValue(path, out var image))
            {
                if (images.Count >= 4096) break;
                images[path] = image = Decode(path);
            }
            frames[i] = image;
            any |= image != null;
        }
        return sequences[key] = any ? frames : null;
    }

    private SKImage Decode(string name)
    {
        using var stream = map.OpenAsset(name, 32 * 1024 * 1024);
        if (stream == null || (fileBytes += stream.Length) > 160 * 1024 * 1024) return null;
        using var data = SKData.Create(stream);
        using var codec = SKCodec.Create(data);
        if (codec == null) return null;
        long bytes = (long)codec.Info.Width * codec.Info.Height * 4;
        if (bytes <= 0 || bytes > 64 * 1024 * 1024) return null;
        // Predecode common textures off the game thread. Larger sets retain
        // encoded data and let Skia evict unused decoded pixels.
        if (decodedBytes + bytes > 128 * 1024 * 1024) return SKImage.FromEncodedData(data);
        using var bitmap = SKBitmap.Decode(codec);
        if (bitmap == null) return null;
        decodedBytes += bytes;
        bitmap.SetImmutable();
        return SKImage.FromBitmap(bitmap);
    }

    internal void AddSound(string path, int time, int volume)
    {
        if (AudioEngine.Effect is not ModernEffects || sounds.Count >= 32768) return;
        if (!samples.TryGetValue(path, out int sample))
        {
            if (samples.Count >= 128) return;
            using var stream = map.OpenAsset(path, 4 * 1024 * 1024);
            if (stream == null || (fileBytes += stream.Length) > 160 * 1024 * 1024) return;
            byte[] data = new byte[stream.Length];
            stream.ReadExactly(data);
            sample = Bass.BASS_SampleLoad(Bass.FileMemory, data, 0, data.Length, 8, 0);
            samples[path] = sample;
        }
        if (sample != 0) sounds.Add((time, sample, Math.Clamp(volume / 100f, 0, 1)));
    }

    private SKColorFilter Tint(SKColor colour)
    {
        if (filters.TryGetValue(colour, out var value)) return value;
        if (filters.Count >= 512)
        {
            foreach (var filter in filters.Values) filter.Dispose();
            filters.Clear();
        }
        return filters[colour] = SKColorFilter.CreateBlendMode(colour, SKBlendMode.Modulate);
    }

    internal void Update(int time)
    {
        if (time == last) return;
        if (time < last)
        {
            visible.Clear();
            nextSprite = nextSound = 0;
        }
        last = time;
        for (int i = visible.Count - 1; i >= 0; i--)
            if (visible[i].End < time) visible.RemoveAt(i);
        while (nextSprite < Sprites.Count && Sprites[nextSprite].Start <= time)
        {
            var sprite = Sprites[nextSprite++];
            if (sprite.End < time) continue;
            visible.Insert(~visible.BinarySearch(sprite, drawOrder), sprite);
        }
        while (nextSound < sounds.Count && sounds[nextSound].Time <= time)
        {
            var sound = sounds[nextSound++];
            if (time - sound.Time <= 100) AudioEngine.Effect.LoadBuffer(sound.Sample, sound.Gain)?.Play();
        }
    }

    internal void Draw(SKCanvas canvas, int time, int width, int height)
    {
        Video?.Draw(canvas, time, width, height);
        if (visible.Count == 0) return;
        canvas.Save();
        canvas.Translate(width / 2f, height / 2f);
        canvas.Scale(height / 480f);
        canvas.Translate(-320, -240);
        foreach (var sprite in visible) sprite.Draw(canvas, time, paint, tint);
        canvas.Restore();
    }

    public void Dispose()
    {
        Video?.Dispose();
        paint.Dispose();
        foreach (var value in filters.Values) value.Dispose();
        foreach (var image in images.Values) image?.Dispose();
        foreach (var sample in samples.Values)
            if (sample != 0) Bass.BASS_SampleFree(sample);
    }
}
