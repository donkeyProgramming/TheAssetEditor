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
        bool IsLocked { get; }

        /// <summary>The lock was taken or released.</summary>
        event Action? Changed;

        /// <summary>Null when another tool holds the lock or <paramref name="mesh"/> is not an editable mesh in the scene.</summary>
        IKitbashToolLease? TryAcquire(Rmv2MeshNode mesh, string owner);
    }

    public interface IKitbashToolLease : IDisposable
    {
        Rmv2MeshNode Mesh { get; }
        bool IsActive { get; }

        /// <summary>Raised once, on the thread that ended it, when the lease ends for any reason but the owner disposing it.</summary>
        event Action<KitbashToolLeaseEnd>? Ended;
    }
}
