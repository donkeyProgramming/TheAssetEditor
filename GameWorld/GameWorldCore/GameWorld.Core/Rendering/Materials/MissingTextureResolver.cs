using Shared.Core.PackFiles;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;

namespace GameWorld.Core.Rendering.Materials
{
    /// <summary>
    /// Many vanilla WH3 models, mostly buildings and siege engines, still name the WH2 textures (x_diffuse, x_specular,
    /// x_gloss_map) in the rmv2, while the packs only hold x_base_colour and x_material_map.
    /// </summary>
    public static class MissingTextureResolver
    {
        static readonly (TextureType Type, string Suffix)[] s_wh2Textures =
        [
            (TextureType.Diffuse, "_diffuse.dds"),
            (TextureType.Specular, "_specular.dds"),
            (TextureType.Gloss, "_gloss_map.dds"),
        ];

        /// <summary>The path of the base colour or material map next to the material's WH2 textures, or null when the packs hold none.</summary>
        public static string? FindWh3Texture(IPackFileService packFileService, IRmvMaterial material, TextureType wh3Type)
        {
            var wh3Suffix = wh3Type switch
            {
                TextureType.BaseColour => "_base_colour.dds",
                TextureType.MaterialMap => "_material_map.dds",
                _ => throw new ArgumentOutOfRangeException(nameof(wh3Type), wh3Type, "Only the base colour and material map replace WH2 textures"),
            };

            foreach (var (type, suffix) in s_wh2Textures)
            {
                var path = material.GetTexture(type)?.Path;
                if (path == null || path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) == false)
                    continue;

                var wh3Path = path[..^suffix.Length] + wh3Suffix;
                if (packFileService.FindFile(wh3Path) != null)
                    return wh3Path;
            }

            return null;
        }
    }
}
