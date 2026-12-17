using GameWorld.Core.Animation;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;
using Shared.GameFormats.RigidModel;

namespace Editors.KitbasherEditor.Commands
{
    public class CreateAnimatedMeshPoseCommand : IAeUndoCommandCommand
    {
        List<MeshObject> _originalGeometries;

        List<Rmv2MeshNode> _meshNodes;
        AnimationFrame _frame;
        bool _convertToStaticFrame;

        public string HintText { get => "Created static mesh from animation"; }
        public bool IsMutation => _meshNodes.Any(SceneNodeHelper.IsPartOfEditableModel);

        public void Configure(List<Rmv2MeshNode> meshNodes, AnimationFrame frame, bool convertToStaticFrame = false)
        {
            _meshNodes = new List<Rmv2MeshNode>(meshNodes);
            _frame = frame;
            _convertToStaticFrame = convertToStaticFrame;
        }


        public void Execute()
        {
            _originalGeometries = new List<MeshObject>();
            // Clone geometry for undo, but release GPU resources immediately - the backup
            // only needs CPU-side vertex/index data. GPU buffers are rebuilt lazily on Undo.
            foreach (var node in _meshNodes)
            {
                var clone = node.Geometry.Clone();
                clone.RemoveGraphicsCardResources();
                _originalGeometries.Add(clone);
            }

            foreach (var node in _meshNodes)
            {
                var meshHelper = new MeshAnimationHelper(node, Matrix.Identity);

                for (var i = 0; i < node.Geometry.VertexCount(); i++)
                {
                    var vert = meshHelper.GetVertexTransform(_frame, i);
                    node.Geometry.TransformVertex(i, vert);
                }

                if (_convertToStaticFrame)
                {
                    node.Geometry.ChangeVertexType(UiVertexFormat.Static);
                    node.Geometry.UpdateSkeletonName(string.Empty);
                }

                node.Geometry.RebuildVertexBuffer();
            }
        }

        public void Undo()
        {
            for (var i = 0; i < _meshNodes.Count; i++)
            {
                _meshNodes[i].Geometry.RemoveGraphicsCardResources();
                _meshNodes[i].Geometry = _originalGeometries[i];
                _meshNodes[i].Geometry.EnsureGraphicsResourcesCreated();
            }
        }
    }
}
