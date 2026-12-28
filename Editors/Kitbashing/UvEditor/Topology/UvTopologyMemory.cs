using System.Runtime.InteropServices;
using GameWorld.Core.Rendering;

namespace Editors.KitbasherEditor.UvEditor.Topology
{
    /// <summary>
    /// Remembers which physical vertices were split or merged, for every state of the mesh the editor has produced. The tags are keyed by the exact
    /// vertex and index data, because they are vertex numbers and mean nothing for any other state: after an undo the mesh has different vertices,
    /// and tags of the state before would split points that were never split. An unknown state has no tags.
    /// </summary>
    public sealed class UvPointTagMemory
    {
        private static readonly IReadOnlyDictionary<int, int> s_none = new Dictionary<int, int>();

        private readonly Dictionary<ulong, IReadOnlyDictionary<int, int>> _tagsOfMesh = [];
        private int _nextTag = 1;

        /// <summary>A tag that no vertex has been given before.</summary>
        public int NewTag() => _nextTag++;

        public IReadOnlyDictionary<int, int> TagsOf(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices) =>
            _tagsOfMesh.GetValueOrDefault(Hash(vertices, indices)) ?? s_none;

        public void Remember(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices, IReadOnlyDictionary<int, int> tags) =>
            _tagsOfMesh[Hash(vertices, indices)] = tags.Count == 0 ? s_none : new Dictionary<int, int>(tags);

        public void Clear()
        {
            _tagsOfMesh.Clear();
            _nextTag = 1;
        }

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
