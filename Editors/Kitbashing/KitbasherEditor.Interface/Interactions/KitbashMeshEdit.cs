using GameWorld.Core.Rendering;
using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Interactions
{
    /// <summary>
    /// A complete replacement of one mesh's vertex and index arrays. The service takes ownership of the arrays: the caller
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

    public interface IKitbashMeshEditService
    {
        /// <summary>
        /// Null when the mesh is not editable, not in the scene, has no geometry or no vertices, or when another mesh edit session is open.
        /// </summary>
        IKitbashMeshEditSession? TryBegin(Rmv2MeshNode mesh, string hintText);
    }
}
