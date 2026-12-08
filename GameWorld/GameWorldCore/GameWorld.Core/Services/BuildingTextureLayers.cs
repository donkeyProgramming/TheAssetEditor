using System.IO;
using Microsoft.Xna.Framework;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Services
{
    /// <summary>
    /// WH3's rigid_building_blend materials list a texture per layer, and the vertex colour says which to use. In file
    /// order its bytes are the overlay layer, the base layer and how much of the overlay covers the base, with layers in
    /// steps of 1/25. The viewport blends them as the game does (BuildingBlend.hlsli). This picks the one layer to show
    /// where there is room for only one: glTF export, the Kitbasher's texture fields and the rmv2.
    /// </summary>
    public static class BuildingTextureLayers
    {
        /// <summary>Sets the material's textures to the layer picked for the mesh. Does nothing for a material without texture lists.</summary>
        public static void PickTextures(WsModelMaterialFile wsMaterial, RmvModel model)
        {
            if (wsMaterial.TextureLists.TryGetValue(TextureType.BaseColour, out var baseColours) == false)
                return;

            var usedLayers = model.Mesh.VertexList
                .GroupBy(x => GetVisibleLayer(x.Colour))
                .Where(x => x.Key < baseColours.Length)
                .OrderByDescending(x => x.Count())
                .Select(x => x.Key)
                .ToList();
            if (usedLayers.Count == 0)
                return;

            // The rmv2 names one texture, often of a layer the mesh doesn't use. When it does, that is the one to show.
            var rmvName = GetRmvTextureName(model.Material);
            var layer = usedLayers.FindIndex(x => GetName(baseColours[x], "_base_colour") == rmvName) is var index and >= 0
                ? usedLayers[index]
                : usedLayers[0];

            foreach (var (type, paths) in wsMaterial.TextureLists)
            {
                if (layer < paths.Length)
                    wsMaterial.Textures[type] = paths[layer];
            }
        }

        // The game's own rounding, from its compiled shader
        static int GetVisibleLayer(Vector4 colour) => (int)MathF.Floor(((colour.Z >= 0.5f ? colour.X : colour.Y) + 0.02f) * 25);

        static string? GetRmvTextureName(IRmvMaterial material)
        {
            if (material.GetTexture(TextureType.BaseColour) is { } baseColour)
                return GetName(baseColour.Path, "_base_colour");
            if (material.GetTexture(TextureType.Diffuse) is { } diffuse)
                return GetName(diffuse.Path, "_diffuse");
            return null;
        }

        static string GetName(string path, string suffix)
        {
            var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            return name.EndsWith(suffix) ? name[..^suffix.Length] : name;
        }
    }
}
