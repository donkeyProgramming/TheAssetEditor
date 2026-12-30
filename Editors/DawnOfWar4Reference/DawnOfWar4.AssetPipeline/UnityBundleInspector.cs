using AssetsTools.NET.Extra;

namespace DawnOfWar4.AssetPipeline;

public sealed record D4SerializedFileInfo(string Name, uint FormatVersion, string UnityVersion, bool HasTypeTree, int ObjectCount, IReadOnlyDictionary<string, int> ObjectTypes);

public sealed record D4BundleInspection(string Path, uint BundleVersion, string UnityVersion, long BundleSize, IReadOnlyList<string> Entries, IReadOnlyList<D4SerializedFileInfo> SerializedFiles);

public static class UnityBundleInspector
{
    public static D4BundleInspection Inspect(string bundlePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundlePath);
        var fullPath = Path.GetFullPath(bundlePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("Bundle file not found.", fullPath);

        var manager = new AssetsManager();
        try
        {
            var bundle = manager.LoadBundleFile(fullPath, unpackIfPacked: false);
            var entries = bundle.file.GetAllFileNames();
            var serializedFiles = new List<D4SerializedFileInfo>();
            for (var index = 0; index < bundle.file.BlockAndDirInfo.DirectoryInfos.Count; index++)
            {
                var entry = bundle.file.BlockAndDirInfo.DirectoryInfos[index];
                if (!bundle.file.IsAssetsFile(index))
                    continue;

                var assetFile = manager.LoadAssetsFileFromBundle(bundle, index, loadDeps: false);
                var metadata = assetFile.file.Metadata;
                var objectTypes = metadata.AssetInfos
                    .Select(x => GetUnityTypeName(x.TypeId))
                    .GroupBy(x => x, StringComparer.Ordinal)
                    .OrderBy(x => x.Key, StringComparer.Ordinal)
                    .ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);
                serializedFiles.Add(new D4SerializedFileInfo(entry.Name, assetFile.file.Header.Version,
                    metadata.UnityVersion, metadata.TypeTreeEnabled, metadata.AssetInfos.Count, objectTypes));
            }

            return new D4BundleInspection(fullPath, bundle.file.Header.Version, bundle.file.Header.EngineVersion,
                new FileInfo(fullPath).Length, entries, serializedFiles);
        }
        finally
        {
            manager.UnloadAllBundleFiles();
        }
    }

    private static string GetUnityTypeName(int classId) => classId switch
    {
        1 => "GameObject",
        4 => "Transform",
        21 => "Material",
        23 => "MeshRenderer",
        28 => "Texture2D",
        33 => "MeshFilter",
        43 => "Mesh",
        137 => "SkinnedMeshRenderer",
        142 => "AssetBundle",
        _ => $"ClassId:{classId}"
    };
}
