using GameWorld.Core.Animation;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Components
{
    /// <summary>Vertex transforms for the current rendered frame, including parent transforms and skinning.</summary>
    public readonly struct RenderedMeshPose
    {
        internal readonly ISelectable Node;
        private readonly MeshAnimationHelper? _skinning;
        private readonly AnimationFrame? _frame;

        public RenderedMeshPose(ISelectable node) : this(node, SceneManager.GetRenderWorldMatrix(node)) { }

        internal RenderedMeshPose(ISelectable node, Matrix world)
        {
            Node = node;
            World = world;
            if (node is Rmv2MeshNode mesh && mesh.GetRenderedSkinningFrame() is { } frame)
            {
                _frame = frame;
                _skinning = new MeshAnimationHelper(mesh, world);
            }
        }

        public Matrix World { get; }

        private Matrix GetLocalToWorld(int index) => _skinning != null && _frame != null
            ? _skinning.GetVertexTransform(_frame, index)
            : World;

        internal Vector3 GetWorldVertex(int index) =>
            Vector3.Transform(Node.Geometry.GetVertexById(index), GetLocalToWorld(index));

        // The vertex shader blends homogeneous positions. Perspective division cancels the weight sum.
        public Matrix GetAffineLocalToWorld(int index)
        {
            var transform = GetLocalToWorld(index);
            return transform.M44 == 1 ? transform : transform * (1 / transform.M44);
        }

        public Vector3 GetProjectedWorldVertex(int index) =>
            Vector3.Transform(Node.Geometry.GetVertexById(index), GetAffineLocalToWorld(index));
    }
}
