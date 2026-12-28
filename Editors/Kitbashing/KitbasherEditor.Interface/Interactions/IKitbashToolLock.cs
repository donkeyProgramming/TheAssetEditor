using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Interactions
{
    public enum KitbashToolLeaseEnd
    {
        /// <summary>The owner disposed the lease.</summary>
        Released,
        /// <summary>The leased mesh left the scene.</summary>
        MeshRemoved,
        /// <summary>The Kitbash editor is closing.</summary>
        EditorClosed,
    }

    /// <summary>
    /// Lets one modeless tool own one mesh while the rest of Kitbash stays out of its way. While a lease is active the host keeps the
    /// selection in vertex mode on the leased mesh, hides the gizmo, and rejects commands, menu actions and hotkeys that would change
    /// anything else. Undo and Redo only reach what was done during the lease.
    /// </summary>
    public interface IKitbashToolLock
    {
        /// <summary>Null when another tool holds the lock or <paramref name="mesh"/> is not an editable mesh in the scene.</summary>
        IKitbashToolLease? TryAcquire(Rmv2MeshNode mesh);
    }

    public interface IKitbashToolLease : IDisposable
    {
        Rmv2MeshNode Mesh { get; }
        bool IsActive { get; }

        /// <summary>Raised once, on the thread that ended it, when the lease ends for any reason but the owner disposing it.</summary>
        event Action<KitbashToolLeaseEnd>? Ended;

        /// <summary>
        /// Starts a preview of new vertex and index arrays for the leased mesh. Null when the lease is not active, the mesh is not editable,
        /// not in the scene, has no geometry or no vertices, or when another edit session is open. Only one tool edits at a time.
        /// </summary>
        IKitbashMeshEditSession? TryBeginEdit(string hintText);

        /// <summary>
        /// The <see cref="KitbashMeshEdit.ToolState"/> the host holds for the leased mesh: the one of the last edit, undo or redo that wrote it, or one given to
        /// <see cref="RememberToolState"/>. Null when there is none, or when the mesh arrays are not the ones it was kept for any more.
        /// </summary>
        object? ToolState { get; }

        /// <summary>
        /// Keeps a state the tool derived from the mesh as it is now, unless the host already has one for these arrays. It is not an edit and does not touch the history,
        /// but it is what an undo goes back to, so the tool gives it before its first edit.
        /// </summary>
        void RememberToolState(object state);
    }
}
