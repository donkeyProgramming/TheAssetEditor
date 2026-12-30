using DawnOfWar4.AssetPipeline;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class InstallationInspectorTests
{
    [Fact]
    public void Inspect_RejectsFolderWithoutBaseCatalog()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Assert.Throws<FileNotFoundException>(() => InstallationInspector.Inspect(root));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Inspect_ReportsUnityBundleHeaderAndInstallationVersion()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var addressables = Path.Combine(root, "Addressables", "Base");
        Directory.CreateDirectory(addressables);
        File.WriteAllText(Path.Combine(root, "version.txt"), "1.2.3\nlocal-demo");
        File.WriteAllBytes(Path.Combine(addressables, "catalog_base.bin"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(addressables, "catalog_base.hash"), new byte[32]);
        var bundlePath = Path.Combine(addressables, "sample.bundle");
        using (var stream = File.Create(bundlePath))
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("UnityFS\0"));
            writer.Write(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(8u));
            writer.Write(System.Text.Encoding.ASCII.GetBytes("5.x.x\0"));
            writer.Write(System.Text.Encoding.ASCII.GetBytes("6000.3.23f1\0"));
        }

        try
        {
            var installation = InstallationInspector.Inspect(root);
            Assert.Equal("1.2.3", installation.BuildVersion);
            Assert.Equal("local-demo", installation.BuildLabel);
            var bundle = Assert.Single(installation.Bundles);
            Assert.Equal(8u, bundle.UnityFsVersion);
            Assert.Equal("6000.3.23f1", bundle.EngineVersion);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
