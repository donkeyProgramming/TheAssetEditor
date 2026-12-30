using DawnOfWar4.AssetPipeline;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class UnityBundleInspectionTests
{
    [Fact]
    public void Inspect_UsesAssetsToolsNetAgainstARealD4Bundle_WhenInstalled()
    {
        var root = Environment.GetEnvironmentVariable("DOW4_DEMO_ROOT")
            ?? @"C:\Program Files (x86)\Steam\steamapps\common\Warhammer 40,000 Dawn of War IV Demo";
        var bundle = Path.Combine(root, "Addressables", "Base", "013fdccb6cdc9aa3ab088aefcf593414.bundle");
        if (!File.Exists(bundle))
            return;

        var result = UnityBundleInspector.Inspect(bundle);

        Assert.Equal(8u, result.BundleVersion);
        Assert.Equal("6000.3.23f1", result.UnityVersion);
        var serializedFile = Assert.Single(result.SerializedFiles);
        Assert.Equal(22u, serializedFile.FormatVersion);
        Assert.True(serializedFile.HasTypeTree);
        Assert.Contains("AssetBundle", serializedFile.ObjectTypes.Keys);
    }
}
