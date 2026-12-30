using AssetsTools.NET;
using AssetsTools.NET.Extra;
using DawnOfWar4.AssetPipeline;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4UnityAssetScannerTests
{
    [Fact]
    public void TextureMetadataIncludesMipCountWithoutRequiringPixelData()
    {
        var id = new D4AssetId("base", "Addressables/Base/test.bundle", "CAB-test", 5, 28);
        var field = Struct(Int("m_Width", 256), Int("m_Height", 128), Int("m_TextureFormat", 10), Int("m_MipCount", 9));

        var asset = D4UnityAssetScanner.CreateIndexedAsset(id, field);

        Assert.Equal("unnamed_5", asset.Name);
        Assert.Equal("Texture2D", asset.TypeName);
        Assert.Equal(256, asset.Width);
        Assert.Equal(128, asset.Height);
        Assert.Equal(10, asset.TextureFormat);
        Assert.Equal(9, asset.MipCount);
    }

    [Fact]
    public void MissingTextureMetadataRemainsUnknown()
    {
        var id = new D4AssetId("base", "test.bundle", "CAB-test", 6, 28);
        var asset = D4UnityAssetScanner.CreateIndexedAsset(id, Struct());

        Assert.Null(asset.Width);
        Assert.Null(asset.Height);
        Assert.Null(asset.TextureFormat);
        Assert.Null(asset.MipCount);
    }

    [Fact]
    public void CancellationFromProgressStopsBeforeScanning()
    {
        using var scanner = new D4UnityAssetScanner();
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => scanner.IndexBundles(Path.GetTempPath(), ["not-present.bundle"],
            progress: _ => cancellation.Cancel(), cancellationToken: cancellation.Token));
    }

    [Fact]
    public void UnreadableBundleIsReportedAndDoesNotAbortScan()
    {
        var path = Path.GetTempFileName();
        try
        {
            var warnings = new List<string>();
            using var scanner = new D4UnityAssetScanner(warnings.Add);
            var assets = scanner.IndexBundles(Path.GetTempPath(), [path]);
            Assert.Empty(assets);
            Assert.Single(warnings);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SharedIndexFindsSameMeshWithOrWithoutTextureFilter_WhenDemoIsInstalled()
    {
        var root = Environment.GetEnvironmentVariable("DOW4_DEMO_ROOT")
            ?? @"C:\Program Files (x86)\Steam\steamapps\common\Warhammer 40,000 Dawn of War IV Demo";
        var bundle = Path.Combine(root, "Addressables", "Base", "8552cf51b39d9bbb90213a71dd8353d2.bundle");
        if (!File.Exists(bundle))
            return;
        using var scanner = new D4UnityAssetScanner();
        var all = scanner.IndexBundles(root, [bundle]);
        var meshes = scanner.IndexBundles(root, [bundle], D4AssetTypes.Mesh);

        Assert.Contains(meshes, x => x.Name == "admechskull");
        Assert.Equal(all.Where(x => x.TypeName == "Mesh"), meshes);

        var texture = Assert.Single(all.Where(x => x.TypeName == "Texture2D" && x.MipCount > 0).Take(1));
        var manager = new AssetsManager();
        using var stream = File.OpenRead(bundle);
        var bundleFile = manager.LoadBundleFile(stream, unpackIfPacked: false);
        try
        {
            var entryIndex = bundleFile.file.GetFileIndex(texture.Id.SerializedFileName);
            var assetsFile = manager.LoadAssetsFileFromBundle(bundleFile, entryIndex, loadDeps: false);
            var info = assetsFile.file.Metadata.AssetInfos.Single(x => x.PathId == texture.Id.PathId && x.TypeId == 28);
            var field = manager.GetBaseField(assetsFile, info);
            Assert.Equal(field["m_MipCount"].AsInt, texture.MipCount);
            Assert.Equal(field["m_Width"].AsInt, texture.Width);
            Assert.Equal(field["m_Height"].AsInt, texture.Height);
            Assert.Equal(field["m_TextureFormat"].AsInt, texture.TextureFormat);
        }
        finally
        {
            manager.UnloadAllBundleFiles();
        }
    }

    private static AssetTypeValueField Int(string name, int value) => new()
    {
        TemplateField = new AssetTypeTemplateField { Name = name, Type = "int", ValueType = AssetValueType.Int32 },
        Value = new AssetTypeValue(value),
        Children = []
    };

    private static AssetTypeValueField Struct(params AssetTypeValueField[] children) => new()
    {
        TemplateField = new AssetTypeTemplateField { Name = "Texture2D", Type = "Texture2D", ValueType = AssetValueType.None, Children = children.Select(x => x.TemplateField).ToList() },
        Children = children.ToList()
    };
}