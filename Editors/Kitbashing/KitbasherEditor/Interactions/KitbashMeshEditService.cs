using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Interactions
{
    /// <summary>
    /// Host side of <see cref="IKitbashMeshEditService"/>. Replaces the whole vertex and index arrays of one mesh as a preview, and registers one
    /// before/after snapshot command on commit. Snapshots are private copies: the transform session writes into the live arrays in place,
    /// so the command must never share an array with the mesh.
    /// </summary>
    internal sealed class KitbashMeshEditService(CommandManager commands, SceneManager scene, SelectionManager selection) : IKitbashMeshEditService
    {
        /// <summary>Indices are <see cref="ushort"/>.</summary>
        internal const int MaxVertexCount = ushort.MaxValue + 1;

        private KitbashMeshEditSession? _active;

        public IKitbashMeshEditSession? TryBegin(Rmv2MeshNode mesh, string hintText)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            if (_active != null || !mesh.IsEditable || !IsAttached(mesh) ||
                mesh.Geometry is not { } geometry || geometry.GetGeometryContext() == null ||
                geometry.VertexArray.Length == 0 || geometry.VertexArray.Length > MaxVertexCount)
                return null;

            var hint = string.IsNullOrWhiteSpace(hintText) ? "Kitbash mesh edit" : hintText;
            _active = new KitbashMeshEditSession(this, mesh, geometry, hint);
            return _active;
        }

        internal bool IsAttached(ISceneNode node)
        {
            while (node.Parent is { } parent)
            {
                if (!parent.Children.Contains(node))
                    return false;
                node = parent;
            }
            return ReferenceEquals(node, scene.RootNode);
        }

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
                vertices.Length == 0 || vertices.Length > MaxVertexCount || indices.Length % 3 != 0)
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
        private MeshState _preview;
        private bool _closed;

        internal KitbashMeshEditSession(KitbashMeshEditService service, Rmv2MeshNode mesh, MeshObject geometry, string hint)
        {
            _service = service;
            _mesh = mesh;
            _geometry = geometry;
            _hint = hint;
            _baseline = MeshState.Capture(geometry);
            _preview = _baseline;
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

            var changed = !_baseline.SameAs(_preview);
            var after = changed ? _preview.Clone() : null;
            Finish();
            return after != null && _service.TryRegister(new MeshEditCommand(_hint, _mesh, _baseline, after, _service));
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

        private sealed class MeshEditCommand(string hint, Rmv2MeshNode mesh, MeshState before, MeshState after, KitbashMeshEditService service) : IRedoableCommand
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

                service.Write(mesh, geometry, expected, target.Clone());
            }
        }
    }
}
