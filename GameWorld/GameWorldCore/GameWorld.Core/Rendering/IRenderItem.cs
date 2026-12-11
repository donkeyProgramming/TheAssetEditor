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

    /// <summary>A transparent render item that also lights the scene</summary>
    public interface ILightSource
    {
        IEnumerable<PointLight> Lights();

        /// <summary>Draws what the lights of every source, <see cref="CommonShaderParameters.PointLights"/>, put on the ground.
        /// Called on one source, once, before the transparent items are drawn.</summary>
        void DrawGroundLight(GraphicsDevice device, CommonShaderParameters parameters);
    }
}
