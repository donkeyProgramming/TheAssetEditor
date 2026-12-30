using DawnOfWar4.AssetPipeline;
using Xunit;
using Xunit.Abstractions;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4BinaryCatalogV2Tests(ITestOutputHelper output)
{
    [InstalledDemoFact]
    public void Parse_InstalledCatalog_ResolvesRealDependencyLocations()
    {
        var root = InstalledDemoFactAttribute.Root;
        var path = Path.Combine(root, "Addressables", "Base", "catalog_base.bin");

        var catalog = D4BinaryCatalogV2.Parse(File.ReadAllBytes(path));
        Assert.NotEmpty(catalog.Keys);
        var withDependencies = catalog.Locations.Values.Where(x => x.DependencyOffsets.Count > 0).ToArray();
        Assert.NotEmpty(withDependencies);
        Assert.All(withDependencies.SelectMany(x => x.DependencyOffsets), id => Assert.True(catalog.Locations.ContainsKey(id)));
        var known = Assert.Single(catalog.Locations.Values, x => x.PrimaryKey == "allied_target_buff" &&
            x.InternalId == "Assets/Configs/Abilities/_autoAbilityInfo/allied_target_buff.asset");
        var dependencyNames = known.DependencyOffsets.Select(id => Path.GetFileName(catalog.Locations[id].InternalId!)).ToArray();
        Assert.Contains("1a4c33844698ce8a9be65862141a62a4.bundle", dependencyNames);
        Assert.Contains("8e1919263e32f7182fedd1b23b9e2867.bundle", dependencyNames);
        Assert.All(dependencyNames, name => Assert.True(File.Exists(Path.Combine(root, "Addressables", "Base", name))));
        var closure = catalog.GetDependencyClosure(known.Offset);
        Assert.Contains(closure, location => location.InternalId != null && location.InternalId.EndsWith("allied_target_buff.asset", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(closure, location => location.InternalId != null && location.InternalId.EndsWith("1a4c33844698ce8a9be65862141a62a4.bundle", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(closure, location => location.InternalId != null && location.InternalId.EndsWith("8e1919263e32f7182fedd1b23b9e2867.bundle", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(catalog.Keys, key => key.Value is string text && text == "allied_target_buff" && key.LocationOffsets.Contains(known.Offset));
        var bundle = Assert.Single(catalog.Locations.Values, x => x.InternalId != null &&
            x.InternalId.EndsWith("8552cf51b39d9bbb90213a71dd8353d2.bundle", StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(Path.Combine(root, "Addressables", "Base", Path.GetFileName(bundle.InternalId!))));
        using var scanner = new D4UnityAssetScanner();
        var selection = scanner.SelectCatalogBundles(root);
        Assert.Contains(selection.BundlePaths, selected => string.Equals(Path.GetFileName(selected),
            "8552cf51b39d9bbb90213a71dd8353d2.bundle", StringComparison.OrdinalIgnoreCase));
        Assert.All(selection.BundlePaths, selected => Assert.True(File.Exists(selected)));
        output.WriteLine($"Physical bundles: {selection.PhysicalBundleCount}; catalog bundle internal IDs: {selection.CatalogBundleInternalIdCount}; uniquely resolved files: {selection.BundlePaths.Count}; unresolved IDs: {selection.UnresolvedInternalIds.Count}; unselected physical files: {selection.UnlistedPhysicalBundleCount}");
        output.WriteLine($"Keys: {catalog.Keys.Count}; locations: {catalog.Locations.Count}; with dependencies: {withDependencies.Length}");
        foreach (var location in withDependencies.Where(x => x.DependencyOffsets.Count <= 3).Take(3))
            output.WriteLine($"{location.Offset}: {location.PrimaryKey} | {location.InternalId} -> {string.Join(", ", location.DependencyOffsets.Select(id => $"{id}: {catalog.Locations[id].InternalId}"))}");
    }

    [Fact]
    public void Parse_RejectsWrongVersionAndTruncatedInput()
    {
        Assert.Throws<InvalidDataException>(() => D4BinaryCatalogV2.Parse([]));
        var header = new byte[32];
        BitConverter.GetBytes(0x0de38942).CopyTo(header, 0);
        BitConverter.GetBytes(3).CopyTo(header, 4);
        Assert.Throws<InvalidDataException>(() => D4BinaryCatalogV2.Parse(header));
        BitConverter.GetBytes(2).CopyTo(header, 4);
        Assert.Throws<InvalidDataException>(() => D4BinaryCatalogV2.Parse(header));
    }

    [Fact]
    public void Parse_TraversesDirectDependencyLocationsAndRejectsBadArrays()
    {
        var bytes = MakeCatalog();
        var catalog = D4BinaryCatalogV2.Parse(bytes);
        var key = Assert.Single(catalog.Keys);
        Assert.Equal("hero", key.Value);
        var location = catalog.Locations[Assert.Single(key.LocationOffsets)];
        Assert.Equal("hero", location.PrimaryKey);
        Assert.Equal("Assets/hero", location.InternalId);
        var dependency = catalog.Locations[Assert.Single(location.DependencyOffsets)];
        Assert.Equal("Base/content.bundle", dependency.InternalId);
        Assert.Equal("UnityEngine.Object", dependency.ResourceType!.ClassName);
        Assert.Equal(new[] { location, dependency }, catalog.GetDependencyClosure(location.Offset));
        Assert.Single(catalog.FindStringKeys("hero"));

        var cyclicBytes = MakeCatalog();
        var cyclicCatalog = D4BinaryCatalogV2.Parse(cyclicBytes);
        var rootLocation = cyclicCatalog.Locations.Values.Single(x => x.PrimaryKey == "hero");
        var rootDependencyArray = BitConverter.ToUInt32(cyclicBytes, checked((int)rootLocation.Offset) + 12);
        BitConverter.GetBytes(rootLocation.Offset).CopyTo(cyclicBytes, checked((int)rootDependencyArray));
        var cyclic = D4BinaryCatalogV2.Parse(cyclicBytes);
        Assert.Single(cyclic.GetDependencyClosure(rootLocation.Offset));

        BitConverter.GetBytes(uint.MaxValue - 1).CopyTo(bytes, 32);
        Assert.Throws<InvalidDataException>(() => D4BinaryCatalogV2.Parse(bytes));
    }

    [Fact]
    public void ScannerSelectsOnlyResolvedCatalogBundlesAndReportsPhysicalCoverage()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var basePath = Path.Combine(root, "Addressables", "Base");
        Directory.CreateDirectory(basePath);
        File.WriteAllBytes(Path.Combine(basePath, "catalog_base.bin"), MakeCatalog());
        var catalogBundle = Path.Combine(basePath, "content.bundle");
        File.WriteAllBytes(catalogBundle, [1]);
        File.WriteAllBytes(Path.Combine(basePath, "not-listed.bundle"), []);

        try
        {
            using var scanner = new D4UnityAssetScanner();
            var selection = scanner.SelectCatalogBundles(root);
            Assert.Equal(1, selection.CatalogBundleInternalIdCount);
            Assert.Equal(catalogBundle, Assert.Single(selection.BundlePaths));
            Assert.Equal(catalogBundle, selection.ResolvedInternalIds["Base/content.bundle"]);
            Assert.Empty(selection.UnresolvedInternalIds);
            Assert.Equal(1, selection.UnlistedPhysicalBundleCount);

            var warnings = new List<string>();
            using var scanningScanner = new D4UnityAssetScanner(warnings.Add);
            Assert.Empty(scanningScanner.FindAssets(root, D4AssetTypes.Mesh, source: D4BundleScanSource.Catalog));
            Assert.Contains(warnings, warning => warning.Contains("falling back to all physical", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(warnings, warning => warning.Contains("not-listed.bundle", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Parse_RejectsCyclicDynamicString()
    {
        var bytes = MakeCatalog();
        var keys = BitConverter.ToUInt32(bytes, 8);
        var keyObject = BitConverter.ToUInt32(bytes, (int)keys);
        var stringObject = BitConverter.ToUInt32(bytes, (int)keyObject + 4);
        var stringId = BitConverter.ToUInt32(bytes, (int)stringObject);
        var locationArray = BitConverter.ToUInt32(bytes, (int)keys + 4);
        var location = BitConverter.ToUInt32(bytes, (int)locationArray);
        var node = (uint)bytes.Length;
        Array.Resize(ref bytes, bytes.Length + 8);
        BitConverter.GetBytes(stringId).CopyTo(bytes, (int)node);
        BitConverter.GetBytes(node | 0x40000000u).CopyTo(bytes, (int)node + 4);
        BitConverter.GetBytes(node | 0x40000000u).CopyTo(bytes, (int)location + 4);
        Assert.Throws<InvalidDataException>(() => D4BinaryCatalogV2.Parse(bytes));
    }

    private static byte[] MakeCatalog()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[32]);
        uint WriteString(string value)
        {
            var data = System.Text.Encoding.ASCII.GetBytes(value);
            writer.Write(data.Length);
            var offset = (uint)stream.Position;
            writer.Write(data);
            return offset;
        }
        uint WriteType(string name)
        {
            var assembly = WriteString("Example.Assembly");
            var typeName = WriteString(name);
            var offset = (uint)stream.Position;
            writer.Write(assembly);
            writer.Write(typeName);
            return offset;
        }
        var stringType = WriteType("System.String");
        var resourceType = WriteType("UnityEngine.Object");
        var hero = WriteString("hero");
        var internalId = WriteString("Assets/hero");
        var bundle = WriteString("Base/content.bundle");
        var provider = WriteString("Example.Provider");
        var dependency = (uint)stream.Position;
        foreach (var value in new[] { bundle, bundle, provider, uint.MaxValue, 0u, uint.MaxValue, resourceType })
            writer.Write(value);
        writer.Write(4u);
        var dependencies = (uint)stream.Position;
        writer.Write(dependency);
        var location = (uint)stream.Position;
        foreach (var value in new[] { hero, internalId, provider, dependencies, 0u, uint.MaxValue, resourceType })
            writer.Write(value);
        writer.Write(4u);
        var locations = (uint)stream.Position;
        writer.Write(location);
        var stringObject = (uint)stream.Position;
        writer.Write(hero);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        var keyObject = (uint)stream.Position;
        writer.Write(stringType);
        writer.Write(stringObject);
        writer.Write(8u);
        var keyArray = (uint)stream.Position;
        writer.Write(keyObject);
        writer.Write(locations);
        stream.Position = 0;
        writer.Write(0x0de38942u);
        writer.Write(2u);
        writer.Write(keyArray);
        return stream.ToArray();
    }
}

public sealed class InstalledDemoFactAttribute : FactAttribute
{
    public static string Root => Environment.GetEnvironmentVariable("DOW4_DEMO_ROOT") ??
        @"C:\Program Files (x86)\Steam\steamapps\common\Warhammer 40,000 Dawn of War IV Demo";

    public InstalledDemoFactAttribute()
    {
        if (!File.Exists(Path.Combine(Root, "Addressables", "Base", "catalog_base.bin")))
            Skip = "Set DOW4_DEMO_ROOT to the installed demo root.";
    }
}