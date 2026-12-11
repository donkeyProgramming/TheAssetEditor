using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering
{
    /// <summary>The batch and font the 2D render items draw with. Both exist only once the render engine is initialised,
    /// so ask for them at draw time.</summary>
    public interface ISpriteResources
    {
        SpriteBatch CommonSpriteBatch { get; }
        SpriteFont DefaultFont { get; }
    }
}
