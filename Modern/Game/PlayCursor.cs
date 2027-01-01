using System;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using osum.Graphics;
using SkiaSharp;

namespace Osuld;

// Use the native window cursor, keeping pointer motion independent of frame
// delivery. Both layers come from the original stream finger guide graphics.
internal sealed class PlayCursor : IDisposable
{
    internal int Size { get; }
    internal CursorTint Tint { get; }
    internal Cursor Pointer { get; }
    private readonly Bitmap bitmap;

    internal PlayCursor(int percent, CursorTint tint)
    {
        Size = percent;
        Tint = tint;
        int n = (int)Math.Round(percent * .12);
        int size = 2 * n + 1;
        using var surface = SKSurface.Create(new SKImageInfo(size, size));
        surface.Canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
        Layer(OsuTexture.finger_outer, new SKColor(0xff171828));
        Layer(OsuTexture.finger_inner, new SKColor(tint switch
        {
            CursorTint.Pink => 0xffff459e,
            CursorTint.Cyan => 0xff27ddff,
            CursorTint.Lime => 0xffb8ea00,
            CursorTint.White => 0xffffffff,
            _ => 0xffffeb55
        }));
        paint.ColorFilter = null;
        paint.Color = SKColors.White;
        surface.Canvas.DrawCircle(n + .5f, n + .5f, Math.Max(1f, n * .26f), paint);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var input = data.AsStream();
        bitmap = new Bitmap(input);
        try { Pointer = new Cursor(bitmap, new PixelPoint(n, n)); }
        catch { bitmap.Dispose(); throw; }

        void Layer(OsuTexture texture, SKColor colour)
        {
            using var region = TextureManager.Load(texture);
            var sheet = region.TextureGl;
            float scale = (float)sheet.Image.Width / sheet.TextureWidth;
            var src = SKRect.Create(region.X * scale, region.Y * scale, region.Width * scale, region.Height * scale);
            float width = size * region.Width / 74f;
            float offset = (size - width) / 2;
            using var tint = SKColorFilter.CreateBlendMode(colour, SKBlendMode.SrcIn);
            paint.ColorFilter = tint;
            surface.Canvas.DrawImage(sheet.Image, src, SKRect.Create(offset, offset, width, width), paint);
        }
    }

    public void Dispose()
    {
        Pointer.Dispose();
        bitmap.Dispose();
    }
}
