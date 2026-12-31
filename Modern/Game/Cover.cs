using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using osum.GameplayElements.Beatmaps;
using osum.Graphics;
using osum.Graphics.Sprites;

namespace Osuld;

// Decompress only covers that reach the viewport. The worker never touches
// the game or its texture lists. Leaving a row or a screen cancels queued reads.
internal sealed class Cover : pSpriteDynamic
{
    private static readonly SemaphoreSlim slots = new(2);
    private readonly CancellationTokenSource lifetime = new();

    internal Cover(Beatmap map, int width = 128, int height = 86)
    {
        LoadDelegate = () =>
        {
            if (map.Entry?.BackgroundFilename != null)
                _ = DecodeAsync(map, width, height, lifetime.Token);
            return null;
        };
    }

    private async Task DecodeAsync(Beatmap map, int width, int height, CancellationToken token)
    {
        try
        {
            await slots.WaitAsync(token);
            pTexture result;
            try
            {
                result = await Task.Run(() =>
                {
                    using var stream = map.Entry.OpenFile(map.Entry.BackgroundFilename);
                    token.ThrowIfCancellationRequested();
                    return stream == null ? null : pTexture.Thumbnail(stream, width, height);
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
        if (lifetime.IsCancellationRequested) return;
        lifetime.Cancel();
        lifetime.Dispose();
        if (texture != null)
        {
            TextureManager.DisposableTextures.Remove(texture);
            texture.Dispose();
        }
        base.Dispose();
    }
}
