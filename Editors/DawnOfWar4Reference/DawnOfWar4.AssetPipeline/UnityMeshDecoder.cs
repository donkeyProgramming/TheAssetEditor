using System.Numerics;
using AssetsTools.NET;

namespace DawnOfWar4.AssetPipeline;

public static class UnityMeshDecoder
{
    private sealed record Channel(int Index, int Dimension, int Format, int Stream, int Offset);
    private sealed record Stream(int Offset, int Stride);

    public static D4UnityMeshData Decode(AssetTypeValueField mesh, string name, byte[]? streamedVertexData = null, bool allowGeometryOnly = false)
    {
        RejectUnsupportedDeformation(mesh, name, allowGeometryOnly);

        var vertexData = mesh["m_VertexData"];
        if (vertexData.IsDummy)
            throw new NotSupportedException($"Mesh '{name}' does not contain m_VertexData; compressed-only meshes are not supported.");

        var vertexCount = checked((int)vertexData["m_VertexCount"].AsUInt);
        var data = streamedVertexData ?? ReadByteArray(vertexData["m_DataSize"]);
        var channelFields = GetArrayItems(vertexData["m_Channels"]);
        var channels = channelFields.Select((field, index) => new Channel(
            index,
            ReadInt(field["dimension"]) & 0xF,
            ReadInt(field["format"]),
            ReadInt(field["stream"]),
            ReadInt(field["offset"]))).ToArray();
        foreach (var channel in channels)
        {
            if (channel.Dimension > 0 && channel.Index >= 6)
            {
                if (allowGeometryOnly && channel.Index >= 12)
                    continue;
                throw new NotSupportedException($"Mesh '{name}' contains unsupported vertex channel {channel.Index}; skinning and additional UV channels cannot be silently discarded.");
            }
        }
        var streamFields = vertexData["m_Streams"];
        var streamItems = streamFields.IsDummy ? [] : GetArrayItems(streamFields);
        var streams = streamItems
            .Where(field => !field["offset"].IsDummy && !field["stride"].IsDummy && field["offset"].Value != null && field["stride"].Value != null)
            .Select(field => new Stream(checked((int)field["offset"].AsUInt), checked((int)field["stride"].AsUInt)))
            .ToArray();
        if (streams.Length == 0)
        {
            (channels, streams) = BuildImplicitStreams(channels, vertexCount);
        }

        var decoded = new Dictionary<int, float[]>();
        foreach (var channel in channels)
        {
            if (channel.Dimension == 0)
                continue;
            if (channel.Stream < 0 || channel.Stream >= streams.Length)
                throw new InvalidDataException($"Mesh '{name}' channel {channel.Index} references missing stream {channel.Stream}.");
            var stream = streams[channel.Stream];
            decoded[channel.Index] = DecodeChannel(name, data, vertexCount, stream.Offset, stream.Stride, channel.Offset, channel.Dimension, channel.Format);
        }

        var positions = decoded.TryGetValue(0, out var positionValues) ? ToVector3Array(positionValues, FindDimension(channels, 0), name, "position") : throw new NotSupportedException($"Mesh '{name}' has no position channel.");
        var normals = decoded.TryGetValue(1, out var normalValues) ? ToVector3Array(normalValues, FindDimension(channels, 1), name, "normal") : [];
        var tangents = decoded.TryGetValue(2, out var tangentValues) ? ToVector4Array(tangentValues, FindDimension(channels, 2), name, "tangent") : [];
        var colors = decoded.TryGetValue(3, out var colorValues) ? ToVector4Array(colorValues, FindDimension(channels, 3), name, "color") : [];
        var uv0 = decoded.TryGetValue(4, out var uv0Values) ? ToVector2Array(uv0Values, FindDimension(channels, 4), name, "UV0") : [];
        var uv1 = decoded.TryGetValue(5, out var uv1Values) ? ToVector2Array(uv1Values, FindDimension(channels, 5), name, "UV1") : [];
        var indexBuffer = ReadByteArray(mesh["m_IndexBuffer"]);
        var indexFormat = mesh["m_IndexFormat"].IsDummy ? 0 : mesh["m_IndexFormat"].AsInt;
        var indexSize = indexFormat == 0 ? 2 : indexFormat == 1 ? 4 : throw new NotSupportedException($"Mesh '{name}' uses unknown index format {indexFormat}.");
        if (indexBuffer.Length % indexSize != 0)
            throw new InvalidDataException($"Mesh '{name}' index buffer length is not aligned to {indexSize} bytes.");

        var subMeshes = new List<D4UnitySubMesh>();
        foreach (var subMesh in GetArrayItems(mesh["m_SubMeshes"]))
        {
            var topology = subMesh["topology"].AsInt;
            if (topology != 0)
                throw new NotSupportedException($"Mesh '{name}' has unsupported submesh topology {topology}; triangle-list topology only is supported.");
            var firstByte = checked((int)subMesh["firstByte"].AsUInt);
            var indexCount = checked((int)subMesh["indexCount"].AsUInt);
            var baseVertex = subMesh["baseVertex"].IsDummy ? 0u : subMesh["baseVertex"].AsUInt;
            var startIndex = firstByte / indexSize;
            if (firstByte % indexSize != 0 || (long)startIndex + indexCount > indexBuffer.Length / indexSize)
                throw new InvalidDataException($"Mesh '{name}' has a submesh index range outside its index buffer.");
            if (indexCount % 3 != 0)
                throw new InvalidDataException($"Mesh '{name}' triangle submesh has an index count not divisible by three.");

            var indices = new uint[indexCount];
            for (var index = 0; index < indexCount; index++)
            {
                var rawIndex = indexSize == 2
                    ? BitConverter.ToUInt16(indexBuffer, firstByte + index * 2)
                    : BitConverter.ToUInt32(indexBuffer, firstByte + index * 4);
                indices[index] = checked(rawIndex + baseVertex);
                if (indices[index] >= vertexCount)
                    throw new InvalidDataException($"Mesh '{name}' references vertex {indices[index]} but has only {vertexCount} vertices.");
            }
            subMeshes.Add(new D4UnitySubMesh(indices, subMeshes.Count));
        }

        return new D4UnityMeshData(name, positions, normals, tangents, uv0, uv1, colors, subMeshes);
    }

    private static void RejectUnsupportedDeformation(AssetTypeValueField mesh, string name, bool allowGeometryOnly)
    {
        foreach (var fieldName in new[] { "m_BindPose", "m_BoneNameHashes", "m_Skin", "m_BonesAABB", "m_VariableBoneCountWeights" })
        {
            if (!allowGeometryOnly && HasArrayData(mesh[fieldName]))
                throw new NotSupportedException($"Mesh '{name}' contains unsupported skinning data in {fieldName}. Use geometry-only extraction to discard skinning explicitly.");
        }

        var compressed = mesh["m_CompressedMesh"];
        foreach (var fieldName in new[] { "m_BindPoses", "m_Weights", "m_BoneIndices" })
        {
            var packed = compressed.IsDummy ? compressed : compressed[fieldName];
            if (!allowGeometryOnly && !packed.IsDummy && ReadInt(packed["m_NumItems"]) != 0)
                throw new NotSupportedException($"Mesh '{name}' contains unsupported skinning data in m_CompressedMesh.{fieldName}. Use geometry-only extraction to discard skinning explicitly.");
        }
        if (HasArrayData(mesh["m_Shapes"]))
            throw new NotSupportedException($"Mesh '{name}' contains unsupported blend shape data in m_Shapes.");
    }

    private static bool HasArrayData(AssetTypeValueField field)
    {
        if (field.IsDummy)
            return false;
        if (field.Value?.ValueType == AssetValueType.ByteArray)
            return field.AsByteArray.Length != 0;
        if (field.TemplateField.IsArray || field.Value?.ValueType == AssetValueType.Array)
            return GetArrayItems(field).Count != 0;
        return field.Children.Any(HasArrayData);
    }

    private static int FindDimension(IReadOnlyList<Channel> channels, int index) => channels[index].Dimension;

    private static (Channel[] Channels, Stream[] Streams) BuildImplicitStreams(Channel[] channels, int vertexCount)
    {
        if (channels.Length == 0)
            throw new InvalidDataException("Unity VertexData has no channels.");
        var streamCount = checked(channels.Max(x => x.Stream) + 1);
        var streams = new Stream[streamCount];
        var rewrittenChannels = channels.ToArray();
        var streamOffset = 0;
        for (var streamIndex = 0; streamIndex < streamCount; streamIndex++)
        {
            var offset = 0;
            foreach (var channel in channels.Where(x => x.Stream == streamIndex && x.Dimension > 0))
            {
                offset += ComponentSize(channel.Format) * channel.Dimension;
            }
            streams[streamIndex] = new Stream(streamOffset, offset);
            streamOffset = Align16(checked(streamOffset + vertexCount * offset));
        }
        return (rewrittenChannels, streams);
    }

    private static int Align16(int value) => checked((value + 15) & ~15);

    private static IReadOnlyList<AssetTypeValueField> GetArrayItems(AssetTypeValueField field)
    {
        if (field.IsDummy || field.Children.Count == 0)
            return [];
        if (field.Children.Count == 2 && field.Children[1].TemplateField.Name == "data")
            return field.Children[1].Children;
        if (field.Children.Count == 1 && field.Children[0].TemplateField.Name == "Array")
        {
            var array = field.Children[0];
            if (array.Children.Count == 2 && array.Children[0].TemplateField.Name == "size" && array.Children[1].TemplateField.Name == "data")
                return array.Children[1].Children;
            return array.Children;
        }
        return field.Children;
    }

    private static byte[] ReadByteArray(AssetTypeValueField field)
    {
        if (field.IsDummy)
            return [];
        if (field.Value?.ValueType == AssetValueType.ByteArray)
            return field.AsByteArray;
        if (field.Children.Count == 1 && field.Children[0].Value?.ValueType == AssetValueType.ByteArray)
            return field.Children[0].AsByteArray;
        return field.Children.Select(item => item.Value?.ValueType switch
        {
            AssetValueType.UInt8 => item.AsByte,
            AssetValueType.Int8 => unchecked((byte)item.AsSByte),
            _ => throw new InvalidDataException($"Expected byte in Unity byte array field '{field.TemplateField.Name}', got {item.Value?.ValueType}.")
        }).ToArray();
    }

    private static int ReadInt(AssetTypeValueField field)
    {
        if (field.IsDummy || field.Value == null)
            return 0;
        return field.AsInt;
    }

    private static float[] DecodeChannel(string name, byte[] data, int vertexCount, int streamOffset, int stride, int channelOffset, int dimension, int format)
    {
        if (stride <= 0 || streamOffset < 0 || channelOffset < 0 || (long)streamOffset + (long)Math.Max(0, vertexCount - 1) * stride + channelOffset + dimension * ComponentSize(format) > data.Length)
            throw new InvalidDataException($"Mesh '{name}' vertex channel exceeds its vertex buffer.");
        var componentSize = ComponentSize(format);
        var values = new float[vertexCount * dimension];
        for (var vertex = 0; vertex < vertexCount; vertex++)
        for (var component = 0; component < dimension; component++)
        {
            var offset = streamOffset + vertex * stride + channelOffset + component * componentSize;
            var value = format switch
            {
                0 => BitConverter.ToSingle(data, offset),
                1 => (float)BitConverter.ToHalf(data, offset),
                2 => data[offset] / 255f,
                3 => Math.Max(unchecked((sbyte)data[offset]) / 127f, -1f),
                4 => BitConverter.ToUInt16(data, offset) / 65535f,
                5 => Math.Max(BitConverter.ToInt16(data, offset) / 32767f, -1f),
                6 => data[offset],
                7 => unchecked((sbyte)data[offset]),
                8 => BitConverter.ToUInt16(data, offset),
                9 => BitConverter.ToInt16(data, offset),
                10 => BitConverter.ToUInt32(data, offset),
                11 => BitConverter.ToInt32(data, offset),
                _ => throw new NotSupportedException($"Mesh '{name}' uses unsupported vertex format {format}.")
            };
            if (!float.IsFinite(value))
                throw new InvalidDataException($"Mesh '{name}' vertex channel contains a non-finite value.");
            values[vertex * dimension + component] = value;
        }
        return values;
    }

    private static int ComponentSize(int format) => format switch
    {
        0 or 10 or 11 => 4,
        1 or 4 or 5 or 8 or 9 => 2,
        2 or 3 or 6 or 7 => 1,
        _ => throw new NotSupportedException($"Unsupported Unity vertex channel format {format}.")
    };

    private static Vector2[] ToVector2Array(float[] values, int dimension, string name, string label)
    {
        if (dimension < 2)
            throw new NotSupportedException($"Mesh '{name}' {label} channel has {dimension} component(s); expected at least 2.");
        return Enumerable.Range(0, values.Length / dimension).Select(i => new Vector2(values[i * dimension], values[i * dimension + 1])).ToArray();
    }

    private static Vector3[] ToVector3Array(float[] values, int dimension, string name, string label)
    {
        if (dimension < 3)
            throw new NotSupportedException($"Mesh '{name}' {label} channel has {dimension} component(s); expected at least 3.");
        return Enumerable.Range(0, values.Length / dimension).Select(i => new Vector3(values[i * dimension], values[i * dimension + 1], values[i * dimension + 2])).ToArray();
    }

    private static Vector4[] ToVector4Array(float[] values, int dimension, string name, string label)
    {
        if (dimension < 2)
            throw new NotSupportedException($"Mesh '{name}' {label} channel has {dimension} component(s); expected at least 2.");
        return Enumerable.Range(0, values.Length / dimension).Select(i => new Vector4(
            values[i * dimension], values[i * dimension + 1], dimension > 2 ? values[i * dimension + 2] : 0,
            dimension > 3 ? values[i * dimension + 3] : 1)).ToArray();
    }
}
