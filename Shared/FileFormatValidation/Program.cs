using System.Text;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.RigidModel;

string[] packFileCandidates =
{
    @"K:\SteamLibrary\steamapps\common\Total War WARHAMMER III\data\data.pack",
    @"C:\SteamLibrary\steamapps\common\Total War WARHAMMER III\data\data.pack",
    @"C:\Program Files (x86)\Steam\steamapps\common\Total War WARHAMMER III\data\data.pack",
};

var packFilePath = packFileCandidates.FirstOrDefault(File.Exists);
const string Rmv2Path = @"variantmeshes\wh_variantmodels\hu1\emp\emp_karl_franz\emp_karl_franz.rigid_model_v2";

if (packFilePath == null)
{
    Console.Error.WriteLine("Pack file not found. Checked:\n" + string.Join('\n', packFileCandidates));
    return 1;
}

try
{
    using var stream = File.OpenRead(packFilePath);
    using var reader = new BinaryReader(stream, Encoding.ASCII);

    var pack = PackFileSerializerLoader.Load(
        packFilePath,
        stream.Length,
        reader,
        new CaPackDuplicateFileResolver(),
        Game.Warhammer3);

    var rmv2File = pack.FindFile(Rmv2Path);
    if (rmv2File == null)
    {
        Console.Error.WriteLine($"RMV2 file not found in pack: {Rmv2Path}");
        Console.Error.WriteLine("Update Rmv2Path in Program.cs for the pack under test.");
        return 2;
    }

    var bytes = rmv2File.DataSource.ReadData();
    var rmv2 = ModelFactory.Create().Load(bytes);

    Validate(rmv2, bytes);

    var reSaved = ModelFactory.Create().Save(rmv2);
    if (reSaved.Length != bytes.Length)
        throw new InvalidDataException($"Reload/save size changed: loaded {bytes.Length}, re-saved {reSaved.Length}");

    Console.WriteLine($"Loaded pack: {packFilePath}");
    Console.WriteLine($"Loaded RMV2: {Rmv2Path}");
    Console.WriteLine($"Bytes: {bytes.Length}; LodCount: {rmv2.Header.LodCount}; Skeleton: '{rmv2.Header.SkeletonName}'");

    for (var lodIndex = 0; lodIndex < rmv2.LodHeaders.Length; lodIndex++)
    {
        var lod = rmv2.LodHeaders[lodIndex];
        var models = rmv2.ModelList[lodIndex];
        Console.WriteLine($"LOD {lodIndex}: Meshes={lod.MeshCount}, parsed={models.Length}, vertexBytes={lod.TotalLodVertexSize}, indexBytes={lod.TotalLodIndexSize}, firstMeshOffset={lod.FirstMeshOffset}");
    }

    Console.WriteLine("Validation passed: file, Lod headers, mesh offsets, counts, and re-save/re-load are consistent.");
    return 0;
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
        : rmv2.Header.Version is RmvVersionEnum.RMV2_V7 or RmvVersionEnum.RMV2_V8
            ? 28
            : throw new NotSupportedException($"Unsupported RMV2 version: {rmv2.Header.Version}");

    var firstMeshMinimumOffset = headerSize + lodHeaderSize * rmv2.Header.LodCount;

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

            if (model.CommonHeader.IndexCount == 0)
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
