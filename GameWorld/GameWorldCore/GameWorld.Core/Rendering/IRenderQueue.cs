using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering
{
    /// <summary>What a drawable adds its items to every frame. RenderEngineComponent is the app's.</summary>
    public interface IRenderQueue
    {
        void AddRenderItem(RenderBuckedId id, IRenderItem item);
        /// <summary>World space; every two vertices are a line.</summary>
        void AddRenderLines(VertexPositionColor[] lineVertices);
    }
}
