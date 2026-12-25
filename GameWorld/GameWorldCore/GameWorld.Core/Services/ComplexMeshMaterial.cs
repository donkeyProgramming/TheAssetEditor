using System.Collections.ObjectModel;
using GameWorld.Core.Rendering.Materials;
using Shared.Core.PackFiles;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Services;

public sealed class ComplexMeshMaterial
{
    private ComplexMeshMaterial(
        IRmvMaterial sourceMaterial,
        WsModelMaterialFile? wsModelMaterial,
        string? wsModelMaterialPath,
        IReadOnlyDictionary<TextureType, string> textures,
        bool hasExplicitAlpha,
        bool alpha)
    {
        SourceMaterial = sourceMaterial;
        WsModelMaterial = wsModelMaterial;
        WsModelMaterialPath = wsModelMaterialPath;
        Textures = textures;
        HasExplicitAlpha = hasExplicitAlpha;
        Alpha = alpha;
    }

    public IRmvMaterial SourceMaterial { get; }
    public WsModelMaterialFile? WsModelMaterial { get; }
    public string? WsModelMaterialPath { get; }
    public IReadOnlyDictionary<TextureType, string> Textures { get; }
    public IReadOnlyList<WsModelMaterialParam> Parameters => WsModelMaterial?.Parameters ?? (IReadOnlyList<WsModelMaterialParam>)Array.Empty<WsModelMaterialParam>();
    public string ShaderPath => WsModelMaterial?.ShaderPath ?? string.Empty;
    public bool HasExplicitAlpha { get; }
    public bool Alpha { get; }
    public bool UsesWsModelMaterial => WsModelMaterial != null;

    public string? GetTexture(TextureType textureType)
        => Textures.TryGetValue(textureType, out var texturePath) ? texturePath : null;

    public static ComplexMeshMaterial Create(
        IRmvMaterial sourceMaterial,
        WsModelMaterialFile? wsModelMaterial = null,
        string? wsModelMaterialPath = null,
        IPackFileService? packFileService = null)
    {
        ArgumentNullException.ThrowIfNull(sourceMaterial);

        var textures = new Dictionary<TextureType, string>();
        foreach (var texture in sourceMaterial.GetAllTextures())
        {
            if (string.IsNullOrWhiteSpace(texture.Path) == false)
                textures[texture.TexureType] = texture.Path;
        }

        if (wsModelMaterial != null)
        {
            foreach (var texture in wsModelMaterial.Textures)
                // Preserve an explicit empty WSModel slot. The renderer treats
                // a present slot as an override, even when it disables a
                // texture; the exporter will omit the empty path later.
                textures[texture.Key] = texture.Value ?? string.Empty;
        }

        if (packFileService != null)
        {
            // The WH2 textures a WH3 one stands in for go to the same glTF channels, so they are left out
            if (FillInWh3Texture(TextureType.BaseColour))
                textures.Remove(TextureType.Diffuse);
            if (FillInWh3Texture(TextureType.MaterialMap))
            {
                textures.Remove(TextureType.Specular);
                textures.Remove(TextureType.Gloss);
            }
        }

        bool FillInWh3Texture(TextureType type)
        {
            if (textures.ContainsKey(type))
                return false;

            var path = MissingTextureResolver.FindWh3Texture(packFileService, sourceMaterial, type);
            if (path == null)
                return false;

            textures[type] = path;
            return true;
        }

        var hasRmvAlpha = false;
        var rmvAlpha = false;
        if (sourceMaterial is WeightedMaterial weightedMaterial
            && weightedMaterial.IntParams.TryGet(WeightedParamterIds.IntParams_Alpha_index, out var rmvAlphaValue))
        {
            hasRmvAlpha = true;
            rmvAlpha = rmvAlphaValue == 1;
        }

        return new ComplexMeshMaterial(
            sourceMaterial,
            wsModelMaterial,
            wsModelMaterialPath,
            new ReadOnlyDictionary<TextureType, string>(textures),
            wsModelMaterial != null || hasRmvAlpha,
            wsModelMaterial?.Alpha ?? rmvAlpha);
    }
}