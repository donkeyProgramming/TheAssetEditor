using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace DawnOfWar4.AssetPipeline;

public sealed record D4MeshAsset(D4AssetId Id, string Name, long PathId, string BundlePath, string SerializedFileName);

[Flags]
public enum D4AssetTypes
{
    None = 0,
    Mesh = 1,
    Texture2D = 2,
    All = Mesh | Texture2D
}

public sealed record D4IndexedAsset(D4AssetId Id, string Name, int? Width = null, int? Height = null, int? TextureFormat = null, int? MipCount = null)
{
    public string TypeName => Id.ClassId == 43 ? "Mesh" : "Texture2D";
}

public sealed record D4IndexProgress(string BundlePath, int BundleIndex, int BundleCount);
public sealed record D4CatalogBundleSelection(string CatalogPath, IReadOnlyList<string> BundlePaths,
    IReadOnlyDictionary<string, string> ResolvedInternalIds, IReadOnlyList<string> UnresolvedInternalIds,
    int CatalogBundleInternalIdCount, int PhysicalBundleCount)
{
    public int UnlistedPhysicalBundleCount => Math.Max(0, PhysicalBundleCount - BundlePaths.Count);
}

public enum D4BundleScanSource
{
    Catalog,
    AllPhysicalBundles
}

public sealed class D4UnityAssetScanner : IDisposable
{
    private const int MeshClassId = 43;
    private const int Texture2DClassId = 28;
    private readonly AssetsManager _manager = new();
    private readonly Action<string>? _warning;
    private bool _disposed;

    public D4UnityAssetScanner(Action<string>? warning = null) => _warning = warning;

    public IReadOnlyList<D4MeshAsset> FindMeshes(string gameRoot, string? nameQuery = null, CancellationToken cancellationToken = default)
    {
        return FindAssets(gameRoot, D4AssetTypes.Mesh, cancellationToken: cancellationToken)
            .Where(x => nameQuery == null || x.Name.Contains(nameQuery, StringComparison.OrdinalIgnoreCase))
            .Select(x => ToMeshAsset(gameRoot, x))
            .ToArray();
    }

    public D4CatalogBundleSelection SelectCatalogBundles(string gameRoot)
    {
        ThrowIfDisposed();
        var root = Path.GetFullPath(gameRoot);
        var addressablesRoot = Path.Combine(root, "Addressables");
        if (!Directory.Exists(addressablesRoot))
            throw new DirectoryNotFoundException($"Addressables directory was not found: {addressablesRoot}");
        var catalogPath = Path.Combine(addressablesRoot, "Base", "catalog_base.bin");
        if (!File.Exists(catalogPath))
            throw new FileNotFoundException("Base Addressables catalog was not found.", catalogPath);

        var catalog = D4BinaryCatalogV2.Parse(File.ReadAllBytes(catalogPath));
        var physicalPaths = Directory.EnumerateFiles(addressablesRoot, "*.bundle", SearchOption.AllDirectories).ToArray();
        var byFileName = physicalPaths.GroupBy(path => Path.GetFileName(path) ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var bundleIds = catalog.Locations.Values
            .Select(location => location.InternalId)
            .Where(internalId => internalId != null && internalId.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var unresolved = new List<string>();
        foreach (var internalId in bundleIds)
        {
            var relative = internalId!.Replace('\\', '/');
            var directPath = Path.GetFullPath(Path.Combine(addressablesRoot, relative));
            if (IsWithin(addressablesRoot, directPath) && File.Exists(directPath))
            {
                resolved.Add(internalId!, directPath);
                continue;
            }

            var fileName = Path.GetFileName(relative) ?? string.Empty;
            if (byFileName.TryGetValue(fileName, out var matches) && matches.Length == 1)
                resolved.Add(internalId!, matches[0]);
            else
                unresolved.Add(internalId);
        }

        return new D4CatalogBundleSelection(catalogPath,
            resolved.Values.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            resolved, unresolved.Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            bundleIds.Length, physicalPaths.Length);
    }

    public IReadOnlyList<D4IndexedAsset> FindAssets(string gameRoot, D4AssetTypes types = D4AssetTypes.All,
        Action<D4IndexProgress>? progress = null, CancellationToken cancellationToken = default,
        D4BundleScanSource source = D4BundleScanSource.AllPhysicalBundles)
    {
        ThrowIfDisposed();
        var root = Path.GetFullPath(gameRoot);
        var addressablesRoot = Path.Combine(root, "Addressables");
        if (!Directory.Exists(addressablesRoot))
            throw new DirectoryNotFoundException($"Addressables directory was not found: {addressablesRoot}");
        cancellationToken.ThrowIfCancellationRequested();

        IEnumerable<string> bundlePaths;
        if (source == D4BundleScanSource.AllPhysicalBundles)
        {
            _warning?.Invoke("Scanning every physical Addressables bundle by explicit request; this may include bundles not reachable from catalog keys.");
            bundlePaths = Directory.EnumerateFiles(addressablesRoot, "*.bundle", SearchOption.AllDirectories);
        }
        else
        {
            try
            {
                var selection = SelectCatalogBundles(root);
                if (selection.UnresolvedInternalIds.Count > 0 || selection.UnlistedPhysicalBundleCount > 0)
                {
                    _warning?.Invoke($"Catalog coverage is not exhaustive ({selection.UnresolvedInternalIds.Count} unresolved internal ID(s), {selection.UnlistedPhysicalBundleCount} physical bundle(s) not selected); falling back to all physical Addressables bundles to avoid omitting assets.");
                    bundlePaths = Directory.EnumerateFiles(addressablesRoot, "*.bundle", SearchOption.AllDirectories);
                }
                else
                {
                    bundlePaths = selection.BundlePaths;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                _warning?.Invoke($"Catalog-driven bundle selection failed ({exception.Message}); falling back to all physical Addressables bundles. Results may include unreferenced bundles and may still be incomplete.");
                bundlePaths = Directory.EnumerateFiles(addressablesRoot, "*.bundle", SearchOption.AllDirectories);
            }
        }

        return IndexBundles(root, bundlePaths, types, progress, cancellationToken);
    }

    private static bool IsWithin(string root, string path) =>
        path.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Path.GetFullPath(root), path, StringComparison.OrdinalIgnoreCase);

    internal IReadOnlyList<D4IndexedAsset> IndexBundles(string gameRoot, IEnumerable<string> bundlePaths, D4AssetTypes types = D4AssetTypes.All, Action<D4IndexProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();
        var root = Path.GetFullPath(gameRoot);
        var bundles = bundlePaths.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var results = new List<D4IndexedAsset>();
        for (var index = 0; index < bundles.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Invoke(new D4IndexProgress(bundles[index], index, bundles.Length));
            cancellationToken.ThrowIfCancellationRequested();
            ScanBundle(root, bundles[index], types, results, cancellationToken);
        }
        return results.DistinctBy(x => x.Id.StableId, StringComparer.Ordinal)
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Id.StableId, StringComparer.Ordinal)
            .ToArray();
    }

    public D4MeshAsset FindMesh(string gameRoot, D4AssetId id, CancellationToken cancellationToken = default)
    {
        return FindMeshById(gameRoot, id, cancellationToken) ?? throw new KeyNotFoundException($"Mesh ID was not found: {id.StableId}");
    }

    public D4MeshAsset? FindMeshById(string gameRoot, D4AssetId id, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        var root = Path.GetFullPath(gameRoot);
        var bundlePath = Path.GetFullPath(Path.Combine(root, id.BundleRelativePath));
        if (!bundlePath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Mesh ID points outside the game installation.");
        var matches = new List<D4IndexedAsset>();
        ScanBundle(root, bundlePath, D4AssetTypes.Mesh, matches, cancellationToken, id);
        var match = matches.SingleOrDefault();
        return match == null ? null : ToMeshAsset(root, match);
    }

    public D4UnityMeshData ReadMesh(string gameRoot, D4AssetId id, CancellationToken cancellationToken = default, bool allowGeometryOnly = false)
    {
        ThrowIfDisposed();
        var root = Path.GetFullPath(gameRoot);
        var bundlePath = Path.GetFullPath(Path.Combine(root, id.BundleRelativePath));
        if (!bundlePath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Mesh ID points outside the game installation.");
        if (!File.Exists(bundlePath))
            throw new FileNotFoundException("Mesh bundle was not found.", bundlePath);

        cancellationToken.ThrowIfCancellationRequested();
        using var stream = File.OpenRead(bundlePath);
        var bundle = _manager.LoadBundleFile(stream, unpackIfPacked: false);
        try
        {
            for (var index = 0; index < bundle.file.BlockAndDirInfo.DirectoryInfos.Count; index++)
            {
                if (!bundle.file.IsAssetsFile(index))
                    continue;
                var entry = bundle.file.BlockAndDirInfo.DirectoryInfos[index];
                if (!string.Equals(entry.Name, id.SerializedFileName, StringComparison.Ordinal))
                    continue;

                var assetsFile = _manager.LoadAssetsFileFromBundle(bundle, index, loadDeps: false);
                var assetInfo = assetsFile.file.Metadata.AssetInfos.SingleOrDefault(x => x.PathId == id.PathId && x.TypeId == MeshClassId);
                if (assetInfo == null)
                    throw new KeyNotFoundException($"Mesh PathID {id.PathId} was not found in {entry.Name}.");

                var field = _manager.GetBaseField(assetsFile, assetInfo);
                var actualName = ReadName(field);
                var vertexData = field["m_VertexData"];
                if (vertexData.IsDummy)
                    throw new NotSupportedException($"Mesh '{actualName}' has no m_VertexData.");
                if (field["m_CompressedMesh.m_Vertices.m_NumItems"].IsDummy == false && field["m_CompressedMesh.m_Vertices.m_NumItems"].AsUInt > 0)
                    throw new NotSupportedException($"Mesh '{actualName}' stores geometry in compressed m_CompressedMesh data; compressed mesh decoding is not implemented.");
                var streamData = field["m_StreamData"];
                var streamedVertexData = streamData.IsDummy || streamData["size"].IsDummy || streamData["size"].AsUInt == 0
                    ? null
                    : ReadStreamedData(bundle, streamData["path"].AsString, streamData["offset"].AsULong, streamData["size"].AsUInt, actualName);
                return UnityMeshDecoder.Decode(field, actualName, streamedVertexData, allowGeometryOnly);
            }
            throw new KeyNotFoundException($"SerializedFile '{id.SerializedFileName}' was not found in the selected bundle.");
        }
        finally
        {
            _manager.UnloadBundleFile(bundle);
        }
    }

    private void ScanBundle(string root, string bundlePath, D4AssetTypes types, List<D4IndexedAsset> output, CancellationToken cancellationToken, D4AssetId? selectedId = null)
    {
        if (!File.Exists(bundlePath))
            return;

        BundleFileInstance? bundle = null;
        FileStream? stream = null;
        try
        {
            stream = File.OpenRead(bundlePath);
            bundle = _manager.LoadBundleFile(stream, unpackIfPacked: false);
            var relativePath = Path.GetRelativePath(root, bundlePath).Replace(Path.DirectorySeparatorChar, '/');
            for (var index = 0; index < bundle.file.BlockAndDirInfo.DirectoryInfos.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!bundle.file.IsAssetsFile(index))
                    continue;
                var entry = bundle.file.BlockAndDirInfo.DirectoryInfos[index];
                var assetsFile = _manager.LoadAssetsFileFromBundle(bundle, index, loadDeps: false);
                foreach (var info in assetsFile.file.Metadata.AssetInfos)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if ((info.TypeId != MeshClassId || !types.HasFlag(D4AssetTypes.Mesh)) &&
                        (info.TypeId != Texture2DClassId || !types.HasFlag(D4AssetTypes.Texture2D)))
                        continue;
                    if (selectedId != null && info.PathId != selectedId.PathId)
                        continue;
                    if (selectedId != null && !string.Equals(entry.Name, selectedId.SerializedFileName, StringComparison.Ordinal))
                        continue;

                    var id = new D4AssetId("base", relativePath, entry.Name, info.PathId, info.TypeId);
                    if (selectedId != null && !string.Equals(id.StableId, selectedId.StableId, StringComparison.Ordinal))
                        continue;
                    try
                    {
                        output.Add(CreateIndexedAsset(id, _manager.GetBaseField(assetsFile, info)));
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception exception) when (selectedId == null)
                    {
                        _warning?.Invoke($"Could not index {id.StableId}: {exception.Message}");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (selectedId == null)
        {
            // Some Addressables bundles contain data AssetsTools.NET cannot interpret. Continue indexing other bundles.
            _warning?.Invoke($"Could not scan {Path.GetFileName(bundlePath)}: {exception.Message}");
        }
        finally
        {
            if (bundle != null)
                _manager.UnloadBundleFile(bundle);
            stream?.Dispose();
        }
    }

    internal static D4IndexedAsset CreateIndexedAsset(D4AssetId id, AssetTypeValueField field)
    {
        var nameField = field["m_Name"];
        var name = nameField.IsDummy || string.IsNullOrWhiteSpace(nameField.AsString)
            ? $"unnamed_{id.PathId}"
            : nameField.AsString.Trim();
        if (id.ClassId != Texture2DClassId)
            return new D4IndexedAsset(id, name);
        return new D4IndexedAsset(id, name, OptionalInt(field, "m_Width"), OptionalInt(field, "m_Height"),
            OptionalInt(field, "m_TextureFormat"), OptionalInt(field, "m_MipCount"));
    }

    private static int? OptionalInt(AssetTypeValueField field, string name)
    {
        var value = field[name];
        return value.IsDummy || value.Value == null ? null : value.AsInt;
    }

    private static D4MeshAsset ToMeshAsset(string gameRoot, D4IndexedAsset asset) =>
        new(asset.Id, asset.Name, asset.Id.PathId, Path.GetFullPath(Path.Combine(gameRoot, asset.Id.BundleRelativePath)), asset.Id.SerializedFileName);

    private static string ReadName(AssetTypeValueField field)
    {
        var name = field["m_Name"];
        return name.IsDummy || string.IsNullOrWhiteSpace(name.AsString) ? "<unnamed mesh>" : name.AsString;
    }

    private static byte[] ReadStreamedData(BundleFileInstance bundle, string streamPath, ulong streamOffset, uint streamSize, string meshName)
    {
        if (string.IsNullOrWhiteSpace(streamPath))
            throw new InvalidDataException($"Mesh '{meshName}' has streamed data size {streamSize} but an empty stream path.");
        if (streamSize > int.MaxValue)
            throw new NotSupportedException($"Mesh '{meshName}' streamed range is too large ({streamSize} bytes).");

        var internalPath = streamPath.Replace('\\', '/');
        var entryName = Path.GetFileName(internalPath);
        var entryIndex = bundle.file.GetFileIndex(entryName);
        if (entryIndex < 0)
            entryIndex = bundle.file.GetFileIndex(Path.GetFileNameWithoutExtension(entryName));
        if (entryIndex < 0)
            throw new FileNotFoundException($"Mesh '{meshName}' streamed resource '{entryName}' was not found in bundle {bundle.name}.");

        bundle.file.GetFileRange(entryIndex, out var resourceOffset, out var resourceLength);
        if (streamOffset > (ulong)resourceLength || streamSize > (ulong)resourceLength - streamOffset)
            throw new InvalidDataException($"Mesh '{meshName}' streamed range [{streamOffset}, {streamOffset + streamSize}) exceeds resource '{entryName}' ({resourceLength} bytes).");

        lock (bundle.file.DataReader)
        {
            bundle.file.DataReader.Position = resourceOffset + checked((long)streamOffset);
            return bundle.file.DataReader.ReadBytes((int)streamSize);
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        if (_disposed)
            return;
        _manager.UnloadAllBundleFiles();
        _disposed = true;
    }
}
