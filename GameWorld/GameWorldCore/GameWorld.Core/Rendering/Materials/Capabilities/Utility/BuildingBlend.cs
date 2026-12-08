using GameWorld.Core.Services;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials.Capabilities.Utility
{
    /// <summary>The texture lists and parameters of a rigid_building_blend material, drawn by BuildingBlend.hlsli. See BuildingTextureLayers.</summary>
    public class BuildingBlend
    {
        public required string[] BaseColours { get; init; }
        public required string[] MaterialMaps { get; init; }
        public required string[] Normals { get; init; }
        public string? Noise { get; init; }
        public string? Dirt { get; init; }
        public float Multiplier { get; init; }
        public Vector2 NoiseTiling { get; init; }
        public float Pow { get; init; }

        public static BuildingBlend? Create(WsModelMaterialFile? material)
        {
            if (material == null
                || material.TextureLists.TryGetValue(TextureType.BaseColour, out var baseColours) == false
                || material.TextureLists.TryGetValue(TextureType.MaterialMap, out var materialMaps) == false
                || material.TextureLists.TryGetValue(TextureType.Normal, out var normals) == false)
                return null;

            return new BuildingBlend
            {
                BaseColours = baseColours,
                MaterialMaps = materialMaps,
                Normals = normals,
                Noise = material.BlendNoiseTexture,
                Dirt = material.OverlayColourTexture,
                Multiplier = CapabilityHelper.GetParameterFloat(material, WsModelParamters.Blend_Multiplier, 1),
                NoiseTiling = CapabilityHelper.GetParameterVector2(material, WsModelParamters.Blend_NoiseTiling, Vector2.One),
                Pow = CapabilityHelper.GetParameterFloat(material, WsModelParamters.Blend_Pow, 1),
            };
        }

        /// <summary>Whether the textures are still one layer of the lists. Once one is edited, a save writes a material without lists.</summary>
        public bool Holds(TextureInput baseColour, TextureInput materialMap, TextureInput normal)
        {
            if (baseColour.UseTexture == false || materialMap.UseTexture == false || normal.UseTexture == false)
                return false;

            return BaseColours.Zip(MaterialMaps, Normals).Contains((baseColour.TexturePath, materialMap.TexturePath, normal.TexturePath));
        }

        /// <summary>Returns false, and leaves the mesh to its single textures, when a list can't be loaded.</summary>
        public bool Apply(Effect effect, IScopedResourceLibrary resourceLibrary)
        {
            var baseColours = resourceLibrary.LoadTextureArray(BaseColours);
            var materialMaps = resourceLibrary.LoadTextureArray(MaterialMaps);
            var normals = resourceLibrary.LoadTextureArray(Normals);
            if (baseColours == null || materialMaps == null || normals == null)
                return false;

            var noise = string.IsNullOrWhiteSpace(Noise) ? null : resourceLibrary.LoadTexture(Noise);
            var dirt = string.IsNullOrWhiteSpace(Dirt) ? null : resourceLibrary.LoadTexture(Dirt);

            effect.Parameters["Blend_BaseColours"].SetValue(baseColours);
            effect.Parameters["Blend_MaterialMaps"].SetValue(materialMaps);
            effect.Parameters["Blend_Normals"].SetValue(normals);
            effect.Parameters["Blend_Noise"].SetValue(noise);
            effect.Parameters["Blend_Dirt"].SetValue(dirt);
            effect.Parameters["Blend_UseDirt"].SetValue(dirt != null);
            effect.Parameters["Blend_Multiplier"].SetValue(Multiplier);
            effect.Parameters["Blend_NoiseTiling"].SetValue(NoiseTiling);
            effect.Parameters["Blend_Pow"].SetValue(Pow);
            return true;
        }

        public bool IsSameAs(BuildingBlend? other)
        {
            return other != null
                && BaseColours.SequenceEqual(other.BaseColours)
                && MaterialMaps.SequenceEqual(other.MaterialMaps)
                && Normals.SequenceEqual(other.Normals)
                && (Noise, Dirt, Multiplier, NoiseTiling, Pow) == (other.Noise, other.Dirt, other.Multiplier, other.NoiseTiling, other.Pow);
        }
    }
}
