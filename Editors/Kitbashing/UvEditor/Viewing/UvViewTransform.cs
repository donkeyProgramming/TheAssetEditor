using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.UvEditor.Viewing
{
    /// <summary>
    /// Maps UV space to canvas pixels. V grows downwards, like the rows of a texture image, so (0, 0) is the top left corner of the texture.
    /// </summary>
    public sealed class UvViewTransform
    {
        public const float MinZoom = 1f;
        public const float MaxZoom = 200_000f;

        /// <summary>Pixels per UV unit.</summary>
        public float Zoom { get; private set; } = 100f;

        /// <summary>Canvas position of UV (0, 0).</summary>
        public Vector2 Origin { get; private set; }

        public Vector2 ViewSize { get; private set; }

        public Vector2 ToScreen(Vector2 uv) => Origin + uv * Zoom;

        public Vector2 ToUv(Vector2 screen) => (screen - Origin) / Zoom;

        public void Resize(Vector2 size) => ViewSize = size;

        public void Pan(Vector2 deltaPixels) => Origin += deltaPixels;

        /// <summary>Zooms by <paramref name="factor"/> and keeps the UV position under <paramref name="screen"/> where it is.</summary>
        public void ZoomAt(Vector2 screen, float factor)
        {
            if (!float.IsFinite(factor) || factor <= 0)
                return;

            var uv = ToUv(screen);
            Zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
            Origin = screen - uv * Zoom;
        }

        /// <summary>Centres the UV rectangle and scales it to fill the view. Does nothing while the view has no size.</summary>
        public void Fit(Vector2 minUv, Vector2 maxUv, float marginPixels = 24f)
        {
            var available = ViewSize - new Vector2(marginPixels * 2);
            if (available.X <= 0 || available.Y <= 0)
                return;

            var size = Vector2.Max(maxUv - minUv, new Vector2(1e-6f));
            Zoom = Math.Clamp(MathF.Min(available.X / size.X, available.Y / size.Y), MinZoom, MaxZoom);
            Origin = ViewSize / 2 - (minUv + size / 2) * Zoom;
        }

        public void FitUnitSquare() => Fit(Vector2.Zero, Vector2.One);

        /// <summary>
        /// The rectangle that holds the unit square and every position. Positions outside 0..1 are kept as they are; the unit square only stays in view as the reference of the texture. Positions that are not finite are skipped.
        /// </summary>
        public static (Vector2 Min, Vector2 Max) ContentBounds(IEnumerable<Vector2> positions)
        {
            var min = Vector2.Zero;
            var max = Vector2.One;
            foreach (var position in positions)
            {
                if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
                    continue;

                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position);
            }

            return (min, max);
        }

        public void FitContent(IEnumerable<Vector2> positions)
        {
            var (min, max) = ContentBounds(positions);
            Fit(min, max);
        }
    }
}
