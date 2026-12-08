using System.Collections.Generic;
using UnityEngine;

namespace Evaveo.MRKit.Core
{
    /// <summary>
    /// Polyline and polygon maths in a plane (Kit, from Glade 2026-12-08): resample, Chaikin smoothing, Douglas-Peucker
    /// simplification, segment intersections, point in polygon, ear-clipping triangulation, arc lengths, deterministic hash.
    /// </summary>
    public static class Geometry2D
    {
        public static float Length(IReadOnlyList<Vector2> points)
        {
            var length = 0f;
            for (var i = 1; i < points.Count; i++)
                length += Vector2.Distance(points[i - 1], points[i]);
            return length;
        }

        public static List<Vector2> Resample(IReadOnlyList<Vector2> points, float spacing)
        {
            var result = new List<Vector2>();
            if (points.Count == 0)
                return result;
            result.Add(points[0]);
            if (points.Count == 1 || spacing <= 0f)
            {
                for (var i = 1; i < points.Count; i++)
                    result.Add(points[i]);
                return result;
            }

            var carried = 0f;
            for (var i = 1; i < points.Count; i++)
            {
                var a = points[i - 1];
                var b = points[i];
                var segment = Vector2.Distance(a, b);
                var at = spacing - carried;
                while (at <= segment)
                {
                    result.Add(Vector2.Lerp(a, b, at / segment));
                    at += spacing;
                }
                carried = segment - (at - spacing);
            }
            if (Vector2.Distance(result[^1], points[^1]) > spacing * 0.25f)
                result.Add(points[^1]);
            else
                result[^1] = points[^1];
            return result;
        }

        /// <summary>One Chaikin corner-cutting pass; the end points stay where they are.</summary>
        public static List<Vector2> Chaikin(List<Vector2> points)
        {
            if (points.Count < 3)
                return new List<Vector2>(points);
            var result = new List<Vector2> { points[0] };
            for (var i = 0; i < points.Count - 1; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                if (i > 0)
                    result.Add(Vector2.Lerp(a, b, 0.25f));
                if (i < points.Count - 2)
                    result.Add(Vector2.Lerp(a, b, 0.75f));
            }
            result.Add(points[^1]);
            return result;
        }

        /// <summary>Ramer–Douglas–Peucker.</summary>
        public static List<Vector2> Simplify(List<Vector2> points, float tolerance)
        {
            if (points.Count < 3 || tolerance <= 0f)
                return new List<Vector2>(points);
            var keep = new bool[points.Count];
            keep[0] = keep[^1] = true;
            SimplifyRange(points, 0, points.Count - 1, tolerance, keep);
            var result = new List<Vector2>();
            for (var i = 0; i < points.Count; i++)
                if (keep[i])
                    result.Add(points[i]);
            return result;
        }

        static void SimplifyRange(List<Vector2> points, int first, int last, float tolerance, bool[] keep)
        {
            var worst = -1;
            var worstDistance = tolerance;
            for (var i = first + 1; i < last; i++)
            {
                var d = DistanceToSegment(points[i], points[first], points[last]);
                if (d > worstDistance)
                {
                    worst = i;
                    worstDistance = d;
                }
            }
            if (worst < 0)
                return;
            keep[worst] = true;
            SimplifyRange(points, first, worst, tolerance, keep);
            SimplifyRange(points, worst, last, tolerance, keep);
        }

        public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var lengthSq = ab.sqrMagnitude;
            var t = lengthSq < 1e-12f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSq);
            return Vector2.Distance(p, a + ab * t);
        }

        public static float DistanceToPolyline(Vector2 p, IReadOnlyList<Vector2> points)
        {
            if (points.Count == 0)
                return float.MaxValue;
            if (points.Count == 1)
                return Vector2.Distance(p, points[0]);
            var best = float.MaxValue;
            for (var i = 1; i < points.Count; i++)
                best = Mathf.Min(best, DistanceToSegment(p, points[i - 1], points[i]));
            return best;
        }

        /// <summary>Proper crossing of segments ab and cd; t along ab, u along cd, both in [0, 1].</summary>
        public static bool Intersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t, out float u)
        {
            t = u = 0f;
            var r = b - a;
            var s = d - c;
            var denominator = Cross(r, s);
            if (Mathf.Abs(denominator) < 1e-12f)
                return false;
            var ac = c - a;
            t = Cross(ac, s) / denominator;
            u = Cross(ac, r) / denominator;
            return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
        }

        public static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        /// <summary>The point at arc length <paramref name="s"/> (clamped to the polyline).</summary>
        public static Vector2 PointAt(IReadOnlyList<Vector2> points, float s)
        {
            if (points.Count == 0)
                return Vector2.zero;
            if (s <= 0f)
                return points[0];
            for (var i = 1; i < points.Count; i++)
            {
                var segment = Vector2.Distance(points[i - 1], points[i]);
                if (s <= segment)
                    return Vector2.Lerp(points[i - 1], points[i], segment < 1e-9f ? 0f : s / segment);
                s -= segment;
            }
            return points[^1];
        }

        // ------------------------------------------------------------------------ polygons

        /// <summary>Even-odd test; the polygon may or may not repeat its first point at the end.</summary>
        public static bool InsidePolygon(IReadOnlyList<Vector2> polygon, Vector2 p)
        {
            var inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                var a = polygon[i];
                var b = polygon[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>Positive when counter-clockwise (x right, y forward).</summary>
        public static float SignedArea(IReadOnlyList<Vector2> polygon)
        {
            var area = 0f;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
                area += Cross(polygon[j], polygon[i]);
            return area * 0.5f;
        }

        /// <summary>The loop without its repeated closing point.</summary>
        public static List<Vector2> OpenLoop(IReadOnlyList<Vector2> loop)
        {
            var result = new List<Vector2>(loop);
            if (result.Count > 1 && Vector2.Distance(result[0], result[^1]) < 1e-4f)
                result.RemoveAt(result.Count - 1);
            return result;
        }

        /// <summary>Ear clipping of a simple polygon (no repeated closing point): triangles as index triples.</summary>
        public static List<int> Triangulate(IReadOnlyList<Vector2> polygon)
        {
            var triangles = new List<int>();
            var n = polygon.Count;
            if (n < 3)
                return triangles;
            var indices = new List<int>();
            for (var i = 0; i < n; i++)
                indices.Add(i);
            if (SignedArea(polygon) < 0f)
                indices.Reverse();

            var guard = n * n;
            while (indices.Count > 3 && guard-- > 0)
            {
                var clipped = false;
                for (var k = 0; k < indices.Count; k++)
                {
                    var i0 = indices[(k + indices.Count - 1) % indices.Count];
                    var i1 = indices[k];
                    var i2 = indices[(k + 1) % indices.Count];
                    var a = polygon[i0];
                    var b = polygon[i1];
                    var c = polygon[i2];
                    if (Cross(b - a, c - b) <= 1e-12f)
                        continue;   // Reflex (or flat) corner.
                    var empty = true;
                    foreach (var other in indices)
                    {
                        if (other == i0 || other == i1 || other == i2)
                            continue;
                        if (InTriangle(polygon[other], a, b, c))
                        {
                            empty = false;
                            break;
                        }
                    }
                    if (!empty)
                        continue;
                    triangles.Add(i0);
                    triangles.Add(i1);
                    triangles.Add(i2);
                    indices.RemoveAt(k);
                    clipped = true;
                    break;
                }
                if (!clipped)
                    indices.RemoveAt(0);   // Self-intersecting stroke: drop a vertex rather than loop forever.
            }
            if (indices.Count == 3)
            {
                triangles.Add(indices[0]);
                triangles.Add(indices[1]);
                triangles.Add(indices[2]);
            }
            return triangles;
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
            Cross(b - a, p - a) >= 0f && Cross(c - b, p - b) >= 0f && Cross(a - c, p - c) >= 0f;

        /// <summary>Arc length of each point along the polyline.</summary>
        public static float[] ArcLengths(IReadOnlyList<Vector2> points)
        {
            var s = new float[points.Count];
            for (var i = 1; i < points.Count; i++)
                s[i] = s[i - 1] + Vector2.Distance(points[i - 1], points[i]);
            return s;
        }

        /// <summary>Unit tangent of the polyline at point i (central difference).</summary>
        public static Vector2 Tangent(IReadOnlyList<Vector2> points, int i)
        {
            var t = points[Mathf.Min(i + 1, points.Count - 1)] - points[Mathf.Max(i - 1, 0)];
            return t.sqrMagnitude < 1e-12f ? Vector2.right : t.normalized;
        }

        /// <summary>Deterministic [0, 1) from integers: the same intents scatter the same trees everywhere.</summary>
        public static float Hash(int a, int b, int c = 0)
        {
            unchecked
            {
                var h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }
        /// <summary>Raw samples → evenly spaced, smoothed (<paramref name="passes"/> Chaikin passes), simplified points (both ends kept).</summary>
        public static List<Vector2> CleanStroke(IReadOnlyList<Vector2> raw, float spacing, int passes, float tolerance)
        {
            var points = Resample(raw, spacing);
            for (var i = 0; i < passes; i++)
                points = Chaikin(points);
            return Simplify(points, tolerance);
        }
    }
}
