using System.Numerics;
using DawnOfWar4.AssetPipeline;
using Shared.GameFormats.RigidModel;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4Rmv2ConverterTests
{
    [Fact]
    public void ConvertStaticMesh_SplitsMoreThan65535IndicesIntoMultipleSections()
    {
        var triangle = new uint[] { 0, 1, 2 };
        var indices = Enumerable.Range(0, 21846).SelectMany(_ => triangle).Concat([0u, 1u, 2u]).ToArray();
        var mesh = new D4UnityMeshData("large_index_count", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ], [], [], [], [], [new D4UnitySubMesh(indices, 0)]);

        var bytes = D4Rmv2Converter.ConvertStaticMesh(mesh);
        var roundTrip = ModelFactory.Create().Load(bytes);

        Assert.True(roundTrip.LodHeaders[0].MeshCount >= 2);
        Assert.All(roundTrip.ModelList[0], model => Assert.True(model.Mesh.IndexList.Length <= 65535));
    }

    [Fact]
    public void ConvertStaticMesh_PreservesSubmeshesAndRoundTripsThroughRmvReader()
    {
        var mesh = new D4UnityMeshData(
            "tiny_mesh",
            [new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0)],
            [new Vector3(0, 0, 1), new Vector3(0, 0, 1), new Vector3(0, 0, 1), new Vector3(0, 0, 1)],
            [],
            [new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1)],
            [],
            [],
            [new D4UnitySubMesh([0, 1, 2], 0), new D4UnitySubMesh([1, 3, 2], 1)]);

        var bytes = D4Rmv2Converter.ConvertStaticMesh(mesh);
        var roundTrip = ModelFactory.Create().Load(bytes);

        Assert.Equal(1u, roundTrip.Header.LodCount);
        Assert.Equal(2u, roundTrip.LodHeaders[0].MeshCount);
        Assert.Equal(3, roundTrip.ModelList[0][0].Mesh.VertexList.Length);
        Assert.Equal(3, roundTrip.ModelList[0][1].Mesh.VertexList.Length);
        Assert.Equal(new ushort[] { 0, 1, 2 }, roundTrip.ModelList[0][0].Mesh.IndexList);
        Assert.Equal(new ushort[] { 0, 1, 2 }, roundTrip.ModelList[0][1].Mesh.IndexList);
    }

    [Fact]
    public void ConvertStaticMesh_RejectsChannelsWithWrongVertexCount()
    {
        var mesh = new D4UnityMeshData(
            "invalid_mesh",
            [Vector3.Zero, Vector3.One, Vector3.UnitX],
            [Vector3.UnitZ],
            [], [], [], [],
            [new D4UnitySubMesh([0, 1, 2], 0)]);

        Assert.Throws<InvalidDataException>(() => D4Rmv2Converter.ConvertStaticMesh(mesh));
    }

    [Fact]
    public void ConvertStaticMesh_RejectsMissingNormalsInsteadOfEmittingDegenerateGeometry()
    {
        var mesh = new D4UnityMeshData("missing_normals",
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY], [], [], [], [], [],
            [new D4UnitySubMesh([0, 1, 2], 0)]);

        Assert.Throws<NotSupportedException>(() => D4Rmv2Converter.ConvertStaticMesh(mesh));
    }

    [Fact]
    public void ConvertStaticMesh_RejectsNonFiniteVertexData()
    {
        var mesh = new D4UnityMeshData("invalid_values",
            [Vector3.Zero, new Vector3(float.NaN, 0, 0), Vector3.UnitY],
            [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ], [], [], [], [],
            [new D4UnitySubMesh([0, 1, 2], 0)]);

        Assert.Throws<InvalidDataException>(() => D4Rmv2Converter.ConvertStaticMesh(mesh));
    }
}
