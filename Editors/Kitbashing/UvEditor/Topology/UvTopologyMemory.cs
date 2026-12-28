using System.Runtime.InteropServices;
using GameWorld.Core.Rendering;

namespace Editors.KitbasherEditor.UvEditor.Topology
{
    /// <summary>
    /// Remembers the <see cref="UvTopologyHints"/> (point tags and logical vertex identity) of every state of the mesh the editor has produced. They are keyed by
    /// the exact vertex and index data, because they are vertex numbers and mean nothing for any other state: after an undo the mesh has different vertices,
    /// and hints of the state before would split points that were never split. An unknown state has no hints, so its logical vertices are inferred again.
    /// This memory is one per Kitbash editor (it is registered as a scoped service), so it outlives the UV editor window: closing and reopening the UV editor on the
    /// same mesh state finds the same hints, also for a split whose points have not been moved. It is not saved with the mesh, because the mesh format has nowhere to
    /// put them, so it does not survive closing the Kitbash editor, or saving and loading the model. The newest <see cref="Capacity"/> states are kept.
    /// </summary>
    public sealed class UvTopologyMemory
    {
        /// <summary>Enough for a long editing session with undo and redo, and little enough to not hold on to every state of a large mesh.</summary>
        public const int Capacity = 64;

        private readonly record struct StateKey(ulong Hash, int VertexCount, int IndexCount);

        private readonly Dictionary<StateKey, UvTopologyHints> _hintsOfMesh = [];
        private readonly Queue<StateKey> _order = new();

        public UvTopologyHints HintsOf(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices) =>
            _hintsOfMesh.GetValueOrDefault(KeyOf(vertices, indices)) ?? UvTopologyHints.None;

        public void Remember(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices, UvTopologyHints hints)
        {
            var key = KeyOf(vertices, indices);
            if (_hintsOfMesh.TryAdd(key, hints))
            {
                _order.Enqueue(key);
                while (_order.Count > Capacity)
                    _hintsOfMesh.Remove(_order.Dequeue());
            }
            else
            {
                _hintsOfMesh[key] = hints;
            }
        }

        public void Clear()
        {
            _hintsOfMesh.Clear();
            _order.Clear();
        }

        /// <summary>The counts are part of the key, so hints never meet a mesh they have the wrong number of vertices for.</summary>
        private static StateKey KeyOf(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices) =>
            new(Hash(vertices, indices), vertices.Length, indices.Length);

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
