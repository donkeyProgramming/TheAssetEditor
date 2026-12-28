using GameWorld.Core.Rendering;

namespace Editors.KitbasherEditor.Interactions
{
    /// <summary>
    /// A complete replacement of one mesh's vertex and index arrays. The host takes ownership of the arrays: the caller
    /// must allocate new arrays for every preview and must not change them afterwards.
    /// </summary>
    public sealed record KitbashMeshEdit(VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices);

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
