using System.IO;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;

namespace Editors.GltfImportExport.Exporting.Exporters.RmvToGltf.Helpers
{
    /// <summary>What the builders of skinned and static meshes do the same. They treat normals, tangents and transparency
    /// differently.</summary>
    internal static class GltfMeshBuilderParts
    {
        public static void AddTriangles<TGeometry, TMaterial, TSkinning>(
            PrimitiveBuilder<MaterialBuilder, TGeometry, TMaterial, TSkinning> primitive,
            List<VertexBuilder<TGeometry, TMaterial, TSkinning>> vertices,
            ushort[] indices,
            bool mirror)
            where TGeometry : struct, IVertexGeometry
            where TMaterial : struct, IVertexMaterial
            where TSkinning : struct, IVertexSkinning
        {
            // Mirrored triangles have the opposite winding order
            var (second, third) = mirror ? (2, 1) : (1, 2);
            for (var i = 0; i < indices.Length; i += 3)
                primitive.AddTriangle(vertices[indices[i]], vertices[indices[i + second]], vertices[indices[i + third]]);
        }

        public static void AddTextures(MaterialBuilder material, List<TextureResult> textures)
        {
            foreach (var texture in textures)
            {
                material.WithChannelImage(texture.GlftTexureType, texture.SystemFilePath);

                // SharpGLTF writes the textures again, by default as "{folder}\meshName{counter}.png"
                var channel = material.UseChannel(texture.GlftTexureType);
                if (channel?.Texture?.PrimaryImage != null)
                    channel.Texture.PrimaryImage.AlternateWriteFileName = Path.GetFileName(texture.SystemFilePath);
            }
        }
    }
}
