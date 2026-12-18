using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering.RenderItems
{
    internal static class ScreenText
    {
        /// <summary>Where a short-lived message goes: the bottom left corner. The top left has the frame rate and the
        /// scene statistics, the top right the axis gizmo and the bottom right the graphics resource counts.</summary>
        public static Vector2 MessagePosition(ISpriteResources sprites, Viewport viewport, string text)
        {
            var font = sprites.DefaultFont;
            var size = font.MeasureString(font.GetSupportedText(text));
            return new Vector2(5, viewport.Height - size.Y - 5);
        }
    }

    internal class FontRenderItem : IRenderItem
    {
        private readonly ISpriteResources _sprites;
        private readonly string _text;
        private readonly Vector2 _position;
        private readonly Color _color;

        public FontRenderItem(ISpriteResources sprites, string text, Vector2 position, Color color)
        {
            _sprites = sprites;
            _text = text;
            _position = position;
            _color = color;
        }

        public void Draw(GraphicsDevice device, CommonShaderParameters parameters, RenderingTechnique renderingTechnique)
        {
            var font = _sprites.DefaultFont;
            _sprites.CommonSpriteBatch.DrawString(font, font.GetSupportedText(_text), _position, _color);
        }
    }
}
