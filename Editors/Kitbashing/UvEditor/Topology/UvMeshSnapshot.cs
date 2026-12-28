using System.Runtime.InteropServices;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.UvEditor.Topology
{
    public enum UvChannel
    {
        Uv0 = 0,
        Uv1 = 1,
    }

    /// <summary>An owned copy of a mesh's vertex and index arrays. The UV editor reads from this and never from the live mesh.</summary>
    public sealed class UvMeshSnapshot
    {
        /// <summary>Indices are <see cref="ushort"/>, so a mesh cannot address more vertices than this.</summary>
        public const int MaxVertexCount = ushort.MaxValue + 1;

        public VertexPositionNormalTextureCustom[] Vertices { get; }
        public ushort[] Indices { get; }

        public int VertexCount => Vertices.Length;
        public int CornerCount => Indices.Length;
        public int TriangleCount => Indices.Length / 3;

        private UvMeshSnapshot(VertexPositionNormalTextureCustom[] vertices, ushort[] indices)
        {
            Vertices = vertices;
            Indices = indices;
        }

        /// <summary>Copies the arrays. Throws <see cref="ArgumentException"/> when the mesh data is not a valid triangle list.</summary>
        public static UvMeshSnapshot Create(IReadOnlyList<VertexPositionNormalTextureCustom> vertices, IReadOnlyList<ushort> indices)
        {
            ArgumentNullException.ThrowIfNull(vertices);
            ArgumentNullException.ThrowIfNull(indices);

            if (vertices.Count > MaxVertexCount)
                throw new ArgumentException($"A mesh can not have more than {MaxVertexCount} vertices (has {vertices.Count}).", nameof(vertices));
            if (indices.Count % 3 != 0)
                throw new ArgumentException($"The index count ({indices.Count}) is not a multiple of 3.", nameof(indices));

            var vertexCopy = new VertexPositionNormalTextureCustom[vertices.Count];
            for (var i = 0; i < vertexCopy.Length; i++)
                vertexCopy[i] = vertices[i];

            var indexCopy = new ushort[indices.Count];
            for (var i = 0; i < indexCopy.Length; i++)
            {
                if (indices[i] >= vertexCopy.Length)
                    throw new ArgumentException($"Index {i} refers to vertex {indices[i]}, but the mesh has {vertexCopy.Length} vertices.", nameof(indices));
                indexCopy[i] = indices[i];
            }

            return new UvMeshSnapshot(vertexCopy, indexCopy);
        }

        public Vector2 GetUv(int physicalVertex, UvChannel channel) => GetUv(Vertices[physicalVertex], channel);

        /// <summary>Whether the arrays hold exactly the data of this snapshot.</summary>
        public bool Matches(ReadOnlySpan<VertexPositionNormalTextureCustom> vertices, ReadOnlySpan<ushort> indices) =>
            MemoryMarshal.AsBytes(vertices).SequenceEqual(MemoryMarshal.AsBytes(Vertices.AsSpan())) && indices.SequenceEqual(Indices);

        public static Vector2 GetUv(in VertexPositionNormalTextureCustom vertex, UvChannel channel) =>
            channel == UvChannel.Uv0 ? vertex.TextureCoordinate : vertex.TextureCoordinate1;
    }
}
