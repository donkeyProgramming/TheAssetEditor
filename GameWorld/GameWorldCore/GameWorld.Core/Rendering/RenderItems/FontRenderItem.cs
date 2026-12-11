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
            _sprites.CommonSpriteBatch.DrawString(_sprites.DefaultFont, _text, _position, _color);
        }
    }
}
