using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering.RenderItems
{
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
