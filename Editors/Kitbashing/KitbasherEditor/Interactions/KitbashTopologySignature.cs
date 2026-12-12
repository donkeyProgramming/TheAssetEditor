using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Security.Cryptography;

namespace Editors.KitbasherEditor.Interactions
{
    internal readonly record struct KitbashTopologySignature(int VertexCount, int IndexCount, Vector256<byte> IndexHash)
    {
        internal static KitbashTopologySignature Capture(int vertexCount, ReadOnlySpan<ushort> indices)
        {
            Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
            SHA256.HashData(MemoryMarshal.AsBytes(indices), digest);
            return new(vertexCount, indices.Length, MemoryMarshal.Read<Vector256<byte>>(digest));
        }
    }
}
