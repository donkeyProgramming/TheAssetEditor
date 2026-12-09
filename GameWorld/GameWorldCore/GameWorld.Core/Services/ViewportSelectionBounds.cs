using GameWorld.Core.Animation;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Services
{
    internal static class ViewportSelectionBounds
    {
        internal static bool TryGet(ISelectionState selection, out BoundingBox bounds)
        {
            if (selection is ObjectSelectionState)
                return TryGet(selection.SelectedObjects(), out bounds);

            var range = new BoundsAccumulator();
            if (selection.GetSingleSelectedObject() is { Geometry: not null } node)
            {
                var world = SceneManager.GetRenderWorldMatrix(node);
                if (selection is BoneSelectionState bone && node is Rmv2MeshNode mesh && bone.Skeleton != null)
                {
                    var frame = mesh.AnimationPlayer?.GetCurrentAnimationFrame();
                    foreach (var index in bone.SelectedBones)
                    {
                        if ((uint)index >= (uint)bone.Skeleton.BoneCount)
                            continue;
                        var transform = frame != null && index < frame.BoneTransforms.Count
                            ? frame.GetSkeletonAnimatedWorld(bone.Skeleton, index)
                            : bone.Skeleton.GetWorldTransform(index);
                        range.Include(Vector3.Transform(transform.Translation, world));
                    }
                }
                else
                {
                    var pose = new MeshPose(node, world);
                    if (selection is VertexSelectionState vertex)
                    {
                        foreach (var index in vertex.SelectedVertices)
                            IncludeVertex(ref range, pose, index);
                    }
                    else if (selection is EdgeSelectionState edge)
                    {
                        foreach (var item in edge.SelectedEdges)
                        {
                            if ((uint)item.MinVertexIndex < (uint)node.Geometry.VertexArray.Length)
                                range.Include(pose.GetProjectedWorldVertex(item.MinVertexIndex));
                            if ((uint)item.MaxVertexIndex < (uint)node.Geometry.VertexArray.Length)
                                range.Include(pose.GetProjectedWorldVertex(item.MaxVertexIndex));
                        }
                    }
                    else if (selection is FaceSelectionState face)
                    {
                        foreach (var index in face.SelectedFaces)
                        {
                            if (index < 0 || index > node.Geometry.GetIndexCount() - 3)
                                continue;
                            for (var i = 0; i < 3; i++)
                                IncludeVertex(ref range, pose, node.Geometry.GetIndex(index + i));
                        }
                    }
                }
            }
            return range.TryGetBounds(out bounds);
        }

        internal static bool TryGet(IEnumerable<ISelectable> nodes, out BoundingBox bounds)
        {
            var range = new BoundsAccumulator();
            foreach (var node in nodes)
            {
                if (node?.Geometry == null)
                    continue;
                var pose = new MeshPose(node, SceneManager.GetRenderWorldMatrix(node));
                for (var index = 0; index < node.Geometry.VertexArray.Length; index++)
                    IncludeVertex(ref range, pose, index);
            }
            return range.TryGetBounds(out bounds);
        }

        private static void IncludeVertex(ref BoundsAccumulator range, in MeshPose pose, int index)
        {
            if ((uint)index < (uint)pose.Node.Geometry.VertexArray.Length)
                range.Include(pose.GetWorldVertex(index));
        }

        internal readonly struct MeshPose
        {
            internal readonly ISelectable Node;
            private readonly Matrix _world;
            private readonly MeshAnimationHelper? _skinning;
            private readonly AnimationFrame? _frame;

            internal MeshPose(ISelectable node, Matrix world)
            {
                Node = node;
                _world = world;
                if (node is Rmv2MeshNode mesh && mesh.GetRenderedSkinningFrame() is { } frame)
                {
                    _frame = frame;
                    _skinning = new MeshAnimationHelper(mesh, world);
                }
            }

            internal Matrix World => _world;

            internal Matrix GetLocalToWorld(int index) => _skinning != null && _frame != null
                ? _skinning.GetVertexTransform(_frame, index)
                : _world;

            internal Vector3 GetWorldVertex(int index) =>
                Vector3.Transform(Node.Geometry.GetVertexById(index), GetLocalToWorld(index));

            // The vertex shader blends homogeneous positions. Perspective division cancels the weight sum.
            internal Matrix GetAffineLocalToWorld(int index)
            {
                var transform = GetLocalToWorld(index);
                return transform.M44 == 1 ? transform : transform * (1 / transform.M44);
            }

            internal Vector3 GetProjectedWorldVertex(int index) =>
                Vector3.Transform(Node.Geometry.GetVertexById(index), GetAffineLocalToWorld(index));
        }

        private struct BoundsAccumulator
        {
            private Vector3 _min;
            private Vector3 _max;
            private bool _hasPoints;

            internal void Include(Vector3 point)
            {
                if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
                    return;
                _min = _hasPoints ? Vector3.Min(_min, point) : point;
                _max = _hasPoints ? Vector3.Max(_max, point) : point;
                _hasPoints = true;
            }

            internal readonly bool TryGetBounds(out BoundingBox bounds)
            {
                bounds = new BoundingBox(_min, _max);
                return _hasPoints;
            }
        }
    }
}
