using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.Interactions
{
    public sealed class KitbashInteractionContext
    {
        private readonly KitbashInteractionHost _host;

        internal KitbashInteractionContext(KitbashInteractionHost host) => _host = host;

        public ViewportMetrics Metrics => _host.Metrics;
        public ViewportCameraFrame Camera => _host.Camera;
        public KitbashSelectionDraft GetSelection() => _host.GetSelection();
        public IReadOnlyList<Rmv2MeshNode> GetSelectableMeshes() => _host.GetSelectableMeshes();
        public bool TryGetMeshPose(out KitbashMeshPose pose) => _host.TryGetMeshPose(out pose);
        public bool TryGetMeshPose(Rmv2MeshNode mesh, out KitbashMeshPose pose) => _host.TryGetMeshPose(mesh, out pose);
        public bool TryPickSelection(in KitbashSelectionQuery query, out KitbashSelectionDraft draft) =>
            _host.TryPickSelection(query, out draft);
        public bool TryGetSelectionBounds(out BoundingBox bounds) => _host.TryGetSelectionBounds(out bounds);
        public bool TryFocusSelection() => _host.TryFocusSelection();

        /// <summary>Returns keyboard focus to this visible Kitbash viewport after a toolbar action.</summary>
        public bool FocusViewport() => _host.FocusViewport(this);

        public bool IsNativeGizmoSuppressed => _host.IsNativeGizmoSuppressed(this);

        /// <summary>Hides or restores native transform handles without changing the chosen tool.</summary>
        public void SetNativeGizmoSuppressed(bool suppressed) => _host.SetNativeGizmoSuppressed(this, suppressed);

        /// <summary>Shows plain WPF status text. Pass null or empty text to clear it.</summary>
        public void SetViewportStatus(string? text) => _host.SetViewportStatus(this, text);
        public bool TryBeginTransform(in KitbashTransformRequest request, out IKitbashTransformSession? session) =>
            _host.TryBeginTransform(this, request, out session);
        public bool TryBeginSelection(out IKitbashSelectionSession? session) => _host.TryBeginSelection(this, out session);
        public bool TrySetSelectionMode(GeometrySelectionMode mode) => _host.TrySetSelectionMode(this, mode);
        public bool TryUndo() => _host.TryUndo(this);
        public bool TryRedo() => _host.TryRedo(this);

        /// <summary>Captures the viewport for a model gesture. Dispose the lease when the gesture ends.</summary>
        public bool TryAcquirePointer(ViewportPointerCaptureMode mode, out IDisposable? lease) =>
            _host.TryAcquirePointer(this, mode, out lease);
    }

    public sealed class KitbashMeshPose
    {
        internal KitbashMeshPose(Matrix world, Vector3[] vertices, ushort[] indices, MeshEdge[] edges)
            : this(world, vertices, Array.AsReadOnly(indices), Array.AsReadOnly(edges)) { }

        internal KitbashMeshPose(Matrix world, Vector3[] vertices, IReadOnlyList<ushort> indices, IReadOnlyList<MeshEdge> edges)
        {
            World = world;
            WorldVertices = Array.AsReadOnly(vertices);
            Indices = indices;
            Edges = edges;
        }

        public Matrix World { get; }
        public IReadOnlyList<Vector3> WorldVertices { get; }
        public IReadOnlyList<ushort> Indices { get; }
        public IReadOnlyList<MeshEdge> Edges { get; }
    }
}
