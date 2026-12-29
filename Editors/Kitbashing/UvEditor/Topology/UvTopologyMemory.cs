using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GameWorld.Core.Rendering;

namespace Editors.KitbasherEditor.UvEditor.Topology
{
    /// <summary>
    /// A fallback for the <see cref="UvTopologyHints"/> (point tags and logical vertex identity) of the states of each mesh the editor has produced. The hints that undo and redo
    /// bring back come from the host (they are stored with the edit, see <c>IKitbashToolLease.ToolState</c>); this memory is used when the host has none for the arrays the mesh
    /// has, for example after another Kitbash command changed the mesh and was undone again.
    /// <para>
    /// A state is identified by the mesh instance and by the exact vertex and index data of that mesh. Both parts are needed. The data alone is not enough, because two
    /// different meshes can hold identical arrays and must not share what was done to one of them. The mesh alone is not enough, because the hints are vertex numbers
    /// and mean nothing for any other state of the mesh. The mesh is identified by reference (it is held weakly, so a mesh that is gone takes its states with it, and a
    /// mesh that comes back by undo finds its own states again). It is never identified by its name, its contents or its hash code. A topology change that leaves the
    /// arrays as they are (a weld of points that already share their UV) has the same data before and after, so the memory can not tell those two states apart.
    /// That is why it is not the authority for undo and redo.
    /// </para>
    /// The memory is one per Kitbash editor (a scoped service) and outlives the UV editor window. It is not saved with the mesh, because the mesh format has nowhere to
    /// put the hints, so it does not survive closing the Kitbash editor, or saving and loading the model. It keeps the newest <see cref="StatesPerMesh"/> states of every mesh;
    /// <see cref="Forget"/> drops all the states of one mesh and <see cref="Clear"/> all of them.
    /// </summary>
    public sealed class UvTopologyMemory
    {
        /// <summary>Enough for a long editing session of one mesh with undo and redo, and little enough to not hold on to every state of a large mesh.</summary>
        public const int StatesPerMesh = 64;

        private readonly record struct StateKey(ulong Hash, int VertexCount, int IndexCount);

        private sealed class MeshStates
        {
            public Dictionary<StateKey, UvTopologyHints> Hints { get; } = [];
            public Queue<StateKey> Order { get; } = new();
        }

        private readonly ConditionalWeakTable<object, MeshStates> _meshes = new();

        public UvTopologyHints HintsOf(object mesh, ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            return _meshes.TryGetValue(mesh, out var states)
                ? states.Hints.GetValueOrDefault(KeyOf(vertices, indices)) ?? UvTopologyHints.None
                : UvTopologyHints.None;
        }

        public void Remember(object mesh, ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices, UvTopologyHints hints)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            var states = _meshes.GetOrCreateValue(mesh);
            var key = KeyOf(vertices, indices);
            if (states.Hints.TryAdd(key, hints))
            {
                states.Order.Enqueue(key);
                while (states.Order.Count > StatesPerMesh)
                    states.Hints.Remove(states.Order.Dequeue());
            }
            else
            {
                states.Hints[key] = hints;
            }
        }

        /// <summary>Drops everything remembered for the mesh. Only that mesh: the states of other meshes are not touched.</summary>
        public void Forget(object mesh)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            _meshes.Remove(mesh);
        }

        public void Clear() => _meshes.Clear();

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
