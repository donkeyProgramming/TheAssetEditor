using System.Runtime.CompilerServices;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;
using Shared.GameFormats.RigidModel;

namespace Editors.KitbasherEditor.Interactions
{
    /// <summary>
    /// Host side of <see cref="IKitbashToolLease.TryBeginEdit"/>. Replaces the whole vertex and index arrays of one mesh as a preview, and registers one
    /// before/after snapshot command on commit. Snapshots are private copies: the transform session writes into the live arrays in place,
    /// so the command must never share an array with the mesh. Tools reach it through their lease, not directly.
    /// The service also holds the <see cref="KitbashMeshEdit.ToolState"/> of each mesh, with the arrays it was made for. The command of an edit carries the state from before and after
    /// next to the arrays, so undo and redo restore both in one step, and an edit that changes only the state is still an edit with an undo entry of its own.
    /// </summary>
    public sealed class KitbashMeshEditService(CommandManager commands, SceneManager scene, SelectionManager selection)
    {
        private readonly ConditionalWeakTable<Rmv2MeshNode, ToolStateSlot> _toolStates = new();
        private KitbashMeshEditSession? _active;

        private sealed record ToolStateSlot(object State, MeshState Geometry);

        /// <summary>The state kept for the mesh, but only while the mesh still has the arrays it was kept for. The slot belongs to the mesh instance, so no other mesh can see it.</summary>
        internal object? ToolStateOf(Rmv2MeshNode mesh) =>
            _toolStates.TryGetValue(mesh, out var slot) && mesh.Geometry is { } geometry && slot.Geometry.SameAs(geometry) ? slot.State : null;

        internal void RememberToolState(Rmv2MeshNode mesh, object state)
        {
            if (mesh.Geometry is { } geometry && ToolStateOf(mesh) == null)
                SetToolState(mesh, state, MeshState.Capture(geometry));
        }

        internal void SetToolState(Rmv2MeshNode mesh, object? state, MeshState geometry)
        {
            if (state == null)
                _toolStates.Remove(mesh);
            else
                _toolStates.AddOrUpdate(mesh, new ToolStateSlot(state, geometry));
        }

        /// <summary>Null when the mesh is not editable, not in the scene, has no geometry or no vertices, or when another edit session is open.</summary>
        public IKitbashMeshEditSession? TryBegin(Rmv2MeshNode mesh, string hintText)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            if (_active != null || !mesh.IsEditable || !IsAttached(mesh) ||
                mesh.Geometry is not { } geometry || geometry.GetGeometryContext() == null ||
                geometry.VertexArray.Length == 0 || geometry.VertexArray.Length > RmvMesh.MaxVertexCount)
                return null;

            var hint = string.IsNullOrWhiteSpace(hintText) ? "Kitbash mesh edit" : hintText;
            _active = new KitbashMeshEditSession(this, mesh, geometry, hint);
            return _active;
        }

        internal bool IsAttached(ISceneNode node) => node.IsAttachedTo(scene.RootNode);

        internal bool TryRegister(IRedoableCommand command) => commands.TryRegisterApplied(command, true);

        internal void Finished(KitbashMeshEditSession session)
        {
            if (ReferenceEquals(_active, session))
                _active = null;
        }

        /// <summary>
        /// Puts <paramref name="next"/> into the mesh. The arrays of <paramref name="next"/> become the mesh's live arrays, so pass a copy
        /// when the state is kept elsewhere. On failure the live arrays and buffers from before the call are restored and the failure is rethrown.
        /// </summary>
        internal void Write(Rmv2MeshNode mesh, MeshObject geometry, MeshState previous, MeshState next)
        {
            var attached = IsAttached(mesh) && ReferenceEquals(mesh.Geometry, geometry);
            var liveVertices = geometry.VertexArray;
            var liveIndices = geometry.IndexArray;
            geometry.VertexArray = next.Vertices;
            geometry.IndexArray = next.Indices;
            try
            {
                KitbashMeshBuffers.Refresh(geometry, attached, previous.Vertices, previous.Indices, next.Vertices, next.Indices);
            }
            catch (Exception failure)
            {
                // Put the arrays that were live back, not the snapshot: a snapshot is private to its owner.
                geometry.VertexArray = liveVertices;
                geometry.IndexArray = liveIndices;
                try { KitbashMeshBuffers.Refresh(geometry, attached, next.Vertices, next.Indices, previous.Vertices, previous.Indices); }
                catch (Exception recoveryFailure) { throw new AggregateException(failure, recoveryFailure); }
                throw;
            }

            if (previous.Vertices.Length != next.Vertices.Length)
                CleanUpSelection(mesh, geometry);
        }

        /// <summary>Drops selected vertices, faces and edges of the mesh that no longer exist after the vertex count changed.</summary>
        private void CleanUpSelection(Rmv2MeshNode mesh, MeshObject geometry)
        {
            var count = geometry.VertexCount();
            switch (selection.GetState())
            {
                case VertexSelectionState vertex when ReferenceEquals(vertex.RenderObject, mesh):
                    // The weights list is sized when the state is created, so a count change always needs a new state.
                    var vertexState = new VertexSelectionState(mesh, selection.VertexSelectionFalloff);
                    vertexState.ModifySelection(vertex.SelectedVertices.Where(index => (uint)index < (uint)count), onlyRemove: false);
                    selection.SetState(vertexState);
                    break;

                case FaceSelectionState face when ReferenceEquals(face.RenderObject, mesh):
                    var faces = face.SelectedFaces.Where(offset => KitbashTransformSession.IsFace(geometry, offset)).ToList();
                    if (faces.Count != face.SelectedFaces.Count)
                        selection.SetState(new FaceSelectionState { RenderObject = mesh, SelectedFaces = faces });
                    break;

                case EdgeSelectionState edge when ReferenceEquals(edge.RenderObject, mesh):
                    if (edge.SelectedEdges.Any(item => item.MaxVertexIndex >= count || item.MinVertexIndex >= count))
                    {
                        var objects = new ObjectSelectionState();
                        objects.ModifySelection([mesh], onlyRemove: false);
                        selection.SetState(objects);
                    }
                    break;
            }
        }

        internal static bool IsValid(KitbashMeshEdit? draft)
        {
            if (draft?.Vertices is not { } vertices || draft.Indices is not { } indices ||
                vertices.Length == 0 || vertices.Length > RmvMesh.MaxVertexCount || indices.Length % 3 != 0)
                return false;

            foreach (var index in indices)
                if (index >= vertices.Length)
                    return false;

            foreach (var vertex in vertices)
                if (!Finite(vertex))
                    return false;
            return true;
        }

        private static bool Finite(in VertexPositionNormalTextureCustom vertex) =>
            Finite(vertex.Position) && Finite(vertex.Normal) && Finite(vertex.TextureCoordinate) && Finite(vertex.Tangent) &&
            Finite(vertex.BiNormal) && Finite(vertex.BlendWeights) && Finite(vertex.BlendIndices) &&
            Finite(vertex.TextureCoordinate1) && Finite(vertex.Colour);

        private static bool Finite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);
        private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
        private static bool Finite(Vector4 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
    }

    /// <summary>A private copy of a mesh's vertex and index arrays.</summary>
    internal sealed class MeshState(VertexPositionNormalTextureCustom[] vertices, ushort[] indices)
    {
        internal VertexPositionNormalTextureCustom[] Vertices { get; } = vertices;
        internal ushort[] Indices { get; } = indices;

        internal static MeshState Capture(MeshObject geometry) =>
            new((VertexPositionNormalTextureCustom[])geometry.VertexArray.Clone(), (ushort[])geometry.IndexArray.Clone());

        internal MeshState Clone() => new((VertexPositionNormalTextureCustom[])Vertices.Clone(), (ushort[])Indices.Clone());

        internal bool SameAs(MeshObject geometry) =>
            KitbashMeshBuffers.SameVertices(Vertices, geometry.VertexArray) && Indices.AsSpan().SequenceEqual(geometry.IndexArray);

        internal bool SameAs(MeshState other) =>
            KitbashMeshBuffers.SameVertices(Vertices, other.Vertices) && Indices.AsSpan().SequenceEqual(other.Indices);
    }

    internal sealed class KitbashMeshEditSession : IKitbashMeshEditSession
    {
        private readonly KitbashMeshEditService _service;
        private readonly Rmv2MeshNode _mesh;
        private readonly MeshObject _geometry;
        private readonly string _hint;
        private readonly MeshState _baseline;
        private readonly object? _baselineToolState;
        private MeshState _preview;
        private object? _previewToolState;
        private bool _closed;

        internal KitbashMeshEditSession(KitbashMeshEditService service, Rmv2MeshNode mesh, MeshObject geometry, string hint)
        {
            _service = service;
            _mesh = mesh;
            _geometry = geometry;
            _hint = hint;
            _baseline = MeshState.Capture(geometry);
            _preview = _baseline;
            _baselineToolState = service.ToolStateOf(mesh);
        }

        /// <summary>The mesh is still in the scene and still holds exactly what the last preview wrote.</summary>
        private bool IsCurrent => _mesh.IsEditable && _service.IsAttached(_mesh) && HoldsPreview;

        private bool HoldsPreview => ReferenceEquals(_mesh.Geometry, _geometry) && _preview.SameAs(_geometry);

        public bool TryReplacePreview(in KitbashMeshEdit draft)
        {
            if (_closed || !IsCurrent || !KitbashMeshEditService.IsValid(draft))
                return false;

            var next = new MeshState(draft.Vertices, draft.Indices);
            _service.Write(_mesh, _geometry, _preview, next);
            _preview = next;
            _previewToolState = draft.ToolState;
            return true;
        }

        public bool TryCommit()
        {
            if (_closed)
                return false;
            if (!IsCurrent)
            {
                Cancel();
                return false;
            }

            // An edit is a change of the arrays or of the tool state. The state is only written with the command, so a cancelled preview leaves both as they were.
            var arraysChanged = !_baseline.SameAs(_preview);
            var toolState = _previewToolState ?? (arraysChanged ? null : _baselineToolState);
            var changed = arraysChanged || !Equals(toolState, _baselineToolState);
            if (!changed)
            {
                Cancel();
                return false;
            }

            // The session stays open until the command is in the history: a refused or failed registration must be able to put the baseline back.
            var after = _preview.Clone();
            bool registered;
            try
            {
                registered = _service.TryRegister(new MeshEditCommand(_hint, _mesh, _baseline, _baselineToolState, after, toolState, _service));
            }
            catch (Exception failure)
            {
                try { Cancel(); }
                catch (Exception restoreFailure) { throw new AggregateException(failure, restoreFailure); }
                throw;
            }

            if (!registered)
            {
                Cancel();
                return false;
            }

            _service.SetToolState(_mesh, toolState, after);
            Finish();
            return true;
        }

        public void Cancel()
        {
            if (_closed)
                return;

            try
            {
                // Something else changed the mesh since the last preview (or replaced its geometry). Restoring the baseline would erase that.
                if (HoldsPreview && !_baseline.SameAs(_preview))
                    _service.Write(_mesh, _geometry, _preview, _baseline.Clone());
            }
            finally { Finish(); }
        }

        public void Dispose() => Cancel();

        private void Finish()
        {
            _closed = true;
            _service.Finished(this);
        }

        private sealed class MeshEditCommand(string hint, Rmv2MeshNode mesh, MeshState before, object? beforeToolState, MeshState after, object? afterToolState,
            KitbashMeshEditService service) : IRedoableCommand
        {
            public string HintText => hint;
            public bool IsMutation => true;
            public void Execute() => Redo();
            public void Undo() => Restore(undo: true);
            public void Redo() => Restore(undo: false);

            private void Restore(bool undo)
            {
                var expected = undo ? after : before;
                var target = undo ? before : after;

                if (!service.IsAttached(mesh) || mesh.Geometry is not { } geometry || !expected.SameAs(geometry))
                    throw new CommandHistoryMismatchException(
                        $"'{hint}' no longer matches the mesh '{mesh.Name}', so it was removed from the history.");

                // An edit of the tool state alone has the same arrays on both sides, so there is nothing to write
                if (!expected.SameAs(target))
                    service.Write(mesh, geometry, expected, target.Clone());
                service.SetToolState(mesh, undo ? beforeToolState : afterToolState, target);
            }
        }
    }
}
