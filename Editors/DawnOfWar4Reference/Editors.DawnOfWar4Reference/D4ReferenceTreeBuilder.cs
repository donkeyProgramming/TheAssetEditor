using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DawnOfWar4.AssetPipeline;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Editors.DawnOfWar4Reference;

internal static class D4ReferenceTreeBuilder
{
    private const int CacheSchemaVersion = 1;

    public sealed record D4CacheEnvelope(int Version, string Key, IReadOnlyList<D4CachedEntry> Entries);
    public sealed record D4CachedEntry(string DirectoryPath, string FileName, byte[] Data);

    public static IReadOnlyList<NewPackFileEntry> Build(string gameRoot, D4TreeViewFilter filter, CancellationToken cancellationToken, IProgress<TaskProgress>? progress = null, Action<string>? warning = null)
    {
        var types = D4AssetTypes.None;
        if (filter.IsVisible("Mesh"))
            types |= D4AssetTypes.Mesh;
        if (filter.IsVisible("Texture2D"))
            types |= D4AssetTypes.Texture2D;
        using var scanner = new D4UnityAssetScanner(warning);
        var assets = scanner.FindAssets(gameRoot, types,
            item => progress?.Report(new TaskProgress("Scanning Unity bundles", Path.GetFileName(item.BundlePath), item.BundleIndex, item.BundleCount)),
            cancellationToken, D4BundleScanSource.Catalog);
        return BuildEntries(assets, cancellationToken);
    }

    internal static IReadOnlyList<NewPackFileEntry> BuildEntries(IEnumerable<D4IndexedAsset> assets, CancellationToken cancellationToken = default)
    {
        var results = new List<NewPackFileEntry>();
        foreach (var asset in assets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var extension = asset.TypeName == "Mesh" ? ".d4mesh" : ".d4texture";
            var suffix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(asset.Id.StableId)))[..16];
            var fileName = Sanitize(asset.Name) + "_" + suffix + extension;
            var descriptor = new D4ReferenceAssetDescriptor(1, asset.Id, asset.TypeName, asset.Name,
                asset.Width, asset.Height, asset.TextureFormat, asset.MipCount);
            var file = PackFile.CreateFromBytes(fileName, descriptor.Serialize());
            results.Add(new NewPackFileEntry(asset.TypeName == "Mesh" ? "Meshes" : "Textures", file));
            if (asset.TypeName == "Mesh")
            {
                var hierarchyDescriptor = new D4ReferenceAssetDescriptor(1, asset.Id, "Hierarchy", asset.Name)
                {
                    HierarchyUsageCount = 0,
                    HasHierarchyUsages = false
                };
                var hierarchyFile = PackFile.CreateFromBytes(fileName[..^".d4mesh".Length] + ".d4hierarchy", hierarchyDescriptor.Serialize());
                results.Add(new NewPackFileEntry("Hierarchies", hierarchyFile));
            }
        }
        return results;
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var safe = new string(value.Select(c => invalid.Contains(c) || c is '/' or '\\' ? '_' : c).ToArray()).Trim();
        return safe.Length == 0 ? "unnamed" : safe.Length <= 90 ? safe : safe[..90];
    }

    public static IReadOnlyList<NewPackFileEntry>? TryLoadCache(string cachePath, string key)
    {
        if (!File.Exists(cachePath))
            return null;
        try
        {
            var envelope = JsonSerializer.Deserialize<D4CacheEnvelope>(File.ReadAllBytes(cachePath));
            if (envelope?.Version != CacheSchemaVersion || !string.Equals(envelope.Key, key, StringComparison.Ordinal))
                return null;
            return envelope.Entries.Select(entry => new NewPackFileEntry(entry.DirectoryPath,
                PackFile.CreateFromBytes(entry.FileName, entry.Data))).ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return null;
        }
    }

    public static void SaveCache(string cachePath, string key, IReadOnlyList<NewPackFileEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            var cached = entries.Select(entry => new D4CachedEntry(entry.DirectoyPath, entry.PackFile.Name, entry.PackFile.DataSource.ReadData())).ToArray();
            var envelope = new D4CacheEnvelope(CacheSchemaVersion, key, cached);
            var temporary = cachePath + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(envelope));
            File.Move(temporary, cachePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Cache writes are best-effort; a failed cache must not prevent mounting.
        }
    }
}
