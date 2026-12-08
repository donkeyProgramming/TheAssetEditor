using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Animation
{
    public class MeshAnimationHelper
    {
        Rmv2MeshNode _mesh;
        Matrix _worldTransform;
        public MeshAnimationHelper(Rmv2MeshNode mesh, Matrix worldTransform)
        {
            _mesh = mesh;
            _worldTransform = worldTransform;
        }

        public Matrix GetVertexTransformWorld(AnimationFrame frame, int vertexId)
        {
            var geo = _mesh.Geometry as MeshObject;
            var vert = geo.GetVertexExtented(vertexId);
            var m = GetVertexTransform(frame, vertexId);
            var finalTransfrom = Matrix.CreateTranslation(new Vector3(vert.Position.X, vert.Position.Y, vert.Position.Z)) * m;
            return finalTransfrom;
        }

        public Matrix GetVertexTransform(AnimationFrame frame, int vertexId)
        {
            var geo = _mesh.Geometry as MeshObject;
            var vert = geo.GetVertexExtented(vertexId);

            ReadOnlySpan<int> blendIndex = [(int)vert.BlendIndices.X, (int)vert.BlendIndices.Y, (int)vert.BlendIndices.Z, (int)vert.BlendIndices.W];
            ReadOnlySpan<float> blendWeight = [vert.BlendWeights.X, vert.BlendWeights.Y, vert.BlendWeights.Z, vert.BlendWeights.W];

            var transformSum = new Matrix();
            var weightCount = geo.WeightCount;
            for (var i = 0; i < weightCount; i++)
            {
                if (blendWeight[i] == 0)
                    continue;
                var index = blendIndex[i];
                var simpleMatrix = (uint)index < (uint)Math.Min(frame.BoneTransforms.Count, Rmv2MeshNode.ShaderBoneCount)
                    ? frame.BoneTransforms[index].WorldTransform
                    : Matrix.Identity;
                transformSum += simpleMatrix * blendWeight[i];
            }

            var result = transformSum * _worldTransform;
            return result;
        }
    }
}
