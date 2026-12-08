using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Components.Rendering
{
    public readonly record struct ViewportCameraState(
        Vector3 LookAt, float Yaw, float Pitch, float Zoom, float OrthoSize,
        ProjectionType ProjectionType, bool UseOrbitUp);

    public readonly record struct ViewportCameraFrame(
        Vector3 Position, Vector3 Forward, Vector3 Right, Vector3 Up, Matrix View, Matrix Projection);

    public readonly record struct ViewportMetrics(Vector2 LogicalSize, Viewport RenderViewport)
    {
        public bool IsValid => float.IsFinite(LogicalSize.X) && float.IsFinite(LogicalSize.Y) &&
            LogicalSize.X > 0 && LogicalSize.Y > 0 && RenderViewport.Width > 0 && RenderViewport.Height > 0;

        public Vector2 ToRenderPixels(Vector2 logicalPosition)
        {
            if (!IsValid)
                return logicalPosition;

            return new Vector2(RenderViewport.X, RenderViewport.Y) + logicalPosition *
                new Vector2(RenderViewport.Width / LogicalSize.X, RenderViewport.Height / LogicalSize.Y);
        }

        public Rectangle ToRenderPixels(Rectangle logicalRectangle)
        {
            var topLeft = ToRenderPixels(new Vector2(logicalRectangle.Left, logicalRectangle.Top));
            var bottomRight = ToRenderPixels(new Vector2(logicalRectangle.Right, logicalRectangle.Bottom));
            var left = (int)MathF.Floor(topLeft.X);
            var top = (int)MathF.Floor(topLeft.Y);
            return new Rectangle(left, top, (int)MathF.Ceiling(bottomRight.X) - left, (int)MathF.Ceiling(bottomRight.Y) - top);
        }
    }
}
