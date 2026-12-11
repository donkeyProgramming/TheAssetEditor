using GameWorld.Core.Rendering.Geometry;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering.RenderItems
{
    public class VertexRenderItem : IRenderItem
    {
        public VertexInstanceMesh VertexRenderer { get; set; }

        public MeshObject Geometry { get; set; }
        public Matrix ModelMatrix { get; set; } = Matrix.Identity;
        /// <summary>How selected each vertex is, 0 to 1.</summary>
        public IReadOnlyList<float> VertexWeights { get; set; }

        const float CameraFovRadians = MathHelper.PiOver4;

        public void Draw(GraphicsDevice device, CommonShaderParameters parameters, RenderingTechnique renderingTechnique)
        {
            if (renderingTechnique != RenderingTechnique.Normal)
                return;

            var viewportHeight = parameters.ViewportHeight > 0 ? parameters.ViewportHeight : device.Viewport.Height;

            VertexRenderer.Update(
                Geometry,
                ModelMatrix,
                parameters.CameraPosition,
                CameraFovRadians,
                viewportHeight,
                VertexWeights);

            VertexRenderer.Draw(parameters.View, parameters.Projection, parameters.CameraPosition, device);
        }
    }
}
