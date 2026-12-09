using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Rendering.RenderItems;
using GameWorld.Core.Services;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Editors.KitbasherEditor.Interactions
{
    internal sealed class KitbashOverlayRenderer : IDisposable
    {
        private readonly RenderEngineComponent _render;
        private readonly IGraphicsResourceCreator _resources;
        private readonly GraphicsDevice _device;
        private readonly Texture2D _pixel;
        private readonly BasicEffect _effect;
        private readonly RasterizerState _scissor;

        internal KitbashOverlayRenderer(RenderEngineComponent render, IGraphicsResourceCreator resources, IDeviceResolver device)
        {
            _render = render;
            _resources = resources;
            _device = device.Device;
            _pixel = resources.CreateTexture2D(1, 1);
            _pixel.SetData(new[] { Color.White });
            _effect = resources.CreateBasicEffect();
            _effect.VertexColorEnabled = true;
            _scissor = resources.CreateRasterizerState(new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true });
        }

        internal void Draw(KitbashOverlayBuilder overlay, ViewportMetrics metrics, ViewportCameraFrame camera)
        {
            var viewport = _device.Viewport;
            var blend = _device.BlendState;
            var depth = _device.DepthStencilState;
            var rasterizer = _device.RasterizerState;
            var scissor = _device.ScissorRectangle;
            var sampler = _device.SamplerStates[0];
            try
            {
                _device.Viewport = metrics.RenderViewport;
                _device.BlendState = BlendState.NonPremultiplied;
                _device.DepthStencilState = DepthStencilState.None;
                _device.RasterizerState = RasterizerState.CullNone;
                _effect.View = camera.View;
                _effect.Projection = camera.Projection;

                DrawWorld(overlay.ForegroundTriangles, PrimitiveType.TriangleList, 3);
                DrawWorld(overlay.ForegroundLines, PrimitiveType.LineList, 2);

                _device.Viewport = viewport;
                _device.ScissorRectangle = Rectangle.Intersect(viewport.Bounds, metrics.RenderViewport.Bounds);
                DrawScreen(overlay, metrics, camera, new Vector2(viewport.X, viewport.Y));
            }
            finally
            {
                _device.Viewport = viewport;
                _device.BlendState = blend;
                _device.DepthStencilState = depth;
                _device.RasterizerState = rasterizer;
                _device.ScissorRectangle = scissor;
                _device.SamplerStates[0] = sampler;
            }
        }

        private void DrawWorld(List<VertexPositionColor> vertices, PrimitiveType primitive, int stride)
        {
            if (vertices.Count == 0)
                return;
            var data = vertices.ToArray();
            foreach (var pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(primitive, data, 0, vertices.Count / stride);
            }
        }

        private void DrawScreen(KitbashOverlayBuilder overlay, ViewportMetrics metrics, ViewportCameraFrame camera, Vector2 origin)
        {
            var sprite = _render.CommonSpriteBatch;
            var viewProjection = camera.View * camera.Projection;
            var scale = metrics.RenderViewport.Width / metrics.LogicalSize.X;
            Vector2 ToPixels(Vector2 logical) => metrics.ToRenderPixels(logical) - origin;
            sprite.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, _scissor);
            try
            {
                foreach (var (point, color) in overlay.ForegroundPoints)
                {
                    if (KitbashProjection.TryProject(point, viewProjection, metrics, out var screen))
                    {
                        var center = ToPixels(new Vector2(screen.X, screen.Y));
                        var size = Math.Clamp(6 * scale, 1, 64);
                        sprite.Draw(_pixel, center, null, color, 0, new Vector2(0.5f), new Vector2(size), SpriteEffects.None, 0);
                    }
                }

                foreach (var line in overlay.ScreenLines)
                    DrawLine(sprite, ToPixels(line.Start), ToPixels(line.End), line.Color, line.Thickness * scale);
                foreach (var circle in overlay.ScreenCircles)
                {
                    var segments = Math.Clamp((int)MathF.Ceiling(circle.Radius / 2), 16, 128);
                    var start = ToPixels(circle.Center + new Vector2(circle.Radius, 0));
                    for (var i = 1; i <= segments; i++)
                    {
                        var angle = MathHelper.TwoPi * i / segments;
                        var end = ToPixels(circle.Center + circle.Radius * new Vector2(MathF.Cos(angle), MathF.Sin(angle)));
                        DrawLine(sprite, start, end, circle.Color, circle.Thickness * scale);
                        start = end;
                    }
                }

                var font = _render.DefaultFont;
                foreach (var (position, text, color) in overlay.ScreenText)
                {
                    var supported = FontRenderItem.GetSupportedText(font, text);
                    sprite.DrawString(font, supported, ToPixels(position), color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
                }
            }
            finally { sprite.End(); }
        }

        private void DrawLine(SpriteBatch sprite, Vector2 start, Vector2 end, Color color, float thickness)
        {
            var delta = end - start;
            var length = delta.Length();
            if (float.IsFinite(length) && length > 0)
                sprite.Draw(_pixel, start, null, color, MathF.Atan2(delta.Y, delta.X),
                    new Vector2(0, 0.5f), new Vector2(length, Math.Clamp(thickness, 1, 256)), SpriteEffects.None, 0);
        }

        public void Dispose()
        {
            _resources.DisposeTracked(_pixel);
            _resources.DisposeTracked(_effect);
            _resources.DisposeTracked(_scissor);
        }
    }
}
