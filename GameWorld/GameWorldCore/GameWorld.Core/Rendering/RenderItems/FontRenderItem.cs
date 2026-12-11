using System.Runtime.CompilerServices;
using System.Text;
using GameWorld.Core.Components.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering.RenderItems
{
    internal class FontRenderItem : IRenderItem
    {
        private static readonly ConditionalWeakTable<SpriteFont, HashSet<char>> SupportedCharacters = new();
        private readonly RenderEngineComponent _renderEngineComponent;
        private readonly string _text;
        private readonly Vector2 _position;
        private readonly Color _color;

        public FontRenderItem(RenderEngineComponent resourceLibrary, string text, Vector2 position, Color color)
        {
            _renderEngineComponent = resourceLibrary;
            _text = text;
            _position = position;
            _color = color;
        }

        public void Draw(GraphicsDevice device, CommonShaderParameters parameters, RenderingTechnique renderingTechnique)
        {
            var font = _renderEngineComponent.DefaultFont;
            _renderEngineComponent.CommonSpriteBatch.DrawString(font, GetSupportedText(font, _text), _position, _color);
        }

        internal static string GetSupportedText(SpriteFont font, string text)
        {
            var characters = SupportedCharacters.GetValue(font, static current => new HashSet<char>(current.Characters));
            StringBuilder? safeText = null;
            char? replacement = null;
            for (var i = 0; i < text.Length; i++)
            {
                var value = text[i];
                if (value is '\n' or '\r' || characters.Contains(value))
                {
                    safeText?.Append(value);
                    continue;
                }

                if (safeText == null)
                {
                    safeText = new StringBuilder(text.Length).Append(text, 0, i);
                    replacement = characters.Contains('?') ? '?' :
                        characters.Contains(' ') ? ' ' :
                        font.DefaultCharacter is { } fallback && characters.Contains(fallback) ? fallback : null;
                }

                if (replacement is { } glyph)
                    safeText.Append(glyph);
                if (char.IsHighSurrogate(value) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    i++;
            }

            return safeText?.ToString() ?? text;
        }
    }
}
