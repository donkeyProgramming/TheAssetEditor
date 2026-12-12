using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering.RenderItems
{
    public class WorldTextRenderItem : IRenderItem
    {
        Vector3 _pos;
        private readonly Color _color;
        readonly ISpriteResources _sprites;
        readonly string _text;
        public Matrix ModelMatrix { get; set; } = Matrix.Identity;

        public WorldTextRenderItem(ISpriteResources sprites, string text, Vector3 pos)
        {
            _sprites = sprites;
            _text = text;
            _pos = pos;
            _color = Color.Red;
        }

        public WorldTextRenderItem(ISpriteResources sprites, string text, Vector3 pos, Color color)
        {
            _sprites = sprites;
            _text = text;
            _pos = pos;
            _color = color;
        }

        public void Draw(GraphicsDevice device, CommonShaderParameters parameters, RenderingTechnique renderingTechnique)
        {
            float x = 1;

            var font = _sprites.DefaultFont;
            var text = font.GetSupportedText(_text);
            var measure = font.MeasureString(text);
            var viewport = device.Viewport;

            var position2d = viewport.Project(_pos, parameters.Projection, parameters.View, ModelMatrix);
            var centeredPosition = new Vector2(position2d.X - measure.X / 2, position2d.Y - measure.Y / 2);
            var scale = 1.0f / (_pos - parameters.CameraPosition).Length();

            x = 0;
            _sprites.CommonSpriteBatch.DrawString(font, text, centeredPosition + new Vector2(measure.X * 0.5f, measure.Y * 0.5f), _color, x, new Vector2(measure.X * 0.5f, measure.Y * 0.5f), scale * 5, SpriteEffects.None, 0.99f);
            x += 0.05f;
        }
    }
}
