using DawnOfWar4.AssetPipeline;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4AddressablesCatalogTests
{
    [Fact]
    public void Inspect_ValidatesBinaryCatalogHeaderAndHash()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var basePath = Path.Combine(root, "Addressables", "Base");
        Directory.CreateDirectory(basePath);
        var catalogPath = Path.Combine(basePath, "catalog_base.bin");
        var hashPath = Path.Combine(basePath, "catalog_base.hash");
        var bytes = new byte[36];
        BitConverter.GetBytes(0x0de38942).CopyTo(bytes, 0);
        BitConverter.GetBytes(2).CopyTo(bytes, 4);
        BitConverter.GetBytes(36).CopyTo(bytes, 8);
        File.WriteAllBytes(catalogPath, bytes);
        File.WriteAllText(hashPath, "test-catalog-hash-value-1234567890");
        try
        {
            var catalog = D4AddressablesCatalog.Inspect(root);
            Assert.Equal(36, catalog.Size);
            Assert.Equal("test-catalog-hash-value-1234567890", catalog.CatalogHash);
            Assert.Equal(catalogPath, catalog.Path);
            Assert.Equal(hashPath, catalog.HashPath);
            Assert.Equal(0x0de38942, catalog.Magic);
            Assert.Equal(2, catalog.FormatVersion);
            Assert.Equal(36, catalog.ThirdHeaderWord);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Inspect_RejectsNonAddressablesHeader()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var basePath = Path.Combine(root, "Addressables", "Base");
        Directory.CreateDirectory(basePath);
        File.WriteAllBytes(Path.Combine(basePath, "catalog_base.bin"), new byte[32]);
        try
        {
            Assert.Throws<InvalidDataException>(() => D4AddressablesCatalog.Inspect(root));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
