using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.Interactions
{
    public sealed partial class KitbashInteractionHost
    {
        private bool IsCurrent(KitbashInteractionContext context) => !_disposed && !_notifyingInterruption && _interaction != null && ReferenceEquals(_context, context);

        internal bool TryBeginTransform(KitbashInteractionContext context, in KitbashTransformRequest request,
            out IKitbashTransformSession? session)
        {
            session = null;
            if (!IsCurrent(context) || NavigationHasPointer || _transform != null || _selectionSession != null)
                return false;
            var selection = _selection.GetState();
            if (selection == null || !selection.SelectedObjects().All(node => node is Rmv2MeshNode mesh && IsSelectable(mesh)))
                return false;
            _transform = KitbashTransformSession.Begin(_commands, IsAttached, EndTransform, selection, request);
            session = _transform;
            return session != null;
        }

        private void EndTransform()
        {
            _transform = null;
            _lease?.Dispose();
        }

        internal bool TryBeginSelection(KitbashInteractionContext context, out IKitbashSelectionSession? session)
        {
            session = null;
            if (!IsCurrent(context) || NavigationHasPointer || _transform != null || _selectionSession != null)
                return false;
            _selectionSession = new KitbashSelectionSession(this, _selection.GetStateCopy());
            session = _selectionSession;
            return true;
        }

        internal void EndSelection()
        {
            _selectionSession = null;
            _lease?.Dispose();
        }

        internal bool TrySetSelectionMode(KitbashInteractionContext context, GeometrySelectionMode mode)
        {
            if (!IsCurrent(context) || _transform != null || _selectionSession != null)
                return false;
            var before = _selection.GetStateCopy();
            if (before.Mode == mode)
                return false;

            var draft = GetSelection() with { Mode = mode, Indices = null, Edges = null, ActiveEdge = null };
            if (before is EdgeSelectionState edge && mode == GeometrySelectionMode.Vertex)
                draft = draft with { Indices = edge.ToVertexSelection(_selection.VertexSelectionFalloff).SelectedVertices };
            if (!TryCreateSelection(draft, out var after))
                return false;
            ApplySelection(after);
            return RegisterSelection(before, after, "Kitbash selection mode");
        }

        internal bool TryUndo(KitbashInteractionContext context) =>
            IsCurrent(context) && _transform == null && _selectionSession == null && _commands.TryUndo();

        internal bool TryRedo(KitbashInteractionContext context) =>
            IsCurrent(context) && _transform == null && _selectionSession == null && _commands.TryRedo();

        internal bool TryGetSelectionBounds(out BoundingBox bounds) => _focus.TryGetSelectionBounds(out bounds);

        internal bool TryFocusSelection()
        {
            if (_lease != null || !TryGetSelectionBounds(out _))
                return false;
            _focus.FocusSelection();
            return true;
        }

        internal KitbashSelectionDraft GetSelection()
        {
            var state = _selection.GetState();
            var meshes = Array.AsReadOnly(state.SelectedObjects().OfType<Rmv2MeshNode>().Where(IsAttached).ToArray());
            return state switch
            {
                FaceSelectionState face => new(state.Mode, meshes, Array.AsReadOnly(face.SelectedFaces.ToArray())),
                VertexSelectionState vertex => new(state.Mode, meshes, Array.AsReadOnly(vertex.SelectedVertices.ToArray())),
                EdgeSelectionState edge => new(state.Mode, meshes, Edges: edge.SelectedEdges, ActiveEdge: edge.ActiveEdge),
                _ => new(state.Mode, meshes),
            };
        }

        internal IReadOnlyList<Rmv2MeshNode> GetSelectableMeshes() => _scene.GetEnumeratorConditional(node => node is Rmv2MeshNode)
            .OfType<Rmv2MeshNode>().Where(IsSelectable).ToArray();

        internal bool TryGetMeshPose(out KitbashMeshPose pose) =>
            TryGetMeshPose(_selection.GetState().GetSingleSelectedObject() as Rmv2MeshNode, out pose);

        internal bool TryGetMeshPose(Rmv2MeshNode? mesh, out KitbashMeshPose pose)
        {
            pose = null!;
            if (!TryGetMeshPoseSource(mesh, out var source, out var geometry))
                return false;

            var vertices = new Vector3[geometry.VertexCount()];
            for (var i = 0; i < vertices.Length; i++)
                vertices[i] = source.GetProjectedWorldVertex(i);
            var topology = GetEdgeTopology(geometry);
            pose = new KitbashMeshPose(source.World, vertices, topology.Indices, topology.Edges);
            return true;
        }

        private bool TryGetMeshPoseSource(Rmv2MeshNode? mesh, out ViewportSelectionBounds.MeshPose pose, out MeshObject geometry)
        {
            if (mesh?.Geometry is not { } source || !IsAttached(mesh))
            {
                pose = default;
                geometry = null!;
                return false;
            }

            pose = new ViewportSelectionBounds.MeshPose(mesh, SceneManager.GetRenderWorldMatrix(mesh));
            geometry = source;
            return true;
        }

        internal bool TryCreateSelection(in KitbashSelectionDraft draft, out ISelectionState state)
        {
            state = new ObjectSelectionState();
            var meshes = (draft.Meshes ?? []).Distinct().ToArray();
            if (meshes.Any(mesh => !IsSelectable(mesh)))
                return false;
            if (draft.Mode == GeometrySelectionMode.Object)
            {
                ((ObjectSelectionState)state).ModifySelection(meshes, onlyRemove: false);
                return true;
            }
            if (meshes is not [var mesh] || !mesh.IsEditable)
                return false;
            var geometry = mesh.Geometry;
            var indices = draft.Indices?.Distinct().Order().ToArray() ?? [];
            switch (draft.Mode)
            {
                case GeometrySelectionMode.Vertex when indices.All(index => (uint)index < (uint)geometry.VertexCount()):
                    var vertex = new VertexSelectionState(mesh, _selection.VertexSelectionFalloff);
                    vertex.ModifySelection(indices, onlyRemove: false);
                    state = vertex;
                    return true;
                case GeometrySelectionMode.Face when indices.All(index => KitbashTransformSession.IsFace(geometry, index)):
                    state = new FaceSelectionState { RenderObject = mesh, SelectedFaces = indices.ToList() };
                    return true;
                case GeometrySelectionMode.Edge:
                    var edges = draft.Edges?.ToHashSet() ?? [];
                    var edge = new EdgeSelectionState(mesh, edges, draft.ActiveEdge);
                    if (edge.SelectionCount() != edges.Count || (draft.ActiveEdge is { } active && !edges.Contains(active)))
                        return false;
                    state = edge;
                    return true;
                default:
                    return false;
            }
        }

        internal void ApplySelection(ISelectionState state)
        {
            var wasApplying = _applyingSelection;
            _applyingSelection = true;
            try { _selection.SetState(ValidateSelection(state)); }
            finally { _applyingSelection = wasApplying; }
        }

        internal bool RegisterSelection(ISelectionState before, ISelectionState after, string hint) =>
            _commands.TryRegisterApplied(new KitbashSelectionSession.SelectionCommand(this, before.Clone(), after.Clone(), hint),
                !KitbashSelectionSession.SameSelection(before, after));

        private ISelectionState ValidateSelection(ISelectionState state)
        {
            if (state is ObjectSelectionState)
            {
                var result = new ObjectSelectionState();
                result.ModifySelection(state.SelectedObjects().Where(IsAttached), onlyRemove: false);
                return result;
            }
            if (state.GetSingleSelectedObject() is not { Geometry: { } geometry } node || !IsAttached(node))
                return new ObjectSelectionState();
            if (state is FaceSelectionState face)
                return new FaceSelectionState { RenderObject = node,
                    SelectedFaces = face.SelectedFaces.Where(index => KitbashTransformSession.IsFace(geometry, index)).ToList() };
            if (state is VertexSelectionState vertex &&
                (vertex.VertexWeights.Count != geometry.VertexCount() ||
                    vertex.SelectedVertices.Any(index => (uint)index >= (uint)geometry.VertexCount())))
            {
                var result = new VertexSelectionState(node, _selection.VertexSelectionFalloff);
                result.ModifySelection(vertex.SelectedVertices.Where(index => (uint)index < (uint)geometry.VertexCount()), onlyRemove: false);
                return result;
            }
            return state.Clone();
        }

        private ISelectionState RestoreEdgeSelection(EdgeSelectionState edge) => edge.RenderObject.Geometry == null || !IsAttached(edge.RenderObject)
            ? new ObjectSelectionState()
            : _interaction == null ? edge.ToVertexSelection(_selection.VertexSelectionFalloff) : edge.Clone();

        private bool IsSelectable(Rmv2MeshNode mesh)
        {
            if (mesh is not { IsSelectable: true, Geometry: not null } || !IsAttached(mesh))
                return false;

            for (ISceneNode? node = mesh; node != null; node = node.Parent)
                if (!node.IsVisible || node is GroupNode { IsLockable: true, IsSelectable: false })
                    return false;
            return true;
        }

        private bool IsAttached(ISceneNode node)
        {
            while (node.Parent is { } parent)
            {
                if (!parent.Children.Contains(node))
                    return false;
                node = parent;
            }
            return ReferenceEquals(node, _scene.RootNode);
        }
    }
}
