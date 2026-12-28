namespace Editors.KitbasherEditor.UvEditor.Viewing
{
    /// <summary>A grid line at a UV position. Major lines sit on whole UV units, which are the borders of the texture and its tiles.</summary>
    public readonly record struct UvGridLine(float Position, bool IsMajor);

    public sealed record UvGridLines(float Step, IReadOnlyList<UvGridLine> Vertical, IReadOnlyList<UvGridLine> Horizontal);

    public static class UvGrid
    {
        private const int MaxLinesPerAxis = 500;
        private static readonly float[] Steps = [0.001f, 0.005f, 0.01f, 0.05f, 0.1f, 0.5f, 1f, 5f, 10f, 50f, 100f];

        /// <summary>The smallest step whose lines are at least <paramref name="minPixels"/> apart.</summary>
        public static float StepFor(float zoom, float minPixels = 32f)
        {
            foreach (var step in Steps)
            {
                if (step * zoom >= minPixels)
                    return step;
            }

            return Steps[^1];
        }

        /// <summary>The lines that cross the visible part of the view. Vertical lines are at U positions and horizontal lines at V positions.</summary>
        public static UvGridLines Lines(UvViewTransform view, float minPixels = 32f)
        {
            var step = StepFor(view.Zoom, minPixels);
            var min = view.ToUv(Microsoft.Xna.Framework.Vector2.Zero);
            var max = view.ToUv(view.ViewSize);
            return new UvGridLines(step, Axis(min.X, max.X, step), Axis(min.Y, max.Y, step));
        }

        private static List<UvGridLine> Axis(float min, float max, float step)
        {
            var result = new List<UvGridLine>();
            if (!float.IsFinite(min) || !float.IsFinite(max) || max < min)
                return result;

            var first = (long)Math.Ceiling(min / (double)step);
            var last = (long)Math.Floor(max / (double)step);
            if (last - first + 1 > MaxLinesPerAxis)
                return result;

            for (var k = first; k <= last; k++)
            {
                var position = (float)(k * (double)step);
                result.Add(new UvGridLine(position, Math.Abs(position - MathF.Round(position)) < 1e-4f));
            }

            return result;
        }
    }
}
