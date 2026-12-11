using GameWorld.Core.Components.Rendering;
using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.Interactions
{
    public enum KitbashSelectionShape { Point, Box, Circle, Lasso }

    /// <summary>Uses viewport logical coordinates. Point and Circle use Start and Radius, Box uses Start and End,
    /// and Lasso uses a closed polygon given as an unclosed list. XRay includes occluded and back-facing geometry.</summary>
    public readonly record struct KitbashSelectionQuery(KitbashSelectionShape Shape, Vector2 Start, Vector2 End = default,
        float Radius = 8, IReadOnlyList<Vector2>? Polygon = null, bool XRay = false);

    internal static class KitbashProjection
    {
        internal static bool TryProject(Vector3 position, Matrix viewProjection, ViewportMetrics metrics, out Vector3 logical)
        {
            return TryProject(Vector4.Transform(new Vector4(position, 1), viewProjection), metrics.LogicalSize, out logical);
        }

        internal static bool TryProject(Vector4 clip, Vector2 size, out Vector3 logical)
        {
            logical = default;
            if (!(clip.W > 0) || !float.IsFinite(clip.W) || clip.Z < -1e-6f || clip.Z > clip.W + 1e-6f)
                return false;
            var x = clip.X / clip.W;
            var y = clip.Y / clip.W;
            logical = new Vector3((x + 1) * 0.5f * size.X,
                (1 - y) * 0.5f * size.Y, clip.Z / clip.W);
            return KitbashOverlayBuilder.Finite(logical);
        }

        internal static bool TryProjectSegment(Vector4 first, Vector4 second, Vector2 size, out Vector3 a, out Vector3 b)
        {
            a = b = default;
            for (var plane = 0; plane < 3; plane++)
            {
                var da = Distance(first, plane);
                var db = Distance(second, plane);
                if (da < 0 && db < 0)
                    return false;
                if (da < 0)
                    first = Vector4.Lerp(first, second, da / (da - db));
                else if (db < 0)
                    second = Vector4.Lerp(second, first, db / (db - da));
            }
            return TryProject(first, size, out a) && TryProject(second, size, out b);
        }

        internal static IEnumerable<KitbashScreenRegion.ScreenTriangle> ProjectTriangle(Vector4 a, Vector4 b, Vector4 c, Vector2 size)
        {
            // Clip only when a triangle crosses the camera, near plane or far plane.
            if (TryProject(a, size, out var first) && TryProject(b, size, out var second) && TryProject(c, size, out var third))
            {
                yield return new KitbashScreenRegion.ScreenTriangle(first, second, third);
                yield break;
            }

            var polygon = new List<Vector4> { a, b, c };
            for (var plane = 0; plane < 3 && polygon.Count != 0; plane++)
            {
                var clipped = new List<Vector4>(polygon.Count + 1);
                var start = polygon[^1];
                foreach (var end in polygon)
                {
                    var ds = Distance(start, plane);
                    var de = Distance(end, plane);
                    if ((ds < 0) != (de < 0))
                        clipped.Add(Vector4.Lerp(start, end, ds / (ds - de)));
                    if (de >= 0)
                        clipped.Add(end);
                    start = end;
                }
                polygon = clipped;
            }

            if (polygon.Count < 3 || !TryProject(polygon[0], size, out first))
                yield break;
            for (var i = 1; i + 1 < polygon.Count; i++)
                if (TryProject(polygon[i], size, out second) && TryProject(polygon[i + 1], size, out third))
                    yield return new KitbashScreenRegion.ScreenTriangle(first, second, third);
        }

        private static float Distance(Vector4 clip, int plane) => plane switch
        {
            0 => clip.W - 1e-6f,
            1 => clip.Z,
            _ => clip.W - clip.Z,
        };
    }

    internal sealed class KitbashScreenRegion
    {
        private readonly KitbashSelectionQuery _query;
        private readonly Vector2[] _polygon;

        internal KitbashScreenRegion(in KitbashSelectionQuery query)
        {
            _query = query;
            _polygon = query.Shape switch
            {
                KitbashSelectionShape.Box => [query.Start, new(query.End.X, query.Start.Y), query.End, new(query.Start.X, query.End.Y)],
                KitbashSelectionShape.Lasso => query.Polygon?.ToArray() ?? [],
                _ => [],
            };
        }

        internal bool IsValid => Enum.IsDefined(_query.Shape) && (_query.Shape is KitbashSelectionShape.Point or KitbashSelectionShape.Circle
            ? IsFinite(_query.Start) && float.IsFinite(_query.Radius) && _query.Radius > 0
            : _polygon.Length >= 3 && _polygon.All(IsFinite));

        private static bool IsFinite(Vector2 point) => float.IsFinite(point.X) && float.IsFinite(point.Y);

        internal bool Contains(Vector2 point)
        {
            if (_polygon.Length == 0)
                return Vector2.DistanceSquared(point, _query.Start) <= _query.Radius * _query.Radius;
            var inside = false;
            for (var i = 0; i < _polygon.Length; i++)
            {
                var a = _polygon[i];
                var b = _polygon[(i + 1) % _polygon.Length];
                var closest = Vector2.Lerp(a, b, ClosestFraction(point, a, b));
                if (Vector2.DistanceSquared(closest, point) <= 1e-6f)
                    return true;
                if ((a.Y > point.Y) != (b.Y > point.Y) && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
                    inside = !inside;
            }
            return inside;
        }

        internal IEnumerable<Vector3> SegmentHits(Vector3 first, Vector3 second)
        {
            var a = XY(first);
            var b = XY(second);
            if (_polygon.Length == 0)
            {
                var hit = Vector3.Lerp(first, second, ClosestFraction(_query.Start, a, b));
                if (Contains(XY(hit)))
                    yield return hit;
            }
            else
            {
                for (var i = 0; i < _polygon.Length; i++)
                {
                    var c = _polygon[i];
                    var d = _polygon[(i + 1) % _polygon.Length];
                    var denominator = Cross(b - a, d - c);
                    if (MathF.Abs(denominator) <= 1e-8f)
                        continue;
                    var t = Cross(c - a, d - c) / denominator;
                    var u = Cross(c - a, b - a) / denominator;
                    if (t is >= 0 and <= 1 && u is >= 0 and <= 1)
                        yield return Vector3.Lerp(first, second, t);
                }
            }
            if (_query.Shape != KitbashSelectionShape.Point)
            {
                if (Contains(a)) yield return first;
                if (Contains(b)) yield return second;
                var midpoint = (first + second) * 0.5f;
                if (Contains(XY(midpoint))) yield return midpoint;
            }
        }

        internal IEnumerable<Vector3> TriangleHits(ScreenTriangle triangle)
        {
            Vector2[] areaSamples = _polygon.Length == 0 ? [_query.Start] : _polygon;
            foreach (var point in areaSamples)
                if (triangle.TryDepth(point, out var depth))
                    yield return new Vector3(point, depth);

            if (_query.Shape == KitbashSelectionShape.Point)
                yield break;

            foreach (var hit in SegmentHits(triangle.A, triangle.B)) yield return hit;
            foreach (var hit in SegmentHits(triangle.B, triangle.C)) yield return hit;
            foreach (var hit in SegmentHits(triangle.C, triangle.A)) yield return hit;
            var center = (triangle.A + triangle.B + triangle.C) / 3;
            if (Contains(XY(center))) yield return center;
        }

        private static float ClosestFraction(Vector2 point, Vector2 start, Vector2 end)
        {
            var delta = end - start;
            var length = delta.LengthSquared();
            return length == 0 ? 0 : Math.Clamp(Vector2.Dot(point - start, delta) / length, 0, 1);
        }

        internal static Vector2 XY(Vector3 v) => new(v.X, v.Y);
        internal static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        internal readonly record struct ScreenTriangle(Vector3 A, Vector3 B, Vector3 C)
        {
            internal const float DepthTolerance = 1e-5f;
            internal bool IsFrontFacing => Cross(XY(B - A), XY(C - A)) > 0;

            internal bool TryDepth(Vector2 point, out float depth)
            {
                var ab = XY(B - A);
                var ac = XY(C - A);
                var ap = point - XY(A);
                var area = Cross(ab, ac);
                depth = 0;
                if (MathF.Abs(area) <= 1e-8f)
                    return false;

                var b = Cross(ap, ac) / area;
                var c = Cross(ab, ap) / area;
                if (b < -DepthTolerance || c < -DepthTolerance || b + c > 1 + DepthTolerance)
                    return false;
                depth = A.Z + b * (B.Z - A.Z) + c * (C.Z - A.Z);
                return true;
            }
        }
    }
}
