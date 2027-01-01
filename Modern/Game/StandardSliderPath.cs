using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using OpenTK;

namespace osum.GameplayElements.HitObjects.Osu;

// Keep approximation errors in playfield units, independent of the window
// size. The same flattened curve drives the stroke, ball and checkpoints.
internal static class StandardSliderPath
{
    private const float tolerance = .05f;

    internal static List<Vector2> Bezier(List<Vector2> controlPoints)
    {
        ReadOnlySpan<Vector2> points = CollectionsMarshal.AsSpan(controlPoints);
        var path = new List<Vector2>(points.Length) { points[0] };
        int first = 0;
        // A doubled interior anchor joins two independent Bezier curves.
        // An identical final pair still belongs to the last curve.
        for (int i = 1; i + 2 < points.Length; i++)
        {
            if (points[i] != points[i + 1]) continue;
            Append(points[first..(i + 1)], path);
            first = i + 1;
        }
        Append(points[first..], path);
        return path.Count == 1 ? controlPoints : path;
    }

    private static void Append(ReadOnlySpan<Vector2> points, List<Vector2> path, int depth = 0)
    {
        if (depth >= 16 || IsStraight(points))
        {
            if (points[^1] != path[^1]) path.Add(points[^1]);
            return;
        }

        // Split at 1/2 with de Casteljau. The decoder bounds the degree
        // of each span. Reuse the right half as the working polygon.
        Span<Vector2> left = stackalloc Vector2[points.Length];
        Span<Vector2> right = stackalloc Vector2[points.Length];
        points.CopyTo(right);
        left[0] = points[0];
        for (int n = 1; n < points.Length; n++)
        {
            for (int j = 0; j < points.Length - n; j++)
                right[j] = (right[j] + right[j + 1]) * .5f;
            left[n] = right[0];
        }
        Append(left, path, depth + 1);
        Append(right, path, depth + 1);
    }

    // The Bezier lies within its control polygon. Only replace it by the
    // chord if all controls stay close to the chord and progress along it
    // in order. A midpoint-only check loses symmetric loops and reversals.
    private static bool IsStraight(ReadOnlySpan<Vector2> points)
    {
        if (points.Length <= 2) return true;
        var chord = points[^1] - points[0];
        float lengthSquared = chord.LengthSquared, previous = 0;
        for (int i = 1; i < points.Length - 1; i++)
        {
            var delta = points[i] - points[0];
            if (lengthSquared == 0 && delta != Vector2.Zero) return false;
            float along = Vector2.Dot(delta, chord);
            if (along < previous || along > lengthSquared) return false;
            float cross = chord.X * delta.Y - chord.Y * delta.X;
            if (cross * cross > tolerance * tolerance * lengthSquared) return false;
            previous = along;
        }
        return true;
    }

    internal static List<Vector2> Arc(Vector2 start, Vector2 middle, Vector2 end)
    {
        // Translate before solving for the centre to retain precision on
        // shallow arcs. The signed turn picks the sweep through the middle.
        double bx = middle.X - start.X, by = middle.Y - start.Y;
        double cx = end.X - start.X, cy = end.Y - start.Y;
        double turn = bx * cy - by * cx;
        if (turn == 0) return [start, middle, end];
        double b2 = bx * bx + by * by, c2 = cx * cx + cy * cy;
        double x = (b2 * cy - c2 * by) / (2 * turn);
        double y = (bx * c2 - cx * b2) / (2 * turn);
        double radius = Math.Sqrt(x * x + y * y);
        double begin = Math.Atan2(-y, -x);
        double sweep = Math.Atan2(cy - y, cx - x) - begin;
        if (turn * sweep < 0) sweep += Math.CopySign(2 * Math.PI, turn);

        // Choose a chord angle by its maximum distance from the arc.
        double step = 2 * Math.Acos(Math.Max(-1, 1 - tolerance / radius));
        if (step == 0 || sweep == 0) return [start, middle, end];
        int count = (int)Math.Clamp(Math.Ceiling(Math.Abs(sweep) / step), 2, 4096);
        var path = new List<Vector2>(count + 1) { start };
        for (int i = 1; i < count; i++)
        {
            double angle = begin + sweep * i / count;
            path.Add(new Vector2((float)(start.X + x + radius * Math.Cos(angle)),
                                 (float)(start.Y + y + radius * Math.Sin(angle))));
        }
        path.Add(end);
        return path;
    }
}
