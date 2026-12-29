using System.Runtime.InteropServices;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;

namespace Editors.KitbasherEditor.Interactions
{
    /// <summary>CPU and GPU buffer helpers shared by the transform session and the mesh edit session.</summary>
    internal static class KitbashMeshBuffers
    {
        internal static bool SameVertices(ReadOnlySpan<VertexPositionNormalTextureCustom> left,
            ReadOnlySpan<VertexPositionNormalTextureCustom> right) =>
            MemoryMarshal.AsBytes(left).SequenceEqual(MemoryMarshal.AsBytes(right));

        /// <summary>
        /// Uploads what changed between two states that are already written to the geometry. A detached mesh only gets its bounds
        /// rebuilt, because it has no usable GPU buffers.
        /// </summary>
        internal static void Refresh(MeshObject geometry, bool attached,
            ReadOnlySpan<VertexPositionNormalTextureCustom> previousVertices, ReadOnlySpan<ushort> previousIndices,
            ReadOnlySpan<VertexPositionNormalTextureCustom> nextVertices, ReadOnlySpan<ushort> nextIndices)
        {
            if (!SameVertices(previousVertices, nextVertices))
            {
                if (attached)
                    geometry.RebuildVertexBuffer();
                else
                    geometry.BuildBoundingBox();
            }

            if (attached && !previousIndices.SequenceEqual(nextIndices))
                geometry.RebuildIndexBuffer();
        }
    }
}
