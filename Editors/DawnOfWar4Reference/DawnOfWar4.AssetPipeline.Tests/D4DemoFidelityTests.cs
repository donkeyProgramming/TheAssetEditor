using System.Buffers.Binary;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using DawnOfWar4.AssetPipeline;
using Shared.GameFormats.RigidModel;
using Xunit;
using Xunit.Abstractions;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4DemoFidelityTests(ITestOutputHelper output)
{
    private static readonly string s_root = Environment.GetEnvironmentVariable("DOW4_DEMO_ROOT")
        ?? @"C:\Program Files (x86)\Steam\steamapps\common\Warhammer 40,000 Dawn of War IV Demo";
    private const string Bundle = "Addressables/Base/8552cf51b39d9bbb90213a71dd8353d2.bundle";
    private const string SerializedFile = "CAB-7e6947f3556b95c6305b7eea286cfda9";
    private const long PathId = 5693848521131735481;

    [DemoFact]
    public void ConvertedSkull_MatchesIndependentSourceBuffers()
    {
        var manager = new AssetsManager();
        var bundle = manager.LoadBundleFile(Path.Combine(s_root, Bundle), unpackIfPacked: false);
        try
        {
            var file = manager.LoadAssetsFileFromBundle(bundle, bundle.file.GetFileIndex(SerializedFile), loadDeps: false);
            var info = file.file.Metadata.AssetInfos.Single(x => x.PathId == PathId);
            var source = manager.GetBaseField(file, info);
            var vertexData = source["m_VertexData"];
            Assert.Equal(740u, vertexData["m_VertexCount"].AsUInt);
            var channels = Items(vertexData["m_Channels"]);
            AssertChannel(channels[0], 3, 0, 0);
            AssertChannel(channels[1], 4, 1, 12);
            AssertChannel(channels[2], 4, 1, 20);
            AssertChannel(channels[4], 2, 0, 28);
            AssertChannel(channels[5], 2, 0, 36);
            Assert.All(channels.Where((_, i) => i is not (0 or 1 or 2 or 4 or 5)), c => Assert.Equal(0, c["dimension"].AsInt & 15));
            var stream = source["m_StreamData"];
            Assert.Equal(32560u, stream["size"].AsUInt);
            Assert.EndsWith(SerializedFile + ".resS", stream["path"].AsString);
            var submesh = Assert.Single(Items(source["m_SubMeshes"]));
            Assert.Equal(0u, submesh["firstByte"].AsUInt);
            Assert.Equal(2172u, submesh["indexCount"].AsUInt);
            Assert.Equal(0u, submesh["baseVertex"].AsUInt);
            Assert.Equal(0, submesh["topology"].AsInt);
            Assert.Equal(0, source["m_IndexFormat"].AsInt);
            var indices = source["m_IndexBuffer"].Children[0].AsByteArray;
            var resourceIndex = bundle.file.GetFileIndex(SerializedFile + ".resS");
            Assert.True(resourceIndex >= 0);
            bundle.file.GetFileRange(resourceIndex, out var resourceOffset, out var resourceLength);
            Assert.True(stream["offset"].AsULong + stream["size"].AsUInt <= (ulong)resourceLength);
            bundle.file.DataReader.Position = resourceOffset + checked((long)stream["offset"].AsULong);
            var data = bundle.file.DataReader.ReadBytes((int)stream["size"].AsUInt);
            using var scanner = new D4UnityAssetScanner();
            var mesh = scanner.ReadMesh(s_root, new D4AssetId("base", Bundle, SerializedFile, PathId, 43));
            var model = Assert.Single(Assert.Single(ModelFactory.Create().Load(D4Rmv2Converter.ConvertStaticMesh(mesh)).ModelList));
            Assert.Equal(740, model.Mesh.VertexList.Length);
            Assert.Equal(2172, model.Mesh.IndexList.Length);
            for (var i = 0; i < model.Mesh.IndexList.Length; i++)
                Assert.Equal(BinaryPrimitives.ReadUInt16LittleEndian(indices.AsSpan(i * 2, 2)), model.Mesh.IndexList[i]);

            float maxPositionError = 0, maxDirectionError = 0, maxUvError = 0;
            for (var i = 0; i < model.Mesh.VertexList.Length; i++)
            {
                var start = i * 44;
                var vertex = model.Mesh.VertexList[i];
                for (var c = 0; c < 3; c++)
                {
                    maxPositionError = Math.Max(maxPositionError, Math.Abs(Float(data, start + c * 4) - Component(vertex.Position, c)));
                    maxDirectionError = Math.Max(maxDirectionError, Math.Abs(Half(data, start + 12 + c * 2) - Component(vertex.Normal, c)));
                    maxDirectionError = Math.Max(maxDirectionError, Math.Abs(Half(data, start + 20 + c * 2) - Component(vertex.Tangent, c)));
                }
                Assert.Equal(0f, Half(data, start + 18));
                var normal = new System.Numerics.Vector3(Half(data, start + 12), Half(data, start + 14), Half(data, start + 16));
                var tangent = new System.Numerics.Vector3(Half(data, start + 20), Half(data, start + 22), Half(data, start + 24));
                var handedness = Half(data, start + 26);
                Assert.True(handedness == -1 || handedness == 1);
                var bitangent = System.Numerics.Vector3.Cross(normal, tangent) * handedness;
                for (var c = 0; c < 3; c++)
                {
                    var sourceBitangent = c switch { 0 => bitangent.X, 1 => bitangent.Y, _ => bitangent.Z };
                    maxDirectionError = Math.Max(maxDirectionError, Math.Abs(sourceBitangent - Component(vertex.BiNormal, c)));
                }
                for (var c = 0; c < 2; c++)
                {
                    maxUvError = Math.Max(maxUvError, Math.Abs(Float(data, start + 28 + c * 4) - Component(vertex.Uv, c)));
                    maxUvError = Math.Max(maxUvError, Math.Abs(Float(data, start + 36 + c * 4) - Component(vertex.Uv1, c)));
                }
            }
            output.WriteLine($"Maximum component errors: position={maxPositionError}, normal/tangent/bitangent={maxDirectionError}, UV={maxUvError}.");
            Assert.InRange(maxPositionError, 0, 0.002f);
            Assert.InRange(maxDirectionError, 0, 0.009f);
            Assert.InRange(maxUvError, 0, 0.002f);
        }
        finally
        {
            manager.UnloadAllBundleFiles();
        }
    }

    [DemoFact]
    public void Skull_HasTwoLocalStaticRendererUsagesWithNonIdentityScale()
    {
        var manager = new AssetsManager();
        var bundle = manager.LoadBundleFile(Path.Combine(s_root, Bundle), unpackIfPacked: false);
        try
        {
            var file = manager.LoadAssetsFileFromBundle(bundle, bundle.file.GetFileIndex(SerializedFile), loadDeps: false);
            var infos = file.file.Metadata.AssetInfos;
            AssetTypeValueField Field(long id) => manager.GetBaseField(file, infos.Single(x => x.PathId == id));
            int TypeOf(long id) => infos.Single(x => x.PathId == id).TypeId;
            var filters = file.file.Metadata.AssetInfos.Where(x => x.TypeId == 33).ToArray();
            var parentIds = new HashSet<long>();
            var count = 0;
            foreach (var filter in filters)
            {
                var field = manager.GetBaseField(file, filter);
                var meshRef = field["m_Mesh"];
                if (!meshRef.IsDummy && meshRef["m_FileID"].AsInt == 0 && meshRef["m_PathID"].AsLong == PathId)
                {
                    count++;
                    var gameObjectId = field["m_GameObject"]["m_PathID"].AsLong;
                    var gameObject = Field(gameObjectId);
                    Assert.Equal("deco_admechsign-vertigus-A_01", gameObject["m_Name"].AsString);
                    var components = Items(gameObject["m_Component"]).Select(x => x["component"]["m_PathID"].AsLong).ToArray();
                    var transform = Field(Assert.Single(components, id => TypeOf(id) == 4));
                    var renderer = Field(Assert.Single(components, id => TypeOf(id) == 23));
                    var scale = transform["m_LocalScale"];
                    Assert.InRange(scale["x"].AsFloat, 1.09065f, 1.09068f);
                    Assert.Equal(scale["x"].AsFloat, scale["y"].AsFloat);
                    Assert.Equal(scale["x"].AsFloat, scale["z"].AsFloat);
                    Assert.Equal(0, transform["m_Father"]["m_FileID"].AsInt);
                    parentIds.Add(transform["m_Father"]["m_PathID"].AsLong);
                    var material = Assert.Single(Items(renderer["m_Materials"]));
                    Assert.Equal(0, material["m_FileID"].AsInt);
                    Assert.Equal(-2899867137697379170L, material["m_PathID"].AsLong);
                    Assert.Equal(0, renderer["m_AdditionalVertexStreams"]["m_PathID"].AsLong);
                }
            }
            Assert.Equal(2, count);
            Assert.Equal(2, parentIds.Count);
            Assert.DoesNotContain(0, parentIds);
        }
        finally
        {
            manager.UnloadAllBundleFiles();
        }
    }

    private static void AssertChannel(AssetTypeValueField channel, int dimension, int format, int offset)
    {
        Assert.Equal(dimension, channel["dimension"].AsInt & 15);
        Assert.Equal(format, channel["format"].AsInt);
        Assert.Equal(0, channel["stream"].AsInt);
        Assert.Equal(offset, channel["offset"].AsInt);
    }

    private static float Float(byte[] bytes, int offset) => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset, 4)));
    private static float Half(byte[] bytes, int offset) => (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2)));
    private static float Component(Microsoft.Xna.Framework.Vector4 value, int index) => index switch { 0 => value.X, 1 => value.Y, 2 => value.Z, _ => value.W };
    private static float Component(Microsoft.Xna.Framework.Vector3 value, int index) => index switch { 0 => value.X, 1 => value.Y, _ => value.Z };
    private static float Component(Microsoft.Xna.Framework.Vector2 value, int index) => index == 0 ? value.X : value.Y;

    private static IReadOnlyList<AssetTypeValueField> Items(AssetTypeValueField field)
    {
        if (field.Children.Count == 1 && field.Children[0].TemplateField.Name == "Array")
            field = field.Children[0];
        if (field.Children.Count == 2 && field.Children[0].TemplateField.Name == "size")
            return field.Children[1].Children;
        return field.Children;
    }

    private sealed class DemoFactAttribute : FactAttribute
    {
        public DemoFactAttribute()
        {
            if (!File.Exists(Path.Combine(s_root, Bundle)))
                Skip = "DOW4 demo sample bundle not found; set DOW4_DEMO_ROOT to the installation root.";
        }
    }
}