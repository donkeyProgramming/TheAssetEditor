using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace DawnOfWar4.AssetPipeline;

public sealed record D4HierarchyUsage(D4AssetId RendererId, D4AssetId GameObjectId, D4AssetId TransformId,
    string GameObjectName, bool IsSkinned, IReadOnlyList<string> AncestorNames);

public sealed record D4VisualHierarchy(D4AssetId RequestedMeshId, IReadOnlyList<D4HierarchyUsage> Usages,
    IReadOnlyList<string> Diagnostics);

public sealed class D4VisualHierarchyScanner : IDisposable
{
    private const int TransformClassId = 4;
    private const int MeshFilterClassId = 33;
    private const int SkinnedMeshRendererClassId = 137;
    private readonly AssetsManager _manager = new();
    private bool _disposed;

    public D4VisualHierarchy FindHierarchy(string gameRoot, D4AssetId meshId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var root = Path.GetFullPath(gameRoot);
        var bundlePath = Path.GetFullPath(Path.Combine(root, meshId.BundleRelativePath));
        if (!File.Exists(bundlePath))
            throw new FileNotFoundException("Mesh bundle was not found.", bundlePath);

        using var stream = File.OpenRead(bundlePath);
        var bundle = _manager.LoadBundleFile(stream, unpackIfPacked: false);
        try
        {
            var relativePath = Path.GetRelativePath(root, bundlePath).Replace(Path.DirectorySeparatorChar, '/');
            var entryIndex = bundle.file.GetFileIndex(meshId.SerializedFileName);
            if (entryIndex < 0)
                throw new KeyNotFoundException($"SerializedFile '{meshId.SerializedFileName}' was not found in the selected bundle.");

            var assetsFile = _manager.LoadAssetsFileFromBundle(bundle, entryIndex, loadDeps: false);
            var infos = assetsFile.file.Metadata.AssetInfos;
            var usages = new List<D4HierarchyUsage>();

            foreach (var rendererInfo in infos.Where(x => x.TypeId is MeshFilterClassId or SkinnedMeshRendererClassId))
            {
                var renderer = _manager.GetBaseField(assetsFile, rendererInfo);
                var meshPPtr = renderer["m_Mesh"];
                if (meshPPtr.IsDummy || meshPPtr["m_PathID"].AsLong != meshId.PathId)
                    continue;

                var gameObjectPPtr = renderer["m_GameObject"];
                if (gameObjectPPtr.IsDummy || gameObjectPPtr["m_FileID"].AsInt != 0)
                    continue;
                var gameObjectPathId = gameObjectPPtr["m_PathID"].AsLong;
                var gameObjectInfo = infos.SingleOrDefault(x => x.PathId == gameObjectPathId && x.TypeId == 1);
                if (gameObjectInfo == null)
                    continue;

                var gameObject = _manager.GetBaseField(assetsFile, gameObjectInfo);
                var gameObjectName = gameObject["m_Name"].IsDummy ? "<unnamed>" : gameObject["m_Name"].AsString;
                var transformId = FindTransform(assetsFile, infos, gameObject);
                if (transformId == null)
                    continue;

                if (transformId is not { } transformIdValue)
                    continue;
                var ancestors = GetAncestors(assetsFile, infos, transformIdValue);
                var rendererId = new D4AssetId("base", relativePath, meshId.SerializedFileName, rendererInfo.PathId, rendererInfo.TypeId);
                var gameObjectId = new D4AssetId("base", relativePath, meshId.SerializedFileName, gameObjectPathId, 1);
                usages.Add(new D4HierarchyUsage(rendererId, gameObjectId, transformIdValue,
                    gameObjectName, rendererInfo.TypeId == SkinnedMeshRendererClassId,
                    ancestors));
            }

            IReadOnlyList<string> diagnostics = usages.Count == 0
                ? ["No MeshFilter or SkinnedMeshRenderer in this SerializedFile references the selected Mesh."]
                : [$"Resolved {usages.Count} renderer usage(s).", "Ancestor chains are local to the same SerializedFile; cross-file PPtrs need separate dependency resolution."];
            return new D4VisualHierarchy(meshId, usages, diagnostics);
        }
        finally
        {
            _manager.UnloadBundleFile(bundle);
        }
    }

    public D4VisualHierarchy FindHierarchyAcrossBundles(string gameRoot, D4AssetId meshId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var root = Path.GetFullPath(gameRoot);
        var addressablesRoot = Path.Combine(root, "Addressables");
        var usages = new List<D4HierarchyUsage>();

        foreach (var bundlePath in Directory.EnumerateFiles(addressablesRoot, "*.bundle", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
        {
            BundleFileInstance? bundle = null;
            try
            {
                using var stream = File.OpenRead(bundlePath);
                bundle = _manager.LoadBundleFile(stream, unpackIfPacked: false);
                var relativePath = Path.GetRelativePath(root, bundlePath).Replace(Path.DirectorySeparatorChar, '/');

                for (var fileIndex = 0; fileIndex < bundle.file.BlockAndDirInfo.DirectoryInfos.Count; fileIndex++)
                {
                    if (!bundle.file.IsAssetsFile(fileIndex))
                        continue;
                    var entry = bundle.file.BlockAndDirInfo.DirectoryInfos[fileIndex];
                    var assetsFile = _manager.LoadAssetsFileFromBundle(bundle, fileIndex, loadDeps: false);
                    var infos = assetsFile.file.Metadata.AssetInfos;

                    foreach (var rendererInfo in infos.Where(x => x.TypeId is 33 or 137))
                    {
                        var renderer = _manager.GetBaseField(assetsFile, rendererInfo);
                        var meshPPtr = renderer["m_Mesh"];
                        if (meshPPtr.IsDummy || meshPPtr["m_PathID"].AsLong != meshId.PathId)
                            continue;

                        var gameObjectPPtr = renderer["m_GameObject"];
                        if (gameObjectPPtr.IsDummy || gameObjectPPtr["m_FileID"].AsInt != 0)
                            continue;
                        var gameObjectPathId = gameObjectPPtr["m_PathID"].AsLong;
                        var gameObjectInfo = infos.SingleOrDefault(x => x.PathId == gameObjectPathId && x.TypeId == 1);
                        if (gameObjectInfo == null)
                            continue;

                        var gameObject = _manager.GetBaseField(assetsFile, gameObjectInfo);
                        var gameObjectName = gameObject["m_Name"].IsDummy ? "<unnamed>" : gameObject["m_Name"].AsString;
                        var transformId = FindTransform(assetsFile, infos, gameObject);
                        if (transformId is not { } transformIdValue)
                            continue;

                        var ancestors = GetAncestors(assetsFile, infos, transformIdValue);
                        var rendererId = new D4AssetId("base", relativePath, entry.Name, rendererInfo.PathId, rendererInfo.TypeId);
                        var gameObjectId = new D4AssetId("base", relativePath, entry.Name, gameObjectPathId, 1);
                        usages.Add(new D4HierarchyUsage(rendererId, gameObjectId, transformIdValue,
                            gameObjectName, rendererInfo.TypeId == 137, ancestors));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                // Continue scanning; unrelated UnityFS bundles may contain unsupported object types.
            }
            finally
            {
                if (bundle != null)
                    _manager.UnloadBundleFile(bundle);
            }
        }

        IReadOnlyList<string> diagnostics = usages.Count == 0
            ? ["No bundle-contained MeshFilter or SkinnedMeshRenderer PPtr matched the selected Mesh PathID.", "A prefab/scene dependency may hold the renderer in a separate catalog bundle."]
            : [$"Resolved {usages.Count} cross-bundle renderer usage(s)."];
        return new D4VisualHierarchy(meshId, usages.DistinctBy(x => x.RendererId.StableId).ToArray(), diagnostics);
    }

    private D4AssetId? FindTransform(AssetsFileInstance assetsFile, IList<AssetFileInfo> infos, AssetTypeValueField gameObject)
    {
        var components = gameObject["m_Component"];
        if (components.IsDummy)
            return null;
        foreach (var item in components.Children)
        {
            var component = item.Children.Count == 1 ? item.Children[0] : item;
            var pptr = component["component"];
            if (pptr.IsDummy)
                pptr = component;
            var fileId = pptr["m_FileID"];
            var pathId = pptr["m_PathID"];
            if (!fileId.IsDummy && fileId.AsInt == 0 && !pathId.IsDummy && infos.Any(x => x.PathId == pathId.AsLong && x.TypeId == TransformClassId))
                return new D4AssetId("base", "", "", pathId.AsLong, TransformClassId);
        }
        return null;
    }

    private IReadOnlyList<string> GetAncestors(AssetsFileInstance assetsFile, IList<AssetFileInfo> infos, D4AssetId transformId)
    {
        var names = new List<string>();
        var visited = new HashSet<long>();
        var current = transformId.PathId;
        while (visited.Add(current))
        {
            var transformInfo = infos.SingleOrDefault(x => x.PathId == current && x.TypeId == TransformClassId);
            if (transformInfo == null)
                break;
            var transform = _manager.GetBaseField(assetsFile, transformInfo);
            var gameObjectPPtr = transform["m_GameObject"];
            if (!gameObjectPPtr.IsDummy && gameObjectPPtr["m_FileID"].AsInt == 0)
            {
                var gameObjectInfo = infos.SingleOrDefault(x => x.PathId == gameObjectPPtr["m_PathID"].AsLong && x.TypeId == 1);
                if (gameObjectInfo != null)
                {
                    var gameObject = _manager.GetBaseField(assetsFile, gameObjectInfo);
                    names.Add(gameObject["m_Name"].IsDummy ? "<unnamed>" : gameObject["m_Name"].AsString);
                }
            }

            var father = transform["m_Father"];
            if (father.IsDummy || father["m_FileID"].AsInt != 0)
                break;
            var fatherPathId = father["m_PathID"].AsLong;
            if (fatherPathId == 0)
                break;
            current = fatherPathId;
        }
        return names;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _manager.UnloadAllBundleFiles();
        _disposed = true;
    }
}
