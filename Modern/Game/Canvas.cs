using System;
using System.Collections.Generic;
using osum.Graphics;
using SkiaSharp;

// Adapter for the triangle lists emitted by the original UI. Only geometry is
// borrowed from the pinned buffers. Skia copies the mesh into the frame picture.
namespace OpenTK.Graphics.OpenGL;

public enum ClearBufferMask { ColorBufferBit = 1, DepthBufferBit = 2 }
public enum BlendingFactorSrc { One, OneMinusSrcAlpha, SrcAlpha }
public enum BlendingFactorDest { One, OneMinusSrcAlpha }
internal enum ArrayCap { ColorArray, TextureCoordArray }
internal enum EnableCap { Blend, Texture2D }
internal enum VertexPointerType { Float }
internal enum ColorPointerType { Float }
internal enum TexCoordPointerType { Float }
internal enum BeginMode { TriangleFan, TriangleStrip }

internal static class GL
{
    internal static SKCanvas Canvas;
    internal static TextureGl Texture;
    private static IntPtr positions, colours, uv;
    private static bool colourArray, textured, blend, additive;
    private static SKColor colour;

    public static void Clear(ClearBufferMask mask) => Canvas?.Clear(SKColors.Black);
    public static void PushMatrix() => Canvas.Save();
    public static void PopMatrix() => Canvas.Restore();
    public static void Translate(float x, float y, float z) => Canvas.Translate(x, y);
    public static void Rotate(float angle, float x, float y, float z) => Canvas.RotateDegrees(angle);
    public static void Scale(float x, float y, float z) => Canvas.Scale(x, y);
    public static void BlendFunc(BlendingFactorSrc src, BlendingFactorDest dst) => additive = dst == BlendingFactorDest.One;
    internal static SKBlendMode Blend => blend && additive ? SKBlendMode.Plus : SKBlendMode.SrcOver;
    public static void Enable(EnableCap cap) => Set(cap, true);
    public static void Disable(EnableCap cap) => Set(cap, false);
    private static void Set(EnableCap cap, bool value)
    {
        if (cap == EnableCap.Blend) blend = value;
        else textured = value;
    }

    public static void EnableClientState(ArrayCap cap)
    {
        if (cap == ArrayCap.ColorArray) colourArray = true;
    }

    public static void DisableClientState(ArrayCap cap)
    {
        if (cap == ArrayCap.ColorArray) colourArray = false;
        else uv = IntPtr.Zero;
    }

    public static void Color4(float r, float g, float b, float a) => colour = Tint(r,g,b,a);
    public static SKColor Tint(float r, float g, float b, float a)
        => new SKColor(Channel(r), Channel(g), Channel(b), Channel(a));
    private static byte Channel(float x) => (byte)Math.Clamp(x * 255 + .5f, 0, 255);
    public static void VertexPointer(int n, VertexPointerType type, int stride, IntPtr p) => positions = p;
    public static void ColorPointer(int n, ColorPointerType type, int stride, IntPtr p) => colours = p;
    public static void TexCoordPointer(int n, TexCoordPointerType type, int stride, IntPtr p) => uv = p;

    // SKVertices copies the input into native storage before DrawArrays returns.
    // Quads and the progress fan can reuse the same UI-thread staging buffers.
    private sealed class Buffers(int count)
    {
        internal readonly SKPoint[] Points = new SKPoint[count];
        internal readonly SKColor[] Colours = new SKColor[count];
        internal readonly SKPoint[] Coordinates = new SKPoint[count];
    }

    private static readonly Dictionary<int, Buffers> staging = new();
    private static readonly SKPaint meshPaint = new() { IsAntialias = true };

    public static unsafe void DrawArrays(BeginMode mode, int first, int count)
    {
        if (count < 3) return;
        if (!staging.TryGetValue(count, out var buffer))
        {
            buffer = new Buffers(count);
            if (count <= 128) staging.Add(count, buffer);
        }
        var points = buffer.Points;
        var colors = buffer.Colours;
        var image = textured && uv != IntPtr.Zero ? Texture?.Image : null;
        var coords = image == null ? null : buffer.Coordinates;
        for (int i = 0; i < count; i++)
        {
            int j = i + first;
            points[i] = ((SKPoint*)positions)[j];
            if (colourArray)
            {
                float* c = (float*)colours + 4*j;
                colors[i] = Tint(c[0], c[1], c[2], c[3]);
            }
            else colors[i] = colour;
            if (image != null)
            {
                var t = ((SKPoint*)uv)[j];
                coords[i] = new SKPoint(t.X * image.Width, t.Y * image.Height);
            }
        }

        meshPaint.BlendMode = Blend;
        meshPaint.Shader = image == null ? null : Texture.ImageShader;
        using var mesh = SKVertices.CreateCopy(mode == BeginMode.TriangleFan ? SKVertexMode.TriangleFan : SKVertexMode.TriangleStrip, points, coords, colors);
        Canvas.DrawVertices(mesh, SKBlendMode.Modulate, meshPaint);
        meshPaint.Shader = null;
    }
}
