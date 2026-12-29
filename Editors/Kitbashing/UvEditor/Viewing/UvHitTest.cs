using Editors.KitbasherEditor.UvEditor.Topology;
using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.UvEditor.Viewing
{
    public static class UvHitTest
    {
        /// <summary>The UV point closest to <paramref name="screen"/> within <paramref name="radiusPixels"/>, or -1. Ties go to the lower id.</summary>
        public static int PointAt(UvChannelTopology channel, UvViewTransform view, Vector2 screen, float radiusPixels)
        {
            var best = -1;
            var bestDistance = radiusPixels * radiusPixels;
            for (var point = 0; point < channel.PointCount; point++)
            {
                var distance = Vector2.DistanceSquared(view.ToScreen(channel.PositionOfPoint(point)), screen);
                if (distance <= bestDistance && (best < 0 || distance < bestDistance))
                {
                    best = point;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>The UV points inside the rectangle spanned by two canvas corners, in any order. Sorted by id.</summary>
        public static IReadOnlyList<int> PointsInRect(UvChannelTopology channel, UvViewTransform view, Vector2 cornerA, Vector2 cornerB)
        {
            var min = Vector2.Min(cornerA, cornerB);
            var max = Vector2.Max(cornerA, cornerB);
            var result = new List<int>();
            for (var point = 0; point < channel.PointCount; point++)
            {
                var screen = view.ToScreen(channel.PositionOfPoint(point));
                if (screen.X >= min.X && screen.X <= max.X && screen.Y >= min.Y && screen.Y <= max.Y)
                    result.Add(point);
            }

            return result;
        }
    }
}
