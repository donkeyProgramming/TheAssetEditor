using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    /// <summary>Small mesh builders for the topology tests.</summary>
    internal static class TestMeshes
    {
        public static VertexPositionNormalTextureCustom Vertex(float x, float y, float z, float u0 = 0, float v0 = 0, float u1 = 0, float v1 = 0, Vector3? normal = null) => new()
        {
            Position = new Vector4(x, y, z, 1),
            Normal = normal ?? Vector3.Zero,
            TextureCoordinate = new Vector2(u0, v0),
            TextureCoordinate1 = new Vector2(u1, v1),
        };

        /// <summary>4 physical vertices, 2 triangles, one UV island.</summary>
        public static (VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) Quad() => (
            [Vertex(0, 0, 0, 0, 0), Vertex(1, 0, 0, 1, 0), Vertex(1, 1, 0, 1, 1), Vertex(0, 1, 0, 0, 1)],
            [0, 1, 2, 0, 2, 3]);

        /// <summary>24 physical vertices (4 per face), 8 logical vertices, 12 triangles. Every face has its own UV0 island when <paramref name="separateIslands"/> is set, otherwise all faces use the same 0..1 UV square. With <paramref name="hardNormals"/> every face has its own normal, so the corners are 24 logical vertices.</summary>
        public static (VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) Cube(bool separateIslands, bool hardNormals = false)
        {
            Vector3[] corners =
            [
                new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0),
                new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1),
            ];
            int[][] faces =
            [
                [0, 1, 2, 3], [5, 4, 7, 6], [4, 0, 3, 7], [1, 5, 6, 2], [3, 2, 6, 7], [4, 5, 1, 0],
            ];
            Vector3[] faceNormals = [-Vector3.UnitZ, Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY];
            Vector2[] square = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];

            var vertices = new List<VertexPositionNormalTextureCustom>();
            var indices = new List<ushort>();
            for (var face = 0; face < faces.Length; face++)
            {
                var first = (ushort)vertices.Count;
                for (var k = 0; k < 4; k++)
                {
                    var corner = corners[faces[face][k]];
                    var uvOffset = separateIslands ? new Vector2(face * 2, 0) : Vector2.Zero;
                    var uv = square[k] + uvOffset;
                    vertices.Add(Vertex(corner.X, corner.Y, corner.Z, uv.X, uv.Y, square[k].X, square[k].Y, hardNormals ? faceNormals[face] : null));
                }

                indices.AddRange([first, (ushort)(first + 1), (ushort)(first + 2), first, (ushort)(first + 2), (ushort)(first + 3)]);
            }

            return (vertices.ToArray(), indices.ToArray());
        }

        /// <summary>A strip of triangles using <paramref name="vertexCount"/> distinct positions. Index count is a multiple of 3.</summary>
        public static (VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) Large(int vertexCount)
        {
            var vertices = new VertexPositionNormalTextureCustom[vertexCount];
            for (var i = 0; i < vertexCount; i++)
                vertices[i] = Vertex(i, 0, 0, i / (float)vertexCount, 0);

            var indices = new List<ushort>();
            for (var i = 0; i + 2 < vertexCount; i += 3)
                indices.AddRange([(ushort)i, (ushort)(i + 1), (ushort)(i + 2)]);

            return (vertices, indices.ToArray());
        }
    }
}
