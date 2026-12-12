using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Interactions
{
    internal sealed class KitbashSelectionSession(KitbashInteractionHost host, ISelectionState initial) : IKitbashSelectionSession
    {
        private readonly ISelectionState _initial = initial;
        private ISelectionState _preview = initial;
        private bool _closed;

        public bool TryReplacePreview(in KitbashSelectionDraft draft)
        {
            if (_closed || !host.TryCreateSelection(draft, out var state))
                return false;

            if (!SameSelection(_preview, state))
            {
                _preview = state;
                host.ApplySelection(state);
            }
            return true;
        }

        public bool TryCommit()
        {
            if (_closed)
                return false;

            Finish();
            return host.RegisterSelection(_initial, _preview, "Kitbash selection");
        }

        public void Cancel()
        {
            if (_closed)
                return;

            Finish();
            if (!SameSelection(_initial, _preview))
                host.ApplySelection(_initial);
        }

        internal void Abandon()
        {
            if (!_closed)
                Finish();
        }

        private void Finish()
        {
            _closed = true;
            host.EndSelection();
        }

        public void Dispose() => Cancel();

        internal static bool SameSelection(ISelectionState first, ISelectionState second)
        {
            if (first.Mode != second.Mode || !first.SelectedObjects().ToHashSet().SetEquals(second.SelectedObjects()))
                return false;

            return (first, second) switch
            {
                (VertexSelectionState a, VertexSelectionState b) => a.SelectedVertices.ToHashSet().SetEquals(b.SelectedVertices),
                (FaceSelectionState a, FaceSelectionState b) => a.SelectedFaces.ToHashSet().SetEquals(b.SelectedFaces),
                (EdgeSelectionState a, EdgeSelectionState b) => a.ActiveEdge == b.ActiveEdge &&
                    a.SelectedEdges.SequenceEqual(b.SelectedEdges),
                _ => true,
            };
        }

        internal sealed class SelectionCommand(KitbashInteractionHost host, ISelectionState before, ISelectionState after,
            string hint) : IRedoableCommand
        {
            private readonly SelectionSnapshot _before = new(before);
            private readonly SelectionSnapshot _after = new(after);

            public string HintText => hint;
            public bool IsMutation => false;
            public void Execute() => Redo();
            public void Undo() => host.ApplySelection(_before.Restore());
            public void Redo() => host.ApplySelection(_after.Restore());
        }

        private sealed class SelectionSnapshot(ISelectionState state)
        {
            private readonly MeshObject? _geometry = state.GetSingleSelectedObject()?.Geometry;
            private readonly ushort[]? _faceIndices = state is FaceSelectionState face
                ? face.RenderObject?.Geometry?.IndexArray.ToArray()
                : null;

            internal ISelectionState Restore()
            {
                var node = state.GetSingleSelectedObject();
                if (state is ObjectSelectionState || node == null)
                    return state;

                if (state is EdgeSelectionState edge)
                    return ReferenceEquals(node.Geometry, _geometry) ? edge : new EdgeSelectionState(edge.RenderObject);

                if (!ReferenceEquals(node.Geometry, _geometry))
                    return new ObjectSelectionState();

                if (state is FaceSelectionState face && _faceIndices != null)
                {
                    var indices = node.Geometry.IndexArray;
                    return new FaceSelectionState
                    {
                        RenderObject = node,
                        SelectedFaces = face.SelectedFaces.Where(offset => KitbashTransformSession.IsFace(node.Geometry, offset)
                            && offset <= _faceIndices.Length - 3
                            && indices.AsSpan(offset, 3).SequenceEqual(_faceIndices.AsSpan(offset, 3))).ToList()
                    };
                }
                return state;
            }
        }
    }
}
