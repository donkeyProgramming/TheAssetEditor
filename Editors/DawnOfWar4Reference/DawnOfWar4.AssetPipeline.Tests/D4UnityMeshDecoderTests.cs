using System.Buffers.Binary;
using System.Numerics;
using AssetsTools.NET;
using DawnOfWar4.AssetPipeline;
using Xunit;

namespace DawnOfWar4.AssetPipeline.Tests;

public class D4UnityMeshDecoderTests
{
    [Fact]
    public void Decode_UsesImplicitStreamStrideForUnity6ChannelArray()
    {
        var vertexBytes = new byte[48];
        WriteVertex(vertexBytes, 0, 0, 0, 0);
        WriteVertex(vertexBytes, 12, 1, 0, 0);
        WriteVertex(vertexBytes, 24, 0, 1, 0);
        WriteVertex(vertexBytes, 36, 1, 1, 0);
        var mesh = CreateMeshField(vertexBytes);

        var decoded = UnityMeshDecoder.Decode(mesh, "fixture");

        Assert.Equal(4, decoded.Positions.Count);
        Assert.Equal(new Vector3(1, 1, 0), decoded.Positions[3]);
        Assert.Single(decoded.SubMeshes);
        Assert.Equal(new uint[] { 0, 1, 2, 1, 3, 2 }, decoded.SubMeshes[0].Indices);
    }

    [Theory]
    [InlineData("m_BindPose")]
    [InlineData("m_BoneNameHashes")]
    [InlineData("m_Skin")]
    [InlineData("m_BonesAABB")]
    [InlineData("m_VariableBoneCountWeights")]
    public void Decode_RejectsPopulatedSkinningArrays(string fieldName)
    {
        var mesh = CreateMeshField(new byte[48]);
        AddField(mesh, UIntArray(fieldName, 1));

        var exception = Assert.Throws<NotSupportedException>(() => UnityMeshDecoder.Decode(mesh, "fixture"));

        Assert.Contains(fieldName, exception.Message);
        Assert.Contains("skinning", exception.Message);
    }

    [Theory]
    [InlineData("m_BindPoses")]
    [InlineData("m_Weights")]
    [InlineData("m_BoneIndices")]
    public void Decode_RejectsPackedSkinningEvenWithUncompressedVertices(string fieldName)
    {
        var mesh = CreateMeshField(new byte[48]);
        AddField(mesh, Struct("m_CompressedMesh", Struct(fieldName, Value("m_NumItems", "UInt32", 1u))));

        var exception = Assert.Throws<NotSupportedException>(() => UnityMeshDecoder.Decode(mesh, "fixture"));

        Assert.Contains($"m_CompressedMesh.{fieldName}", exception.Message);
    }

    [Theory]
    [InlineData("vertices")]
    [InlineData("shapes")]
    [InlineData("channels")]
    [InlineData("fullWeights")]
    public void Decode_RejectsPopulatedBlendShapeArrays(string fieldName)
    {
        var mesh = CreateMeshField(new byte[48]);
        AddField(mesh, Struct("m_Shapes", WrappedArray(UIntArray(fieldName, 1))));

        var exception = Assert.Throws<NotSupportedException>(() => UnityMeshDecoder.Decode(mesh, "fixture"));

        Assert.Contains("blend shape", exception.Message);
    }

    [Fact]
    public void Decode_AllowsEmptyDeformationFields()
    {
        var mesh = CreateMeshField(new byte[48]);
        AddField(mesh, WrappedArray(UIntArray("m_BindPose")));
        AddField(mesh, Struct("m_VariableBoneCountWeights", ByteArray("m_Data", [])));
        AddField(mesh, Struct("m_Shapes", WrappedArray(UIntArray("vertices")), UIntArray("channels")));
        AddField(mesh, Struct("m_CompressedMesh", Struct("m_Weights", Value("m_NumItems", "UInt32", 0u))));

        Assert.Equal(4, UnityMeshDecoder.Decode(mesh, "fixture").Positions.Count);
    }

    [Fact]
    public void Decode_RejectsNonemptyWrappedSkinningBytes()
    {
        var mesh = CreateMeshField(new byte[48]);
        AddField(mesh, Struct("m_VariableBoneCountWeights", ByteArray("m_Data", [1])));

        Assert.Throws<NotSupportedException>(() => UnityMeshDecoder.Decode(mesh, "fixture"));
    }

    [Fact]
    public void Decode_UsesUnpaddedImplicitStrideAndAlignsNextStream()
    {
        var bytes = new byte[80];
        for (var i = 0; i < 4; i++)
        {
            for (var component = 0; component < 3; component++)
                BitConverter.GetBytes((Half)(i + component)).CopyTo(bytes, i * 6 + component * 2);
            WriteVertex(bytes, 32 + i * 12, 10 + i, 20 + i, 30 + i);
        }
        var mesh = CreateMeshField(bytes);
        var channelItems = mesh["m_VertexData"]["m_Channels"].Children[1].Children;
        var channelType = channelItems[0];
        channelItems[0] = Object(channelType, (byte)3, (byte)1, (byte)0, (byte)0);
        channelItems[1] = Object(channelType, (byte)3, (byte)0, (byte)1, (byte)0);

        var decoded = UnityMeshDecoder.Decode(mesh, "fixture");

        Assert.Equal(new Vector3(3, 4, 5), decoded.Positions[3]);
        Assert.Equal(new Vector3(13, 23, 33), decoded.Normals[3]);
    }

    [Fact]
    public void Decode_UsesExplicitPaddedStreamStride()
    {
        var bytes = new byte[68];
        for (var i = 0; i < 4; i++)
            WriteVertex(bytes, 4 + i * 16, i, i + 1, i + 2);
        var mesh = CreateMeshField(bytes);
        var streams = mesh["m_VertexData"]["m_Streams"].Children[1].Children;
        var streamType = Struct("StreamInfo", Value("offset", "UInt32", 0u), Value("stride", "UInt32", 0u));
        streams.Add(Object(streamType, 4u, 16u));

        var decoded = UnityMeshDecoder.Decode(mesh, "fixture");

        Assert.Equal(new Vector3(3, 4, 5), decoded.Positions[3]);
    }

    [Fact]
    public void Decode_RejectsUnsupportedActiveVertexChannel()
    {
        var mesh = CreateMeshField(new byte[48]);
        var channelItems = mesh["m_VertexData"]["m_Channels"].Children[1].Children;
        channelItems[12] = Object(channelItems[0], (byte)4, (byte)0, (byte)0, (byte)12);

        var exception = Assert.Throws<NotSupportedException>(() => UnityMeshDecoder.Decode(mesh, "fixture"));

        Assert.Contains("channel 12", exception.Message);
    }

    [Fact]
    public void Decode_HandlesNativeStyleSingleSubMeshArray()
    {
        var mesh = CreateMeshField(new byte[48]);
        var subMeshes = mesh["m_SubMeshes"];
        var element = subMeshes.Children[1].Children[0];
        element.TemplateField.Name = "data";
        subMeshes.Children.Clear();
        subMeshes.Children.Add(Struct("Array", element));

        var decoded = UnityMeshDecoder.Decode(mesh, "fixture");

        Assert.Single(decoded.SubMeshes);
        Assert.Equal(new uint[] { 0, 1, 2, 1, 3, 2 }, decoded.SubMeshes[0].Indices);
    }

    [Fact]
    public void Decode_AllowsExplicitGeometryOnlySkinning()
    {
        var mesh = CreateMeshField(new byte[48]);
        AddField(mesh, UIntArray("m_BindPose", 1));

        var decoded = UnityMeshDecoder.Decode(mesh, "fixture", allowGeometryOnly: true);

        Assert.Single(decoded.SubMeshes);
        Assert.Equal(4, decoded.Positions.Count);
    }

    private static void AddField(AssetTypeValueField parent, AssetTypeValueField child)
    {
        parent.Children.Add(child);
        parent.TemplateField.Children.Add(child.TemplateField);
    }

    private static AssetTypeValueField UIntArray(string name, params uint[] values) =>
        Array(name, Value("data", "UInt32", 0u), values.Select(value => Value("data", "UInt32", value)).ToArray());

    private static AssetTypeValueField WrappedArray(AssetTypeValueField array)
    {
        var name = array.TemplateField.Name;
        array.TemplateField.Name = "Array";
        return Struct(name, array);
    }

    private static void WriteVertex(byte[] data, int offset, float x, float y, float z)
    {
        BitConverter.GetBytes(x).CopyTo(data, offset);
        BitConverter.GetBytes(y).CopyTo(data, offset + 4);
        BitConverter.GetBytes(z).CopyTo(data, offset + 8);
    }

    private static AssetTypeValueField CreateMeshField(byte[] vertexBytes)
    {
        var channelType = Struct("ChannelInfo",
            Value("dimension", "UInt8", (byte)3), Value("format", "UInt8", (byte)0),
            Value("stream", "UInt8", (byte)0), Value("offset", "UInt8", (byte)0));
        var channels = Array("m_Channels", channelType,
            Enumerable.Range(0, 14).Select(index => index == 0
                ? Object(channelType, (byte)3, (byte)0, (byte)0, (byte)0)
                : Object(channelType, (byte)0, (byte)0, (byte)0, (byte)0)).ToArray());
        var vertexData = Struct("m_VertexData",
            Value("m_VertexCount", "UInt32", 4u), channels,
            Array("m_Streams", Struct("StreamInfo", Value("offset", "UInt32", 0u), Value("stride", "UInt32", 0u)), []),
            ByteArray("m_DataSize", vertexBytes));
        var indexBuffer = new byte[12];
        ushort[] indices = [0, 1, 2, 1, 3, 2];
        for (var index = 0; index < indices.Length; index++)
            BinaryPrimitives.WriteUInt16LittleEndian(indexBuffer.AsSpan(index * 2, 2), indices[index]);
        var subMeshType = Struct("SubMesh",
            Value("firstByte", "UInt32", 0u), Value("indexCount", "UInt32", 6u),
            Value("topology", "Int32", 0), Value("baseVertex", "UInt32", 0u));
        return Struct("Mesh",
            vertexData,
            ByteArray("m_IndexBuffer", indexBuffer),
            Value("m_IndexFormat", "Int32", 0),
            Array("m_SubMeshes", subMeshType, [Object(subMeshType, 0u, 6u, 0, 0u)]));
    }

    private static AssetTypeValueField Value(string name, string type, object value)
    {
        var field = type switch
        {
            "UInt8" => new AssetTypeValue((byte)value),
            "UInt32" => new AssetTypeValue((uint)value),
            "Int32" => new AssetTypeValue((int)value),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        return Node(name, type, field);
    }

    private static AssetTypeValueField ByteArray(string name, byte[] bytes) => Node(name, "TypelessData", new AssetTypeValue(AssetValueType.ByteArray, bytes));

    private static AssetTypeValueField Struct(string name, params AssetTypeValueField[] children) =>
        new() { TemplateField = new AssetTypeTemplateField { Name = name, Type = name, ValueType = AssetValueType.None, Children = children.Select(x => x.TemplateField).ToList() }, Children = children.ToList() };

    private static AssetTypeValueField Array(string name, AssetTypeValueField elementTemplate, AssetTypeValueField[] items)
    {
        var size = new AssetTypeValueField { TemplateField = new AssetTypeTemplateField { Name = "size", Type = "int", ValueType = AssetValueType.Int32 }, Value = new AssetTypeValue(items.Length), Children = [] };
        var data = new AssetTypeValueField { TemplateField = new AssetTypeTemplateField { Name = "data", Type = elementTemplate.TemplateField.Type, ValueType = AssetValueType.None, Children = [elementTemplate.TemplateField] }, Children = items.ToList() };
        return new AssetTypeValueField { TemplateField = new AssetTypeTemplateField { Name = name, Type = "Array", ValueType = AssetValueType.Array, IsArray = true, Children = [size.TemplateField, data.TemplateField] }, Value = new AssetTypeValue(AssetValueType.Array), Children = [size, data] };
    }

    private static AssetTypeValueField Object(AssetTypeValueField template, params object[] values)
    {
        var children = new AssetTypeValueField[template.TemplateField.Children.Count];
        for (var index = 0; index < children.Length; index++)
        {
            var childTemplate = template.TemplateField.Children[index];
            children[index] = childTemplate.ValueType switch
            {
                AssetValueType.UInt8 => Value(childTemplate.Name, "UInt8", values[index]),
                AssetValueType.UInt32 => Value(childTemplate.Name, "UInt32", values[index]),
                AssetValueType.Int32 => Value(childTemplate.Name, "Int32", values[index]),
                _ => throw new ArgumentOutOfRangeException()
            };
        }
        return Struct(template.TemplateField.Name, children);
    }

    private static AssetTypeValueField Node(string name, string type, AssetTypeValue value) =>
        new() { TemplateField = new AssetTypeTemplateField { Name = name, Type = type, ValueType = value.ValueType }, Value = value, Children = [] };
}
