using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering
{
    public static class SpriteFontExtensions
    {
        private static readonly ConditionalWeakTable<SpriteFont, HashSet<char>> SupportedCharacters = new();

        /// <summary>Returns text safe to measure and draw with this font, reusing the original string when possible.</summary>
        public static string GetSupportedText(this SpriteFont font, string text)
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
