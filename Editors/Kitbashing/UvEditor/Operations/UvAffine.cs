using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.UvEditor.Operations
{
    /// <summary>A 2D affine transform of UV positions: x' = M11 x + M12 y + Tx, y' = M21 x + M22 y + Ty.</summary>
    public readonly record struct UvAffine(float M11, float M12, float M21, float M22, float Tx, float Ty)
    {
        public static UvAffine Identity { get; } = new(1, 0, 0, 1, 0, 0);

        public bool IsIdentity => this == Identity;

        public bool IsFinite => float.IsFinite(M11) && float.IsFinite(M12) && float.IsFinite(M21) && float.IsFinite(M22) && float.IsFinite(Tx) && float.IsFinite(Ty);

        public Vector2 Apply(Vector2 uv) => new(M11 * uv.X + M12 * uv.Y + Tx, M21 * uv.X + M22 * uv.Y + Ty);

        public static UvAffine Translation(Vector2 delta) => new(1, 0, 0, 1, delta.X, delta.Y);

        /// <summary>Scales by (<paramref name="scaleX"/>, <paramref name="scaleY"/>) around <paramref name="pivot"/>, which stays where it is.</summary>
        public static UvAffine ScaleAbout(Vector2 pivot, float scaleX, float scaleY) =>
            new(scaleX, 0, 0, scaleY, pivot.X - scaleX * pivot.X, pivot.Y - scaleY * pivot.Y);

        /// <summary>Rotates by <paramref name="radians"/> around <paramref name="pivot"/>. UV space has V going down, so a positive angle turns clockwise on screen.</summary>
        public static UvAffine RotateAbout(Vector2 pivot, float radians)
        {
            var cos = MathF.Cos(radians);
            var sin = MathF.Sin(radians);
            return new UvAffine(cos, -sin, sin, cos,
                pivot.X - (cos * pivot.X - sin * pivot.Y),
                pivot.Y - (sin * pivot.X + cos * pivot.Y));
        }
    }
}
