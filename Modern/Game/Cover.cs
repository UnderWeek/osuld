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
    private readonly int width, height;
    private Beatmap current;
    private CancellationTokenSource request;
    private bool disposed;

    internal Cover(Beatmap map, int width = 128, int height = 86)
    {
        current = map;
        this.width = width;
        this.height = height;
        LoadDelegate = () =>
        {
            LoadCover();
            return null;
        };
    }

    // Variants often share a background. Only restart a read when the image
    // changes, and never let a slow earlier request replace the selected cover.
    internal void Select(Beatmap map)
    {
        if (disposed || current.Entry.BackgroundFilename == map.Entry.BackgroundFilename) return;
        Release();
        current = map;
        LoadCover();
    }

    private void LoadCover()
    {
        if (disposed || request != null || current.Entry?.BackgroundFilename == null) return;
        request = new CancellationTokenSource();
        _ = DecodeAsync(current, request.Token);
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

    private void Release()
    {
        request?.Cancel();
        request?.Dispose();
        request = null;
        if (texture != null)
        {
            TextureManager.DisposableTextures.Remove(texture);
            texture.Dispose();
            Texture = null;
        }
    }

    public override void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Release();
        base.Dispose();
    }
}
