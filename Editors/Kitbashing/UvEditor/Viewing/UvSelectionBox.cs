using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.UvEditor.Viewing
{
    public enum UvBoxHandle
    {
        None,
        /// <summary>Anywhere inside the box. A drag moves the selection.</summary>
        Inside,
        Rotate,
        TopLeft,
        Top,
        TopRight,
        Right,
        BottomRight,
        Bottom,
        BottomLeft,
        Left,
    }

    /// <summary>
    /// The box around the selected UV points, with the handles that scale and rotate them. The box is axis aligned in UV space; it is padded on screen
    /// so a single point or a line still has something to grab. All of it is pure maths so it can be tested without a window.
    /// </summary>
    public sealed class UvSelectionBox
    {
        private const float Epsilon = 1e-7f;

        public Vector2 Min { get; }
        public Vector2 Max { get; }

        public UvSelectionBox(Vector2 min, Vector2 max)
        {
            Min = min;
            Max = max;
        }

        public Vector2 Center => (Min + Max) / 2;

        public bool CanScaleX => Max.X - Min.X > Epsilon;
        public bool CanScaleY => Max.Y - Min.Y > Epsilon;
        public bool CanRotate => CanScaleX || CanScaleY;

        /// <summary>The bounds of <paramref name="points"/>, or null when there are none.</summary>
        public static UvSelectionBox? FromPoints(UvChannelTopology channel, IEnumerable<int> points)
        {
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            var any = false;
            foreach (var point in points)
            {
                if (point < 0 || point >= channel.PointCount)
                    continue;

                var position = channel.PositionOfPoint(point);
                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position);
                any = true;
            }

            return any ? new UvSelectionBox(min, max) : null;
        }

        public UvSelectionBox Inflated(float amount) => new(Min - new Vector2(amount), Max + new Vector2(amount));

        /// <summary>The handles that make sense for this box. A box without height can not be scaled vertically, a single point can not be rotated.</summary>
        public bool IsAvailable(UvBoxHandle handle) => handle switch
        {
            UvBoxHandle.Inside => true,
            UvBoxHandle.Rotate => CanRotate,
            UvBoxHandle.Left or UvBoxHandle.Right => CanScaleX,
            UvBoxHandle.Top or UvBoxHandle.Bottom => CanScaleY,
            UvBoxHandle.None => false,
            _ => CanScaleX && CanScaleY,
        };

        /// <summary>Where the handle is on screen, for a box that is padded by <paramref name="paddingPixels"/>.</summary>
        public Vector2 HandleScreenPosition(UvViewTransform view, UvBoxHandle handle, float paddingPixels, float rotateOffsetPixels)
        {
            var min = view.ToScreen(Min) - new Vector2(paddingPixels);
            var max = view.ToScreen(Max) + new Vector2(paddingPixels);
            var mid = (min + max) / 2;
            return handle switch
            {
                UvBoxHandle.TopLeft => min,
                UvBoxHandle.Top => new Vector2(mid.X, min.Y),
                UvBoxHandle.TopRight => new Vector2(max.X, min.Y),
                UvBoxHandle.Right => new Vector2(max.X, mid.Y),
                UvBoxHandle.BottomRight => max,
                UvBoxHandle.Bottom => new Vector2(mid.X, max.Y),
                UvBoxHandle.BottomLeft => new Vector2(min.X, max.Y),
                UvBoxHandle.Left => new Vector2(min.X, mid.Y),
                UvBoxHandle.Rotate => new Vector2(mid.X, min.Y - rotateOffsetPixels),
                _ => mid,
            };
        }

        /// <summary>The handle under <paramref name="screen"/>. The rotate and scale handles win over the inside of the box.</summary>
        public UvBoxHandle HitTest(UvViewTransform view, Vector2 screen, float handleRadiusPixels, float paddingPixels, float rotateOffsetPixels)
        {
            UvBoxHandle[] order =
            [
                UvBoxHandle.Rotate, UvBoxHandle.TopLeft, UvBoxHandle.TopRight, UvBoxHandle.BottomRight, UvBoxHandle.BottomLeft,
                UvBoxHandle.Top, UvBoxHandle.Right, UvBoxHandle.Bottom, UvBoxHandle.Left,
            ];

            foreach (var handle in order)
            {
                if (!IsAvailable(handle))
                    continue;

                var position = HandleScreenPosition(view, handle, paddingPixels, rotateOffsetPixels);
                if (MathF.Abs(screen.X - position.X) <= handleRadiusPixels && MathF.Abs(screen.Y - position.Y) <= handleRadiusPixels)
                    return handle;
            }

            var min = view.ToScreen(Min) - new Vector2(paddingPixels);
            var max = view.ToScreen(Max) + new Vector2(paddingPixels);
            return screen.X >= min.X && screen.X <= max.X && screen.Y >= min.Y && screen.Y <= max.Y ? UvBoxHandle.Inside : UvBoxHandle.None;
        }

        /// <summary>
        /// The transform for dragging a scale handle from <paramref name="startUv"/> to <paramref name="currentUv"/>. The opposite side stays put
        /// (the centre with <paramref name="fromCenter"/>). Corners keep the aspect ratio with <paramref name="uniform"/>.
        /// The factor is the ratio of the mouse distances to the anchor, so the box does not jump when the handle is grabbed off its edge.
        /// </summary>
        public UvAffine Scale(UvBoxHandle handle, Vector2 startUv, Vector2 currentUv, bool uniform, bool fromCenter)
        {
            var directionX = handle switch { UvBoxHandle.Left or UvBoxHandle.TopLeft or UvBoxHandle.BottomLeft => -1, UvBoxHandle.Right or UvBoxHandle.TopRight or UvBoxHandle.BottomRight => 1, _ => 0 };
            var directionY = handle switch { UvBoxHandle.Top or UvBoxHandle.TopLeft or UvBoxHandle.TopRight => -1, UvBoxHandle.Bottom or UvBoxHandle.BottomLeft or UvBoxHandle.BottomRight => 1, _ => 0 };
            if (directionX == 0 && directionY == 0)
                return UvAffine.Identity;

            var center = Center;
            var anchor = new Vector2(
                fromCenter ? center.X : directionX < 0 ? Max.X : Min.X,
                fromCenter ? center.Y : directionY < 0 ? Max.Y : Min.Y);

            var scaleX = directionX == 0 ? 1f : Ratio(currentUv.X - anchor.X, startUv.X - anchor.X);
            var scaleY = directionY == 0 ? 1f : Ratio(currentUv.Y - anchor.Y, startUv.Y - anchor.Y);

            if (uniform && directionX != 0 && directionY != 0)
            {
                var factor = MathF.Abs(scaleX - 1) >= MathF.Abs(scaleY - 1) ? scaleX : scaleY;
                scaleX = factor;
                scaleY = factor;
            }

            return UvAffine.ScaleAbout(anchor, scaleX, scaleY);
        }

        /// <summary>The rotation around the centre of the box for dragging the rotate handle from <paramref name="startUv"/> to <paramref name="currentUv"/>.</summary>
        public UvAffine Rotate(Vector2 startUv, Vector2 currentUv, bool snap)
        {
            var center = Center;
            var from = startUv - center;
            var to = currentUv - center;
            if (from.LengthSquared() < Epsilon * Epsilon || to.LengthSquared() < Epsilon * Epsilon)
                return UvAffine.Identity;

            var angle = MathF.Atan2(to.Y, to.X) - MathF.Atan2(from.Y, from.X);
            if (snap)
            {
                var step = MathF.PI / 12;
                angle = MathF.Round(angle / step) * step;
            }

            return UvAffine.RotateAbout(center, angle);
        }

        private static float Ratio(float current, float start) => MathF.Abs(start) < Epsilon ? 1f : current / start;
    }
}
