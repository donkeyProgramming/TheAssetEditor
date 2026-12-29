using GameWorld.Core.Rendering;

namespace Editors.KitbasherEditor.Interactions
{
    /// <summary>
    /// A complete replacement of one mesh's vertex and index arrays. The host takes ownership of the arrays: the caller
    /// must allocate new arrays for every preview and must not change them afterwards.
    /// <see cref="ToolState"/> is the tool's own description of the mesh as the edit leaves it. The host keeps it with the edit in the undo history,
    /// so undo and redo bring back the arrays and the state together, also when the edit changes nothing but the state.
    /// </summary>
    public sealed record KitbashMeshEdit(VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices)
    {
        /// <summary>
        /// Opaque to the host, which only compares it with <see cref="object.Equals(object)"/> to know whether an edit changed it and hands it back through
        /// <see cref="IKitbashToolLease.ToolState"/>. It must not be changed after it is given. Null says nothing about it: it is kept when the arrays are the
        /// same, and dropped when they changed, because it describes arrays that are no longer there.
        /// </summary>
        public object? ToolState { get; init; }
    }

    /// <summary>
    /// Preview / commit / cancel for changes that can alter the vertex count, which the transform session can not represent.
    /// A commit is one undo entry. A preview that is rejected (non-finite value, bad index, more than 65,536 vertices) changes nothing.
    /// </summary>
    public interface IKitbashMeshEditSession : IKitbashPreviewSession<KitbashMeshEdit>
    {
    }

    public static class KitbashMeshEditExtensions
    {
        /// <summary>Applies one edit to the leased mesh as a single undo step. False, with the mesh unchanged, when the edit was refused.</summary>
        public static bool TryApplyEdit(this IKitbashToolLease lease, string hintText, KitbashMeshEdit edit)
        {
            using var session = lease.TryBeginEdit(hintText);
            return session != null && session.TryReplacePreview(edit) && session.TryCommit();
        }
    }
}
