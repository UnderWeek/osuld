using System;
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
    internal SKPath Path;
    internal float Radius;
    internal SKColor Body;
    internal int TextureWidth, TextureHeight;
    internal int potWidth => TextureWidth;
    internal int potHeight => TextureHeight;
    internal bool usedSinceLastModeChange;
    public bool Loaded => Image != null || Path != null;
    public int Id => Loaded ? 1 : -1;
    public TextureGl(int width, int height) => (TextureWidth, TextureHeight) = (width, height);
    public void Delete()
    {
        Image?.Dispose();
        Path?.Dispose();
        Image = null;
        Path = null;
    }
    public void Dispose() => Delete();
    public void Bind() => GL.Texture = this;
    internal void ReplaceFrom(TextureGl other)
    {
        Delete();
        Image = other.Image;
        other.Image = null;
        TextureWidth = other.TextureWidth;
        TextureHeight = other.TextureHeight;
        usedSinceLastModeChange = true;
    }

    // Only the UI thread records commands. Skia snapshots paint state for the
    // compositor, so subsequent sprites can reuse these native handles.
    private static readonly SKPaint spritePaint = new() { FilterQuality = SKFilterQuality.Low };
    private static readonly SKPaint linePaint = new()
    {
        Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true
    };
    public void Draw(Vector2 pos, Vector2 origin, Color4 tint, Vector2 scale, float rotation, Box2 rect)
    {
        if (!Loaded || tint.A <= 0 || rect.Width <= 0 || rect.Height <= 0) return;
        var canvas = GL.Canvas;
        var color = GL.Tint(tint.R, tint.G, tint.B, tint.A);
        if (Path != null)
        {
            canvas.Save();
            canvas.Translate(pos.X, pos.Y);
            var paint = linePaint;
            paint.BlendMode = GL.Blend;
            paint.StrokeWidth = Radius * 2;
            paint.Color = color;
            canvas.DrawPath(Path, paint);
            paint.StrokeWidth = Radius * 1.78f;
            paint.Color = Body.WithAlpha(color.Alpha);
            canvas.DrawPath(Path, paint);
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
        spritePaint.BlendMode = GL.Blend;
        spritePaint.Color = SKColors.White.WithAlpha(color.Alpha);
        spritePaint.IsAntialias = rotated;
        using var filter = color.Red == 255 && color.Green == 255 && color.Blue == 255
            ? null : SKColorFilter.CreateBlendMode(color.WithAlpha(255), SKBlendMode.Modulate);
        spritePaint.ColorFilter = filter;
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
    internal int fboId => -1;
    public pTexture(TextureGl texture, int width, int height) => (TextureGl, Width, Height) = (texture, width, height);
    internal static pTexture FromImage(SKImage image, float ratio = 1)
    {
        if (image == null) return null;
        int w = (int)(image.Width * ratio), h = (int)(image.Height * ratio);
        return new pTexture(new TextureGl(w, h) { Image = image, usedSinceLastModeChange = true }, w, h);
    }

    private const string hitSheet = "Skins/Default/hit_1920.png";
    private static Task<SKImage> preloaded;
    internal static void PrepareHitSheet() => preloaded ??= Task.Run(() => DecodeSheet(hitSheet));

    private static SKImage DecodeSheet(string filename)
    {
        using var stream = NativeAssetManager.Instance.GetFileStream(filename);
        using var bitmap = SKBitmap.Decode(stream);
        bitmap.SetImmutable();
        return SKImage.FromBitmap(bitmap);
    }

    public static pTexture FromFile(string filename)
    {
        SKImage image;
        if (filename == hitSheet && preloaded != null)
        {
            image = preloaded.GetAwaiter().GetResult();
            preloaded = null;
        }
        else image = DecodeSheet(filename);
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
