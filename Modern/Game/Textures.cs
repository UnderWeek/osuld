using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using osum.AssetManager;
using SkiaSharp;

namespace osum.Graphics;

// Logical sprite coordinates stay at the original 960-wide resolution.
// Dynamic text and slider paths are already in native pixels.
public sealed class TextureGl : IDisposable
{
    internal SKImage Image;
    private SKShader imageShader;
    internal SKShader ImageShader => imageShader ??= Image.ToShader();
    internal SKShader Track;
    internal SKRect TrackBounds;
    internal int TextureWidth, TextureHeight;
    internal int potWidth => TextureWidth;
    internal int potHeight => TextureHeight;
    internal bool usedSinceLastModeChange;
    public bool Loaded => Image != null || Track != null;
    public int Id => Loaded ? 1 : -1;
    public TextureGl(int width, int height) => (TextureWidth, TextureHeight) = (width, height);
    public void Delete()
    {
        imageShader?.Dispose();
        imageShader = null;
        Image?.Dispose();
        Track?.Dispose();
        Image = null;
        Track = null;
    }
    public void Dispose() => Delete();
    public void Bind() => GL.Texture = this;
    internal void ReplaceFrom(TextureGl other)
    {
        Delete();
        Image = other.Image;
        other.Image = null;
        imageShader = other.imageShader;
        other.imageShader = null;
        TextureWidth = other.TextureWidth;
        TextureHeight = other.TextureHeight;
        usedSinceLastModeChange = true;
    }

    // Only the UI thread records commands. Skia snapshots paint state for the
    // compositor, so subsequent sprites can reuse these native handles.
    private static readonly SKPaint spritePaint = new() { FilterQuality = SKFilterQuality.Low };
    // A dense map draws many objects in the same few combo colours. Keep
    // opacity on the paint so fades don't need a new filter on every frame.
    private const int filterLimit = 128;
    private static readonly Dictionary<SKColor, SKColorFilter> filters = new(filterLimit);
    private static readonly Queue<SKColor> filterOrder = new(filterLimit);

    private static SKColorFilter TintFilter(SKColor rgb)
    {
        if (rgb == SKColors.White) return null;
        if (filters.TryGetValue(rgb, out var filter)) return filter;
        if (filters.Count == filterLimit && filters.Remove(filterOrder.Dequeue(), out var old))
            old.Dispose();
        filter = SKColorFilter.CreateBlendMode(rgb, SKBlendMode.Modulate);
        filters.Add(rgb, filter);
        filterOrder.Enqueue(rgb);
        return filter;
    }

    public void Draw(Vector2 pos, Vector2 origin, Color4 tint, Vector2 scale, float rotation, Box2 rect)
    {
        if (!Loaded || tint.A <= 0 || rect.Width <= 0 || rect.Height <= 0) return;
        var canvas = GL.Canvas;
        var color = GL.Tint(tint.R, tint.G, tint.B, tint.A);
        spritePaint.BlendMode = GL.Blend;
        // The track shader stores distance in alpha until the skin lookup.
        // On GPU, paint alpha would be applied *before* that lookup, turning
        // transparent pixels into a black rectangle during fades. Multiply
        // the final colour and opacity together after decoding the distance.
        bool track = Track != null;
        spritePaint.Color = track ? SKColors.White : SKColors.White.WithAlpha(color.Alpha);
        spritePaint.IsAntialias = rotation != 0;
        spritePaint.ColorFilter = TintFilter(track ? color : color.WithAlpha(255));
        if (track)
        {
            canvas.Save();
            canvas.Translate(pos.X, pos.Y);
            spritePaint.Shader = Track;
            canvas.DrawRect(TrackBounds, spritePaint);
            spritePaint.Shader = null;
            canvas.Restore();
            return;
        }

        float x = (float)Image.Width / TextureWidth, y = (float)Image.Height / TextureHeight;
        var src = new SKRect(rect.Left*x, rect.Top*y, rect.Right*x, rect.Bottom*y);
        bool rotated = rotation != 0;
        if (rotated)
        {
            canvas.Save();
            canvas.Translate(pos.X, pos.Y);
            canvas.RotateRadians(rotation);
            pos = Vector2.Zero;
        }
        var dst = SKRect.Create(pos.X - origin.X * scale.X, pos.Y - origin.Y * scale.Y, rect.Width * scale.X, rect.Height * scale.Y);
        canvas.DrawImage(Image, src, dst, spritePaint);
        if (rotated) canvas.Restore();
    }
}

public sealed class pTexture : IDisposable, IComparable<pTexture>
{
    public string assetName;
    internal int Width, Height, X, Y;
    internal TextureGl TextureGl;
    internal OsuTexture OsuTextureInfo;
    public bool IsDisposed { get; private set; }
    public pTexture(TextureGl texture, int width, int height) => (TextureGl, Width, Height) = (texture, width, height);
    internal static pTexture FromImage(SKImage image, float ratio = 1)
    {
        if (image == null) return null;
        int w = (int)(image.Width * ratio), h = (int)(image.Height * ratio);
        return new pTexture(new TextureGl(w, h) { Image = image, usedSinceLastModeChange = true }, w, h);
    }

    private static readonly Dictionary<string, Task<SKImage>> preloaded = new();

    internal static void PrepareSheet(string name)
    {
        if (TextureManager.SpriteTextureCache.TryGetValue(name, out var loaded) && loaded.Loaded) return;
        string filename = $"Skins/Default/{name}_{GameBase.SpriteSheetResolution}.png";
        if (!preloaded.ContainsKey(filename)) preloaded.Add(filename, Task.Run(() => DecodeSheet(filename)));
    }

    private static SKImage DecodeSheet(string filename)
    {
        using var stream = NativeAssetManager.Instance.GetFileStream(filename);
        using var bitmap = SKBitmap.Decode(stream);
        bitmap.SetImmutable();
        return SKImage.FromBitmap(bitmap);
    }

    public static pTexture FromFile(string filename)
    {
        SKImage image = preloaded.Remove(filename, out var pending)
            ? pending.GetAwaiter().GetResult() : DecodeSheet(filename);
        var result = FromImage(image, 960f / GameBase.SpriteSheetResolution);
        if (result != null) result.assetName = filename;
        return result;
    }

    internal static pTexture Thumbnail(Stream stream, int width = 128, int height = 86)
    {
        using var codec = SKCodec.Create(stream);
        if (codec == null || (long)codec.Info.Width * codec.Info.Height > 40000000) return null;
        var size = codec.GetScaledDimensions(Math.Min(1, Math.Max((float)width / codec.Info.Width, (float)height / codec.Info.Height)));
        using var bitmap = SKBitmap.Decode(codec, new SKImageInfo(size.Width, size.Height));
        if (bitmap == null) return null;
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        float scale = Math.Max((float)width / bitmap.Width, (float)height / bitmap.Height);
        float w = bitmap.Width * scale, h = bitmap.Height * scale;
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.Low };
        surface.Canvas.DrawBitmap(bitmap, SKRect.Create((width - w)/2, (height - h)/2, w, h), paint);
        return FromImage(surface.Snapshot());
    }

    public static pTexture FromBytes(byte[] data)
    {
        using var source = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(source);
        if (codec == null || (long)codec.Info.Width * codec.Info.Height > 40000000) return null;
        return FromImage(SKImage.FromEncodedData(source));
    }

    public static pTexture FromRawBytes(byte[] bytes, int width, int height)
    {
        using var data = SKData.CreateCopy(bytes);
        return FromImage(SKImage.FromPixels(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul), data));
    }

    internal bool ReloadIfPossible()
    {
        if (TextureGl?.Loaded == true) return true;
        if (OsuTextureInfo == OsuTexture.None && assetName == null) return false;
        var loaded = OsuTextureInfo != OsuTexture.None ? TextureManager.Load(OsuTextureInfo) : FromFile(assetName);
        TextureGl = loaded?.TextureGl;
        return TextureGl != null;
    }

    internal pTexture Clone() => (pTexture)MemberwiseClone();
    public int CompareTo(pTexture other) => string.CompareOrdinal(assetName, other.assetName);
    public void Dispose()
    {
        if (OsuTextureInfo == OsuTexture.None) TextureGl?.Dispose();
        TextureGl = null;
        IsDisposed = true;
    }
}
