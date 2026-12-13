using GameWorld.Core.Rendering.Materials.Shaders;
using GameWorld.Core.Services;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials;

public sealed class EffectiveModelMaterial
{
    public EffectiveModelMaterial(
        IRmvMaterial sourceMaterial,
        WsModelMaterialFile? wsModelMaterial,
        string? wsModelMaterialPath,
        IReadOnlyDictionary<TextureType, string> resolvedTexturePaths,
        CapabilityMaterialsEnum shaderPolicy,
        bool hasExplicitAlpha,
        bool alpha,
        IEnumerable<ResolutionDiagnostic>? resolutionDiagnostics = null)
        : this(sourceMaterial, wsModelMaterial, wsModelMaterialPath, resolvedTexturePaths,
            resolvedTexturePaths.ToDictionary(
                x => x.Key,
                x => new TextureResolutionResult(
                    x.Key,
                    string.IsNullOrWhiteSpace(x.Value) ? TextureResolutionStatus.Missing : TextureResolutionStatus.Resolved,
                    string.IsNullOrWhiteSpace(x.Value) ? TextureResolutionSource.MissingNoFallback : TextureResolutionSource.Rmv2Embedded,
                    x.Value)),
            shaderPolicy, hasExplicitAlpha, alpha, resolutionDiagnostics)
    {
    }

    public EffectiveModelMaterial(
        IRmvMaterial sourceMaterial,
        WsModelMaterialFile? wsModelMaterial,
        string? wsModelMaterialPath,
        IReadOnlyDictionary<TextureType, string> resolvedTexturePaths,
        IReadOnlyDictionary<TextureType, TextureResolutionResult> resolvedTextures,
        CapabilityMaterialsEnum shaderPolicy,
        bool hasExplicitAlpha,
        bool alpha,
        IEnumerable<ResolutionDiagnostic>? resolutionDiagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(sourceMaterial);

        SourceMaterial = sourceMaterial;
        WsModelMaterial = wsModelMaterial;
        WsModelMaterialPath = wsModelMaterialPath;
        ResolvedTexturePaths = resolvedTexturePaths;
        ResolvedTextures = resolvedTextures;
        ShaderPolicy = shaderPolicy;
        HasExplicitAlpha = hasExplicitAlpha;
        Alpha = alpha;
        ResolutionDiagnostics = new ResolutionDiagnostics(resolutionDiagnostics ?? []);
    }

    public IRmvMaterial SourceMaterial { get; }
    public WsModelMaterialFile? WsModelMaterial { get; }
    public string? WsModelMaterialPath { get; }
    public IReadOnlyDictionary<TextureType, string> ResolvedTexturePaths { get; }
    public IReadOnlyDictionary<TextureType, TextureResolutionResult> ResolvedTextures { get; }
    public CapabilityMaterialsEnum ShaderPolicy { get; }
    public bool HasExplicitAlpha { get; }
    public bool Alpha { get; }
    public ResolutionDiagnostics ResolutionDiagnostics { get; }
}

public interface ITexturePathResolver
{
    IReadOnlyDictionary<TextureType, string> Resolve(IRmvMaterial sourceMaterial, WsModelMaterialFile? wsModelMaterial);
    IReadOnlyDictionary<TextureType, TextureResolutionResult> ResolveTextures(IRmvMaterial sourceMaterial, WsModelMaterialFile? wsModelMaterial, string? wsModelMaterialPath = null)
        => Resolve(sourceMaterial, wsModelMaterial).ToDictionary(
            x => x.Key,
            x => new TextureResolutionResult(x.Key, TextureResolutionStatus.Resolved, TextureResolutionSource.Rmv2Embedded, x.Value));
}

public sealed class ModelTexturePathResolver : ITexturePathResolver
{
    private readonly IPackFileService? _packFileService;

    public ModelTexturePathResolver(IPackFileService? packFileService = null)
    {
        _packFileService = packFileService;
    }

    public IReadOnlyDictionary<TextureType, string> Resolve(IRmvMaterial sourceMaterial, WsModelMaterialFile? wsModelMaterial)
    {
        var resolved = ResolveTextures(sourceMaterial, wsModelMaterial);
        var textures = resolved
            .Where(x => x.Value.Status == TextureResolutionStatus.Resolved && x.Value.Path != null)
            .ToDictionary(x => x.Key, x => x.Value.Path!);
        return new System.Collections.ObjectModel.ReadOnlyDictionary<TextureType, string>(textures);
    }

    public IReadOnlyDictionary<TextureType, TextureResolutionResult> ResolveTextures(
        IRmvMaterial sourceMaterial,
        WsModelMaterialFile? wsModelMaterial,
        string? wsModelMaterialPath = null)
    {
        ArgumentNullException.ThrowIfNull(sourceMaterial);

        var results = new Dictionary<TextureType, TextureResolutionResult>();

        foreach (var texture in sourceMaterial.GetAllTextures())
        {
            if (!string.IsNullOrWhiteSpace(texture.Path))
            {
                results[texture.TexureType] = new TextureResolutionResult(
                    texture.TexureType,
                    TextureResolutionStatus.Resolved,
                    TextureResolutionSource.Rmv2Embedded,
                    texture.Path);
            }
        }

        if (wsModelMaterial != null)
        {
            foreach (var texture in wsModelMaterial.Textures)
            {
                if (!string.IsNullOrWhiteSpace(texture.Value))
                {
                    var source = string.IsNullOrWhiteSpace(wsModelMaterialPath)
                        ? TextureResolutionSource.WsModelDeclared
                        : TextureResolutionSource.MaterialDeclared;
                    results[texture.Key] = new TextureResolutionResult(
                        texture.Key,
                        TextureResolutionStatus.Resolved,
                        source,
                        texture.Value);
                }
            }
        }

        if (_packFileService != null)
        {
            if (!results.ContainsKey(TextureType.BaseColour))
                AddWh2Fallback(TextureType.BaseColour);
            if (!results.ContainsKey(TextureType.MaterialMap))
                AddWh2Fallback(TextureType.MaterialMap);
        }

        if (!results.ContainsKey(TextureType.BaseColour))
            results[TextureType.BaseColour] = new TextureResolutionResult(TextureType.BaseColour, TextureResolutionStatus.Missing, TextureResolutionSource.MissingNoFallback);
        if (!results.ContainsKey(TextureType.MaterialMap))
            results[TextureType.MaterialMap] = new TextureResolutionResult(TextureType.MaterialMap, TextureResolutionStatus.Missing, TextureResolutionSource.MissingNoFallback);

        void AddWh2Fallback(TextureType type)
        {
            var path = MissingTextureResolver.FindWh3Texture(_packFileService!, sourceMaterial, type);
            if (path != null)
            {
                results[type] = new TextureResolutionResult(type, TextureResolutionStatus.Resolved, TextureResolutionSource.Wh2ToWh3Fallback, path);
                if (type == TextureType.BaseColour)
                    results.Remove(TextureType.Diffuse);
                if (type == TextureType.MaterialMap)
                {
                    results.Remove(TextureType.Specular);
                    results.Remove(TextureType.Gloss);
                }
            }
        }

        return new System.Collections.ObjectModel.ReadOnlyDictionary<TextureType, TextureResolutionResult>(results);
    }
}

public interface ICapabilityShaderSelector
{
    CapabilityMaterialsEnum Select(Game game, IRmvMaterial sourceMaterial, WsModelMaterialFile? wsModelMaterial);
}

public sealed class CapabilityShaderSelector : ICapabilityShaderSelector
{
    public CapabilityMaterialsEnum Select(Game game, IRmvMaterial sourceMaterial, WsModelMaterialFile? wsModelMaterial)
    {
        var preferred = game is Game.Warhammer3 or Game.ThreeKingdoms
            ? CapabilityMaterialsEnum.MetalRoughPbr_Default
            : CapabilityMaterialsEnum.SpecGlossPbr_Default;

        if (wsModelMaterial != null)
        {
            if (game is Game.Warhammer3 or Game.ThreeKingdoms)
            {
                var shaderPath = wsModelMaterial.ShaderPath ?? string.Empty;
                var isEmissive = shaderPath.Contains("emissive", StringComparison.InvariantCultureIgnoreCase);
                var isPropEmissive = shaderPath.Contains("prop_emissive", StringComparison.InvariantCultureIgnoreCase);
                if (isEmissive && !isPropEmissive)
                    preferred = CapabilityMaterialsEnum.MetalRoughPbr_Emissive;
            }

            return preferred;
        }

        if (sourceMaterial is WeightedMaterial
            && (RmvMaterialUtil.IsDecal(sourceMaterial) || RmvMaterialUtil.IsDirt(sourceMaterial) || RmvMaterialUtil.IsSkin(sourceMaterial)))
            preferred = CapabilityMaterialsEnum.SpecGlossPbr_Advanced;

        return preferred;
    }
}

public interface IEffectiveModelMaterialResolver
{
    EffectiveModelMaterial Resolve(IRmvMaterial sourceMaterial, WsModelMaterialFile? wsModelMaterial = null, string? wsModelMaterialPath = null);
}

public sealed class EffectiveModelMaterialResolver : IEffectiveModelMaterialResolver
{
    private readonly ApplicationSettingsService _applicationSettings;
    private readonly ITexturePathResolver _texturePathResolver;
    private readonly ICapabilityShaderSelector _shaderSelector;

    public EffectiveModelMaterialResolver(
        ApplicationSettingsService applicationSettings,
        ITexturePathResolver texturePathResolver,
        ICapabilityShaderSelector shaderSelector)
    {
        _applicationSettings = applicationSettings;
        _texturePathResolver = texturePathResolver;
        _shaderSelector = shaderSelector;
    }

    public EffectiveModelMaterial Resolve(IRmvMaterial sourceMaterial, WsModelMaterialFile? wsModelMaterial = null, string? wsModelMaterialPath = null)
    {
        ArgumentNullException.ThrowIfNull(sourceMaterial);

        var texturePaths = _texturePathResolver.Resolve(sourceMaterial, wsModelMaterial);
        var resolvedTextures = _texturePathResolver.ResolveTextures(sourceMaterial, wsModelMaterial, wsModelMaterialPath);
        var shaderPolicy = _shaderSelector.Select(_applicationSettings.CurrentSettings.CurrentGame, sourceMaterial, wsModelMaterial);

        var hasRmvAlpha = false;
        var rmvAlpha = false;
        if (sourceMaterial is WeightedMaterial weightedMaterial
            && weightedMaterial.IntParams.TryGet(WeightedParamterIds.IntParams_Alpha_index, out var rmvAlphaValue))
        {
            hasRmvAlpha = true;
            rmvAlpha = rmvAlphaValue == 1;
        }

        return new EffectiveModelMaterial(
            sourceMaterial,
            wsModelMaterial,
            wsModelMaterialPath,
            texturePaths,
            resolvedTextures,
            shaderPolicy,
            wsModelMaterial != null || hasRmvAlpha,
            wsModelMaterial?.Alpha ?? rmvAlpha);
    }
}
