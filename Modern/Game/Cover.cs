using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using osum.GameplayElements.Beatmaps;
using osum.Graphics;
using osum.Graphics.Sprites;
using SkiaSharp;

namespace Osuld;

// Decompress only covers that reach the viewport. The worker never touches
// the game or its texture lists. A page change cancels queued reads.
internal sealed class Cover : pSpriteDynamic
{
    private static readonly SemaphoreSlim slots = new(2);
    private readonly CancellationTokenSource lifetime = new();

    internal Cover(Beatmap map)
    {
        LoadDelegate = () =>
        {
            _ = DecodeAsync(map, lifetime.Token);
            return null;
        };
    }

    private async Task DecodeAsync(Beatmap map, CancellationToken token)
    {
        try
        {
            await slots.WaitAsync(token);
            pTexture result;
            try
            {
                result = await Task.Run(() =>
                {
                    using var stream = map.GetFileStream("thumb-128.jpg");
                    return stream == null ? null : pTexture.Thumbnail(stream);
                }, token);
            }
            finally { slots.Release(); }
            if (result == null) return;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested) { result.Dispose(); return; }
                Texture = result;
                TextureManager.RegisterDisposable(result);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException)
        {
            // A missing cover should not prevent playing a map.
        }
    }

    public override void Dispose()
    {
        if (!lifetime.IsCancellationRequested) lifetime.Cancel();
        if (texture != null)
        {
            TextureManager.DisposableTextures.Remove(texture);
            texture.Dispose();
        }
        base.Dispose();
    }
}
