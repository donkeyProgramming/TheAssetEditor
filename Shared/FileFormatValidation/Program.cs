using System.Text;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.RigidModel;

const string PackFilePath = @"C:\Program Files (x86)\Steam\steamapps\common\ION - Preview\data\units_asm_post.pack";
string[] rmv2Paths =
{
    @"library\art\units\asm\equipment\asm_inf_kasrkin_weapons\asm_eqp__weapon__kasrkin_lasgun_01_rigid.rigid_model_v2",
};

if (!File.Exists(PackFilePath))
{
    Console.Error.WriteLine($"Pack file not found: {PackFilePath}");
    return 1;
}

try
{
    using var stream = File.OpenRead(PackFilePath);
    using var reader = new BinaryReader(stream, Encoding.ASCII);

    var pack = PackFileSerializerLoader.Load(
        PackFilePath,
        stream.Length,
        reader,
        new CaPackDuplicateFileResolver(),
        Game.FruitOfTheDragon);

    var exitCode = 0;
    foreach (var rmv2Path in rmv2Paths)
    {
        var rmv2File = pack.FindFile(rmv2Path);
        if (rmv2File == null)
        {
            Console.Error.WriteLine($"RMV2 file not found in pack: {rmv2Path}");
            exitCode = 2;
            continue;
        }

        var bytes = rmv2File.DataSource.ReadData();
        var dumpPath = Path.Combine(Path.GetTempPath(), "AssetEditor_RmvValidation", Path.GetFileName(rmv2Path));
        Directory.CreateDirectory(Path.GetDirectoryName(dumpPath)!);
        File.WriteAllBytes(dumpPath, bytes);

        var rmv2 = ModelFactory.Create().Load(bytes);
        Validate(rmv2, bytes);

        var reSaved = ModelFactory.Create().Save(rmv2);
        var reloaded = ModelFactory.Create().Load(reSaved);
        Validate(reloaded, reSaved);

        if (reSaved.Length != bytes.Length)
            throw new InvalidDataException($"Reload/save size changed: loaded {bytes.Length}, re-saved {reSaved.Length}");

        Console.WriteLine($"Loaded pack: {PackFilePath}");
        Console.WriteLine($"Loaded RMV2: {rmv2Path}");
        Console.WriteLine($"Bytes: {bytes.Length}; Version: {rmv2.Header.Version}; LodCount: {rmv2.Header.LodCount}; Skeleton: '{rmv2.Header.SkeletonName}'");

        for (var lodIndex = 0; lodIndex < rmv2.LodHeaders.Length; lodIndex++)
        {
            var lod = rmv2.LodHeaders[lodIndex];
            var models = rmv2.ModelList[lodIndex];
            Console.WriteLine($"LOD {lodIndex}: Meshes={lod.MeshCount}, parsed={models.Length}, vertexBytes={lod.TotalLodVertexSize}, indexBytes={lod.TotalLodIndexSize}, firstMeshOffset={lod.FirstMeshOffset}");

            var sectionOffset = lod.FirstMeshOffset;
            for (var modelIndex = 0; modelIndex < models.Length; modelIndex++)
            {
                var model = models[modelIndex];
                var vertexBlockSize = model.Mesh.GetVertexBlockSize(model.Material.BinaryVertexFormat, rmv2.Header.Version);
                var sectionEnd = sectionOffset + model.CommonHeader.MeshSectionSize;
                Console.WriteLine($"  Mesh {modelIndex}: start={sectionOffset}, size={model.CommonHeader.MeshSectionSize}, end={sectionEnd}, type={model.CommonHeader.ModelTypeFlag}, vertexOffset={model.CommonHeader.VertexOffset}, vertexCount={model.CommonHeader.VertexCount}, vertexBlock={vertexBlockSize}, indexOffset={model.CommonHeader.IndexOffset}, indexCount={model.CommonHeader.IndexCount}, indexBytes={model.CommonHeader.IndexCount * 2}, format={model.Material.BinaryVertexFormat}, rawVertex={model.Mesh.RawVertexData?.Length ?? 0}, indicesFirst={model.Mesh.IndicesFirst}, tail={model.Mesh.SectionTail.Length}");
                if (model.Mesh.VertexList.Length > 0)
                {
                    var positions = model.Mesh.VertexList.Select(x => x.Position).ToArray();
                    Console.WriteLine($"    Vertex range: X={positions.Min(x => x.X):0.000}..{positions.Max(x => x.X):0.000}, Y={positions.Min(x => x.Y):0.000}..{positions.Max(x => x.Y):0.000}, Z={positions.Min(x => x.Z):0.000}..{positions.Max(x => x.Z):0.000}");
                    var first = model.Mesh.VertexList[0];
                    Console.WriteLine($"    First vertex: P=({first.Position.X:0.000},{first.Position.Y:0.000},{first.Position.Z:0.000}), UV=({first.Uv.X:0.000},{first.Uv.Y:0.000}), N=({first.Normal.X:0.000},{first.Normal.Y:0.000},{first.Normal.Z:0.000})");
                    var bb = model.CommonHeader.BoundingBox;
                    Console.WriteLine($"    Header bounding box: Min=({bb.MinimumX:0.000},{bb.MinimumY:0.000},{bb.MinimumZ:0.000}), Max=({bb.MaximumX:0.000},{bb.MaximumY:0.000},{bb.MaximumZ:0.000})");
                }
                var rawVertexOffset = (int)(sectionOffset + model.CommonHeader.VertexOffset);
                if (model.CommonHeader.VertexCount > 0 && rawVertexOffset + 8 <= bytes.Length)
                {
                    var hx = BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, rawVertexOffset));
                    var hy = BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, rawVertexOffset + 2));
                    var hz = BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, rawVertexOffset + 4));
                    var hw = BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, rawVertexOffset + 6));
                    Console.WriteLine($"    Raw first half4: ({hx:R},{hy:R},{hz:R},{hw:R}) at byte {rawVertexOffset}");
                }
                if (model.Material.BinaryVertexFormat == VertexFormat.RMV2_V9_Static)
                {
                    var rawXs = new List<float>();
                    var rawYs = new List<float>();
                    var rawZs = new List<float>();
                    for (var vertexIndex = 0; vertexIndex < model.CommonHeader.VertexCount; vertexIndex++)
                    {
                        var vertexOffset = rawVertexOffset + vertexIndex * 28;
                        if (vertexOffset + 8 > bytes.Length)
                            break;
                        rawXs.Add((float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, vertexOffset)));
                        rawYs.Add((float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, vertexOffset + 2)));
                        rawZs.Add((float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, vertexOffset + 4)));
                    }
                    if (rawXs.Count > 0)
                        Console.WriteLine($"    Raw format-9 position range: X={rawXs.Min():0.000}..{rawXs.Max():0.000}, Y={rawYs.Min():0.000}..{rawYs.Max():0.000}, Z={rawZs.Min():0.000}..{rawZs.Max():0.000}");
                }
                sectionOffset = sectionEnd;
            }
        }

        Console.WriteLine($"Re-save/reload passed: {bytes.Length} bytes, byte-exact size.");
    }

    return exitCode;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"RMV2 validation failed: {ex.Message}");
    Console.Error.WriteLine(ex.StackTrace);
    return 3;
}

static void Validate(RmvFile rmv2, byte[] bytes)
{
    if (Encoding.ASCII.GetString(bytes, 0, 4) != "RMV2")
        throw new InvalidDataException("File type is not RMV2");

    if (rmv2.Header.LodCount == 0)
        throw new InvalidDataException("LOD count is zero");

    if (rmv2.LodHeaders == null || rmv2.LodHeaders.Length != rmv2.Header.LodCount)
        throw new InvalidDataException("LOD header count does not match the file header");

    if (rmv2.ModelList == null || rmv2.ModelList.Length != rmv2.Header.LodCount)
        throw new InvalidDataException("Parsed Lod model count does not match the file header");

    var headerSize = RmvFileHeader.HeaderSize;
    var lodHeaderSize = rmv2.Header.Version is RmvVersionEnum.RMV2_V6
        ? 20
        : rmv2.Header.Version is RmvVersionEnum.RMV2_V7 or RmvVersionEnum.RMV2_V8 or RmvVersionEnum.RMV2_V9
            ? 28
            : throw new NotSupportedException($"Unsupported RMV2 version: {rmv2.Header.Version}");

    var firstMeshMinimumOffset = rmv2.Header.Version == RmvVersionEnum.RMV2_V9
        ? 428 + lodHeaderSize * (int)rmv2.Header.LodCount
        : headerSize + lodHeaderSize * (int)rmv2.Header.LodCount;

    for (var lodIndex = 0; lodIndex < rmv2.LodHeaders.Length; lodIndex++)
    {
        var lod = rmv2.LodHeaders[lodIndex];
        var models = rmv2.ModelList[lodIndex];

        if (lod.MeshCount != models.Length)
            throw new InvalidDataException($"LOD {lodIndex}: declared MeshCount={lod.MeshCount}, parsed={models.Length}");

        if (lod.FirstMeshOffset < firstMeshMinimumOffset || lod.FirstMeshOffset > bytes.Length)
            throw new InvalidDataException($"LOD {lodIndex}: invalid first mesh offset {lod.FirstMeshOffset}");

        var sectionOffset = lod.FirstMeshOffset;
        uint vertexBytes = 0;
        uint indexBytes = 0;

        for (var modelIndex = 0; modelIndex < models.Length; modelIndex++)
        {
            var model = models[modelIndex];
            if (model.CommonHeader.MeshSectionSize == 0)
                throw new InvalidDataException($"LOD {lodIndex}, mesh {modelIndex}: MeshSectionSize is zero");

            var sectionEnd = sectionOffset + model.CommonHeader.MeshSectionSize;
            if (sectionEnd > bytes.Length)
                throw new InvalidDataException($"LOD {lodIndex}, mesh {modelIndex}: section ends at {sectionEnd}, outside {bytes.Length} bytes");

            if (model.CommonHeader.VertexOffset > model.CommonHeader.MeshSectionSize)
                throw new InvalidDataException($"LOD {lodIndex}, mesh {modelIndex}: VertexOffset exceeds MeshSectionSize");

            if (model.CommonHeader.IndexOffset > model.CommonHeader.MeshSectionSize)
                throw new InvalidDataException($"LOD {lodIndex}, mesh {modelIndex}: IndexOffset exceeds MeshSectionSize");

            var indexByteCount = (uint)(model.CommonHeader.IndexCount * sizeof(ushort));
            if (model.CommonHeader.IndexOffset + indexByteCount > model.CommonHeader.MeshSectionSize)
                throw new InvalidDataException($"LOD {lodIndex}, mesh {modelIndex}: index block exceeds MeshSectionSize");

            if (model.CommonHeader.IndexCount == 0 && model.Mesh.IndicesFirst == false)
                throw new InvalidDataException($"LOD {lodIndex}, mesh {modelIndex}: IndexCount is zero");

            vertexBytes += model.Mesh.GetVertexBlockSize(model.Material.BinaryVertexFormat, rmv2.Header.Version);
            indexBytes += indexByteCount;
            sectionOffset = sectionEnd;
        }

        if (lod.TotalLodIndexSize != indexBytes)
            throw new InvalidDataException($"LOD {lodIndex}: declared index bytes={lod.TotalLodIndexSize}, parsed={indexBytes}");

        if (lod.TotalLodVertexSize != vertexBytes)
            throw new InvalidDataException($"LOD {lodIndex}: declared vertex bytes={lod.TotalLodVertexSize}, parsed={vertexBytes}");

        if (lod.MeshCount > 0 && sectionOffset > bytes.Length)
            throw new InvalidDataException($"LOD {lodIndex}: mesh data is outside the file");
    }
}
