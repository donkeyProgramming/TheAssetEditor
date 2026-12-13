using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.RigidModel.Types;

namespace GameWorld.Core.Rendering;

/// <summary>Stable identity for a texture in the pack-file model. It includes its owning container when known.</summary>
public sealed class TextureResourceKey : IEquatable<TextureResourceKey>
{
    private TextureResourceKey(string normalizedPath, IPackFileContainer? container)
    {
        NormalizedPath = normalizedPath;
        Container = container;
        ContainerIdentity = container == null
            ? "unowned"
            : $"{container.ContainerType}:{container.Name}:{container.SystemFilePath ?? string.Empty}";
        CacheKey = $"{ContainerIdentity}|{NormalizedPath}";
    }

    public string NormalizedPath { get; }
    public IPackFileContainer? Container { get; }
    public string ContainerIdentity { get; }
    public string CacheKey { get; }

    public static TextureResourceKey Create(string path, IPackFileService? packFileService = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var normalized = PathNormalization.NormalizeFileName(path);
        var file = packFileService?.FindFile(normalized);
        var container = file == null ? null : packFileService!.GetPackFileContainer(file);
        return new TextureResourceKey(normalized, container);
    }

    public static TextureResourceKey Create(PackFile file, IPackFileService packFileService)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(packFileService);
        var container = packFileService.GetPackFileContainer(file);
        var path = packFileService.TryGetFullPath(file);
        if (string.IsNullOrWhiteSpace(path))
            path = file.Name;
        return new TextureResourceKey(PathNormalization.NormalizeFileName(path), container);
    }

    public static TextureResourceKey Create(string path, IPackFileContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return new TextureResourceKey(PathNormalization.NormalizeFileName(path), container);
    }

    public bool Equals(TextureResourceKey? other) => other != null && CacheKey == other.CacheKey;
    public override bool Equals(object? obj) => Equals(obj as TextureResourceKey);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(CacheKey);
    public override string ToString() => CacheKey;

    public static string CreateArrayCacheKey(IReadOnlyList<TextureResourceKey> keys)
    {
        var unique = keys.Select(x => x.CacheKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return "array|" + string.Concat(unique.Select(x => $"{x.Length}:{x}|"));
    }
}

public enum TextureResolutionStatus
{
    Resolved,
    Missing,
    LoadFailed,
}

public enum TextureResolutionSource
{
    WsModelDeclared,
    MaterialDeclared,
    Rmv2Embedded,
    Wh2ToWh3Fallback,
    CapabilityDefault,
    MissingNoFallback,
}

public sealed class TextureResolutionResult
{
    public TextureResolutionResult(
        TextureType textureType,
        TextureResolutionStatus status,
        TextureResolutionSource source,
        string? path = null,
        string? fallbackReason = null)
    {
        TextureType = textureType;
        Status = status;
        Source = source;
        Path = string.IsNullOrWhiteSpace(path) ? null : path;
        FallbackReason = fallbackReason;
    }

    public TextureType TextureType { get; }
    public TextureResolutionStatus Status { get; }
    public TextureResolutionSource Source { get; }
    public string? Path { get; }
    public string? FallbackReason { get; }
}
