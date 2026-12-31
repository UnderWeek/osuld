using System;
using System.Collections.Generic;
using System.Drawing;
using OpenTK;
using osum.Graphics.Primitives;
using SkiaSharp;

namespace osum.Graphics.Renderers;

// The skin's tracks sprite is four radial colour profiles. Each runs from
// shadow to centre, shared by the two halves of the ribbon and its end caps.
internal sealed class SliderTrackRenderer : IDisposable
{
    private const int CapSteps = 24;
    private const int MaxSegments = 4096;
    private SKShader shader;
    private float edge, centre, firstRow, rowStep;
    private readonly Dictionary<int, Mesh> buffers = new();

    public void Initialize()
    {
        if (shader != null) return;
        var tracks = TextureManager.Load(OsuTexture.tracks);
        var image = tracks.TextureGl.Image;
        shader = image.ToShader();
        float scale = (float)image.Width / tracks.TextureGl.TextureWidth;
        edge = (tracks.X + 2.5f) * scale;
        centre = (tracks.X + tracks.Width - 2.5f) * scale;
        firstRow = (tracks.Y + 2) * scale;
        rowStep = 4 * scale;
    }

    public void Dispose()
    {
        shader?.Dispose();
        shader = null;
        buffers.Clear();
    }

    internal void Draw(TextureGl texture, List<Line> lines, int end, Vector2 tip, Rectangle bounds, float radius, int colour)
    {
        if (lines.Count == 0) return;
        Initialize();

        float scale = GameBase.BaseToNativeRatioAligned;
        float width = radius * scale;
        Vector2 origin = GameBase.GamefieldOffsetVector1 * scale - new Vector2(bounds.Left, bounds.Top);
        Vector2 Screen(Vector2 point) => point * scale + origin;

        int segments = end + 1;
        int stride = Math.Max(1, (segments + MaxSegments - 1) / MaxSegments);
        int capacity = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)((segments + stride - 1) / stride + 2));
        if (!buffers.TryGetValue(capacity, out var mesh))
            buffers[capacity] = mesh = new Mesh(capacity);

        mesh.Reset(edge, centre, firstRow + Math.Clamp(colour, 0, 3) * rowStep);
        mesh.Append(Screen(lines[0].p1));
        for (int i = stride - 1; i < segments; i += stride)
            mesh.Append(Screen(lines[i].p2));
        mesh.Append(Screen(tip));
        texture.Track?.Dispose();
        texture.Track = mesh.Create(width);
        texture.Profile = shader;
    }

    private sealed class Mesh
    {
        private readonly Vector2[] points;
        private SKPoint[] vertices, uv;
        private ushort[] indices;
        private int count, vertex, index;
        private SKPoint outer, inner;

        public Mesh(int capacity)
        {
            points = new Vector2[capacity];
            // Most curves have no sharp joins. Grow only if a map needs wedges.
            vertices = new SKPoint[capacity * 3 + 2 * (CapSteps + 1)];
            uv = new SKPoint[vertices.Length];
            indices = new ushort[12 * (capacity - 1) + 6 * CapSteps];
        }

        public void Reset(float edge, float centre, float row)
        {
            outer = new SKPoint(edge, row);
            inner = new SKPoint(centre, row);
            vertex = index = count = 0;
        }

        public void Append(Vector2 point)
        {
            if (count == 0 || (point - points[count - 1]).LengthSquared > .0001f)
                points[count++] = point;
        }

        private int Add(Vector2 p, SKPoint texel, float rowOffset)
        {
            vertices[vertex] = new SKPoint(p.X, p.Y);
            // The profile repeats vertically. Give each triangle a non-zero
            // texture area, also required by the CPU Skia backend.
            uv[vertex] = new SKPoint(texel.X, texel.Y + rowOffset);
            return vertex++;
        }

        private void Triangle(int a, int b, int c)
        {
            indices[index++] = (ushort)a;
            indices[index++] = (ushort)b;
            indices[index++] = (ushort)c;
        }

        private static Vector2 Normal(Vector2 delta) => new Vector2(-delta.Y, delta.X) / delta.Length;

        private void Reserve(int additionalVertices, int additionalIndices)
        {
            if (vertex + additionalVertices > vertices.Length)
            {
                int size = Math.Min(ushort.MaxValue, vertices.Length * 2);
                Array.Resize(ref vertices, size);
                Array.Resize(ref uv, size);
            }
            if (index + additionalIndices > indices.Length)
                Array.Resize(ref indices, indices.Length * 2);
        }

        private int Section(Vector2 p, Vector2 left, Vector2 right, int previous)
        {
            Reserve(3, 12);
            float rowOffset = previous >= 0 && uv[previous].Y < outer.Y ? .25f : -.25f;
            int v = Add(p + left, outer, rowOffset);
            Add(p, inner, rowOffset);
            Add(p + right, outer, rowOffset);
            if (previous >= 0)
            {
                Triangle(previous, previous + 1, v);
                Triangle(v, previous + 1, v + 1);
                Triangle(previous + 1, previous + 2, v + 1);
                Triangle(v + 1, previous + 2, v + 2);
            }
            return v;
        }

        public SKVertices Create(float radius)
        {
            Vector2 start = count > 1 ? Normal(points[1] - points[0]) : Vector2.UnitY;
            Vector2 previous = start;
            int last = Section(points[0], start * radius, -start * radius, -1);
            Arc(0, last + 1, start * radius, MathF.PI);

            for (int i = 1; i < count - 1; i++)
            {
                Vector2 next = Normal(points[i + 1] - points[i]);
                Vector2 sum = previous + next;
                float dot = Vector2.Dot(previous, next);
                float turn = previous.X * next.Y - previous.Y * next.X;
                Vector2 miter = sum.LengthSquared < .0001f ? Vector2.Zero :
                    sum * (radius / Math.Max(.82f * sum.Length, 1 + dot));

                // Smooth sections share both vertices. Hard bends share the
                // inside edge but need a circular wedge along the outside.
                // Keep enough 16-bit indices free to finish even pathological paths.
                int remaining = (count - i) * 3 + 2 * (CapSteps + 1);
                if (dot > .94f || vertex + remaining + 3 >= ushort.MaxValue)
                    last = Section(points[i], miter, -miter, last);
                else
                {
                    bool left = turn > 0;
                    var enter = previous * radius;
                    var exit = next * radius;
                    if (dot < -.995f)
                    {
                        last = Section(points[i], enter, -enter, last);
                        Arc(i, last + 1, -enter, MathF.PI);
                        last = Section(points[i], exit, -exit, -1);
                    }
                    else
                    {
                        last = Section(points[i], left ? miter : enter, left ? -enter : -miter, last);
                        Arc(i, last + 1, left ? -enter : enter, MathF.Atan2(turn, dot));
                        last = Section(points[i], left ? miter : exit, left ? -exit : -miter, -1);
                    }
                }
                previous = next;
            }

            if (count > 1) last = Section(points[count - 1], previous * radius, -previous * radius, last);
            Arc(count - 1, last + 1, -previous * radius, MathF.PI);
            // Skia copies into immutable native memory. Only the unused end of
            // the scratch index array needs clearing between different sliders.
            Array.Clear(indices, index, indices.Length - index);
            return SKVertices.CreateCopy(SKVertexMode.Triangles, vertices, uv, null, indices);
        }

        private void Arc(int point, int centreVertex, Vector2 side, float sweep)
        {
            int steps = Math.Clamp((int)MathF.Ceiling(Math.Abs(sweep) * CapSteps / MathF.PI), 1, CapSteps);
            Reserve(steps + 1, steps * 3);
            Vector2 tangent = new(-side.Y, side.X);
            int last = Add(points[point] + side, outer, -.25f);
            for (int i = 1; i <= steps; i++)
            {
                float angle = sweep * i / steps;
                int next = Add(points[point] + side * MathF.Cos(angle) + tangent * MathF.Sin(angle), outer, (i & 1) == 0 ? -.25f : .25f);
                Triangle(centreVertex, last, next);
                last = next;
            }
        }
    }
}
