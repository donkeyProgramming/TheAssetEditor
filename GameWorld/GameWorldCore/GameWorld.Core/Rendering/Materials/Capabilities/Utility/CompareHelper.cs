using Microsoft.Xna.Framework;

namespace GameWorld.Core.Rendering.Materials.Capabilities.Utility
{
    public static class CompareHelper
    {
        public const float FloatComparisonTolerance = 0.001f;

        /// <summary>Floats and vectors are equal within <see cref="FloatComparisonTolerance"/>, textures when their paths are the same.
        /// Everything else is compared with <see cref="object.Equals(object?)"/>.</summary>
        public static (bool Result, string Message) Compare(object self, object other, string attributeName)
        {
            var equal = (self, other) switch
            {
                (float a, float b) => Close(a, b),
                (Vector2 a, Vector2 b) => Close(a.X, b.X) && Close(a.Y, b.Y),
                (Vector3 a, Vector3 b) => Close(a.X, b.X) && Close(a.Y, b.Y) && Close(a.Z, b.Z),
                (Vector4 a, Vector4 b) => Close(a.X, b.X) && Close(a.Y, b.Y) && Close(a.Z, b.Z) && Close(a.W, b.W),
                (TextureInput a, TextureInput b) => a.TexturePath == b.TexturePath,
                _ => self.Equals(other),
            };

            return equal ? (true, "") : (false, $"{attributeName} - Different values ({self} vs {other})");
        }

        static bool Close(float a, float b) => Math.Abs(a - b) <= FloatComparisonTolerance;
    }
}
