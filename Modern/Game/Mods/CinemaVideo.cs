using System;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Osuld.Library;
using SkiaSharp;

namespace Osuld;

public interface IVideoDecoder : IDisposable
{
    // Null signals end of stream. The caller owns the returned frame.
    SKImage NextFrame(out int milliseconds);
}

internal sealed class CinemaVideo : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly Channel<(int Time, SKImage Image)> frames = Channel.CreateBounded<(int, SKImage)>(3);
    private readonly Task worker;
    private readonly int offset;
    private SKImage image;
    private int lastFrame;
    private readonly SKPaint paint = new() { FilterQuality = SKFilterQuality.Low };

    internal CinemaVideo(MapEntry map, string file, int offset)
    {
        this.offset = offset;
        worker = Task.Run(() => Decode(map, file, stop.Token));
    }

    internal ValueTask<bool> HasFramesAsync() => frames.Reader.WaitToReadAsync(stop.Token);

    private async Task Decode(MapEntry map, string file, CancellationToken token)
    {
        try
        {
            using var input = map.OpenFile(file);
            if (input == null || token.IsCancellationRequested) return;
            using var decoder = GameApp.OpenVideo?.Invoke(input, file, token);
            if (decoder == null) return;
            while (await frames.Writer.WaitToWriteAsync(token).ConfigureAwait(false))
            {
                var next = decoder.NextFrame(out int ms);
                if (next == null) break;
                if (frames.Writer.TryWrite((ms, next))) continue;
                next.Dispose();
                break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or BadImageFormatException or DllNotFoundException or EntryPointNotFoundException or NotSupportedException
            or TypeInitializationException or ArgumentException or InvalidOperationException)
        {
            // Missing optional media must not prevent playback of the chart.
            Console.Error.WriteLine($"Cinema video unavailable ({ex.GetType().Name}).");
        }
        finally { frames.Writer.TryComplete(); }
    }

    internal void Draw(SKCanvas canvas, int now, int width, int height)
    {
        int position = now - offset;
        while (frames.Reader.TryPeek(out var next) && next.Time <= position && frames.Reader.TryRead(out next))
        {
            image?.Dispose();
            image = next.Image;
            lastFrame = next.Time;
        }
        if (image == null || position < 0 || frames.Reader.Completion.IsCompleted && position > lastFrame + 100) return;
        float scale = Math.Min((float)width / image.Width, (float)height / image.Height);
        float w = image.Width * scale, h = image.Height * scale;
        canvas.Clear(SKColors.Black);
        canvas.DrawImage(image, SKRect.Create((width - w) / 2, (height - h) / 2, w, h), paint);
    }

    public void Dispose()
    {
        stop.Cancel();
        frames.Writer.TryComplete();
        while (frames.Reader.TryRead(out var queued)) queued.Image.Dispose();
        image?.Dispose();
        paint.Dispose();
        _ = worker.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
