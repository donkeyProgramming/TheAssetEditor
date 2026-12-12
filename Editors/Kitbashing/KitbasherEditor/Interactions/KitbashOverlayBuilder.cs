using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Editors.KitbasherEditor.Interactions
{
    public sealed class KitbashOverlayBuilder
    {
        internal readonly List<VertexPositionColor> WorldLines = [];
        internal readonly List<VertexPositionColor> ForegroundLines = [];
        internal readonly List<VertexPositionColor> ForegroundTriangles = [];
        internal readonly List<(Vector3 Position, Color Color)> ForegroundPoints = [];
        internal readonly List<ScreenLine> ScreenLines = [];
        internal readonly List<ScreenCircle> ScreenCircles = [];
        internal readonly List<(Vector2 Position, string Text, Color Color)> ScreenText = [];
        private bool _sealed;

        internal void Seal() => _sealed = true;

        internal void ClearScreenPrimitives()
        {
            ScreenLines.Clear();
            ScreenCircles.Clear();
            ScreenText.Clear();
        }

        internal Color? ThroughSelectionColor { get; private set; }
        internal bool HasForeground => ForegroundLines.Count + ForegroundTriangles.Count + ForegroundPoints.Count +
            ScreenLines.Count + ScreenCircles.Count + ScreenText.Count != 0;

        public void AddWorldLine(Vector3 start, Vector3 end, Color color, bool throughGeometry = false)
        {
            if (_sealed || !Finite(start) || !Finite(end))
                return;
            var lines = throughGeometry ? ForegroundLines : WorldLines;
            lines.Add(new VertexPositionColor(start, color));
            lines.Add(new VertexPositionColor(end, color));
        }

        public void AddScreenLine(Vector2 start, Vector2 end, Color color, float thickness = 1)
        {
            if (!_sealed && Finite(start) && Finite(end) && ValidSize(thickness))
                ScreenLines.Add(new ScreenLine(start, end, color, thickness));
        }

        public void AddScreenCircle(Vector2 center, float radius, Color color, float thickness = 1)
        {
            if (!_sealed && Finite(center) && ValidSize(radius) && ValidSize(thickness))
                ScreenCircles.Add(new ScreenCircle(center, radius, color, thickness));
        }

        public void AddScreenText(Vector2 position, string text, Color color)
        {
            if (!_sealed && Finite(position) && !string.IsNullOrEmpty(text))
                ScreenText.Add((position, text, color));
        }

        public void HighlightSelectionThroughGeometry(Color color)
        {
            if (!_sealed)
                ThroughSelectionColor = color;
        }

        internal static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
        private static bool Finite(Vector2 v) => MathF.Abs(v.X) <= 1e6f && MathF.Abs(v.Y) <= 1e6f;
        private static bool ValidSize(float size) => size > 0 && size <= 1e5f;

        internal readonly record struct ScreenLine(Vector2 Start, Vector2 End, Color Color, float Thickness);
        internal readonly record struct ScreenCircle(Vector2 Center, float Radius, Color Color, float Thickness);
    }
}
