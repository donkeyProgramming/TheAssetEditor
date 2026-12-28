using System.Runtime.InteropServices;
using GameWorld.Core.Rendering;

namespace Editors.KitbasherEditor.UvEditor.Topology
{
    /// <summary>
    /// Remembers the <see cref="UvTopologyHints"/> (point tags and logical vertex identity) of every state of the mesh the editor has produced. They are keyed by
    /// the exact vertex and index data, because they are vertex numbers and mean nothing for any other state: after an undo the mesh has different vertices,
    /// and hints of the state before would split points that were never split. An unknown state has no hints, so its logical vertices are inferred again.
    /// This memory lives as long as the editor session. It is not saved with the mesh, so nothing in it survives closing and reopening.
    /// </summary>
    public sealed class UvTopologyMemory
    {
        private readonly Dictionary<ulong, UvTopologyHints> _hintsOfMesh = [];

        public UvTopologyHints HintsOf(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices) =>
            _hintsOfMesh.GetValueOrDefault(Hash(vertices, indices)) ?? UvTopologyHints.None;

        public void Remember(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices, UvTopologyHints hints) =>
            _hintsOfMesh[Hash(vertices, indices)] = hints;

        public void Clear() => _hintsOfMesh.Clear();

        /// <summary>FNV-1a over the raw bytes. A collision would only show a point as split or merged that is not, and needs two meshes of one session to collide.</summary>
        private static ulong Hash(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices)
        {
            var hash = 14695981039346656037UL;
            foreach (var value in MemoryMarshal.AsBytes(vertices))
                hash = (hash ^ value) * 1099511628211UL;
            foreach (var value in MemoryMarshal.AsBytes(indices))
                hash = (hash ^ value) * 1099511628211UL;
            return hash;
        }
    }
}
