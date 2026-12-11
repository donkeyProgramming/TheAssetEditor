using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering
{
    public enum RenderBuckedId
    {
        Normal,
        Wireframe,
        Selection,
        Font,
        Texture2D,
        Grid,
        Transparent,
    }

    public enum RenderingTechnique
    {
        Normal,
        Emissive,
        /// <summary>The view depth of what is drawn, for soft particles to fade against; drawn only by what supports it.</summary>
        Depth,
    }

    public interface IRenderItem
    {
        void Draw(GraphicsDevice device, CommonShaderParameters parameters, RenderingTechnique renderingTechnique);
    }
}
