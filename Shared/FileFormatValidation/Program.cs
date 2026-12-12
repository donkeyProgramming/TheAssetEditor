using System.Text;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.RigidModel;

const string PackFilePath = @"C:\Program Files (x86)\Steam\steamapps\common\ION - Preview\data\units_asm.pack";
string[] rmv2Paths =
{
    @"library\art\units\asm\character\asm_inf_kasrkin\asm_inf__head__kasrkin__acc_lower__kasrkin_chin_strap_01.rigid_model_v2",
    @"library\art\units\asm\character\asm_inf_commissar\asm_inf__head__bare__acc_upper__commissar_cap_01.rigid_model_v2",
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
