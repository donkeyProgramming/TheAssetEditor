using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace DawnOfWar4.AssetPipeline;

public sealed record D4BundleOwnership(D4AssetId MeshId, IReadOnlyList<string> BundlePaths, IReadOnlyList<string> ExternalSerializedFiles, IReadOnlyList<string> Diagnostics);

public sealed class D4AddressablesOwnershipScanner : IDisposable
{
    private readonly AssetsManager _manager = new();
    private bool _disposed;

    public D4BundleOwnership FindOwnership(string gameRoot, D4AssetId meshId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var root = Path.GetFullPath(gameRoot);
        var addressablesRoot = Path.Combine(root, "Addressables");
        var bundlePaths = new List<string>();
        var externalFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var diagnostics = new List<string>();

        foreach (var bundlePath in Directory.EnumerateFiles(addressablesRoot, "*.bundle", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
        {
            BundleFileInstance? bundle = null;
            try
            {
                using var stream = File.OpenRead(bundlePath);
                bundle = _manager.LoadBundleFile(stream, unpackIfPacked: false);
                var relative = Path.GetRelativePath(root, bundlePath).Replace(Path.DirectorySeparatorChar, '/');

                for (var fileIndex = 0; fileIndex < bundle.file.BlockAndDirInfo.DirectoryInfos.Count; fileIndex++)
                {
                    if (!bundle.file.IsAssetsFile(fileIndex))
                        continue;
                    var entry = bundle.file.BlockAndDirInfo.DirectoryInfos[fileIndex];
                    var assetsFile = _manager.LoadAssetsFileFromBundle(bundle, fileIndex, loadDeps: false);
                    foreach (var info in assetsFile.file.Metadata.AssetInfos.Where(x => x.TypeId == 142))
                    {
                        var assetBundle = _manager.GetBaseField(assetsFile, info);
                        var container = assetBundle["m_Container"];
                        if (!container.IsDummy)
                            InspectArray(container, externalFiles);
                        var preload = assetBundle["m_PreloadTable"];
                        if (!preload.IsDummy)
                            InspectArray(preload, externalFiles);
                    }
                }

                if (bundlePaths.Count == 0 && string.Equals(Path.GetFileName(bundlePath), Path.GetFileName(meshId.BundleRelativePath), StringComparison.OrdinalIgnoreCase))
                    bundlePaths.Add(relative);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                diagnostics.Add($"Could not inspect {relativeBundleName(bundlePath, root)}: {exception.Message}");
            }
            finally
            {
                if (bundle != null)
                    _manager.UnloadBundleFile(bundle);
            }
        }

        if (bundlePaths.Count == 0)
            diagnostics.Add("Selected mesh bundle was not found by physical filename during ownership scan.");
        return new D4BundleOwnership(meshId, bundlePaths, externalFiles.ToArray(), diagnostics);
    }

    private static void InspectArray(AssetTypeValueField field, ISet<string> externalFiles)
    {
        foreach (var child in field.Children)
        {
            foreach (var leaf in child.Children)
            {
                if (leaf.TemplateField.Name.Contains("asset", StringComparison.OrdinalIgnoreCase)
                    || leaf.TemplateField.Name.Contains("path", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        if (leaf.Value?.ValueType == AssetValueType.String)
                            externalFiles.Add(leaf.AsString);
                    }
                    catch
                    {
                        // Leaf has no string value; continue recursively.
                    }
                }
            }
        }
    }

    private static string relativeBundleName(string bundlePath, string root) =>
        Path.GetRelativePath(root, bundlePath).Replace(Path.DirectorySeparatorChar, '/');

    public void Dispose()
    {
        if (_disposed)
            return;
        _manager.UnloadAllBundleFiles();
        _disposed = true;
    }
}
