using DawnOfWar4.AssetPipeline;
using Shared.GameFormats.RigidModel;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4InstalledMeshExtractionTests
{
    [Fact]
    public void ScanAndConvert_ExtractsAdmechSkull_WhenDemoInstallExists()
    {
        var root = Environment.GetEnvironmentVariable("DOW4_DEMO_ROOT")
            ?? @"C:\Program Files (x86)\Steam\steamapps\common\Warhammer 40,000 Dawn of War IV Demo";
        if (!Directory.Exists(root))
            return;

        var id = new D4AssetId("base", "Addressables/Base/8552cf51b39d9bbb90213a71dd8353d2.bundle",
            "CAB-7e6947f3556b95c6305b7eea286cfda9", 5693848521131735481, 43);
        using var scanner = new D4UnityAssetScanner();
        var candidate = scanner.FindMesh(root, id);
        var mesh = scanner.ReadMesh(root, candidate.Id);
        var bytes = D4Rmv2Converter.ConvertStaticMesh(mesh);
        var reloaded = ModelFactory.Create().Load(bytes);

        Assert.Equal("admechskull", mesh.Name);
        Assert.Equal(740, mesh.Positions.Count);
        Assert.Single(mesh.SubMeshes);
        Assert.Equal(1u, reloaded.Header.LodCount);
        Assert.Equal(1u, reloaded.LodHeaders[0].MeshCount);
        Assert.Equal(740, reloaded.ModelList[0][0].Mesh.VertexList.Length);
        Assert.Equal(mesh.SubMeshes[0].Indices.Count, reloaded.ModelList[0][0].Mesh.IndexList.Length);
    }
}
