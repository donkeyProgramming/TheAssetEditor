using System.Numerics;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.LodHeader;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Transforms;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.RigidModel.Vertex;

namespace DawnOfWar4.AssetPipeline;

public static class D4Rmv2Converter
{
    private const int MaxVerticesPerSection = ushort.MaxValue + 1;
    private const int MaxIndicesPerSection = ushort.MaxValue;

    public static byte[] ConvertStaticMesh(D4UnityMeshData mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (mesh.Positions.Count == 0)
            throw new InvalidDataException($"Mesh '{mesh.Name}' has no vertices.");
        if (mesh.SubMeshes.Count == 0)
            throw new InvalidDataException($"Mesh '{mesh.Name}' has no triangle submeshes.");
        if (mesh.Normals.Count == 0)
            throw new NotSupportedException($"Mesh '{mesh.Name}' has no normal channel. RMV2 Kitbash geometry requires source normals; automatic normal generation is not implemented.");
        ValidateChannelCount(mesh.Normals, mesh.Positions.Count, nameof(mesh.Normals), mesh.Name);
        ValidateChannelCount(mesh.Tangents, mesh.Positions.Count, nameof(mesh.Tangents), mesh.Name);
        ValidateChannelCount(mesh.Uv0, mesh.Positions.Count, nameof(mesh.Uv0), mesh.Name);
        ValidateChannelCount(mesh.Uv1, mesh.Positions.Count, nameof(mesh.Uv1), mesh.Name);
        ValidateChannelCount(mesh.Colors, mesh.Positions.Count, nameof(mesh.Colors), mesh.Name);

        if (mesh.Positions.Any(value => !IsFinite(value)) || mesh.Normals.Any(value => !IsFinite(value)) ||
            mesh.Tangents.Any(value => !IsFinite(value)) || mesh.Uv0.Any(value => !IsFinite(value)) ||
            mesh.Uv1.Any(value => !IsFinite(value)) || mesh.Colors.Any(value => !IsFinite(value)))
            throw new InvalidDataException($"Mesh '{mesh.Name}' contains NaN or infinite vertex attributes.");

        var models = new List<RmvModel>();
        foreach (var subMesh in mesh.SubMeshes)
        {
            if (subMesh.Indices.Count == 0)
                continue;
            if (subMesh.Indices.Count % 3 != 0)
                throw new InvalidDataException($"Mesh '{mesh.Name}' submesh has {subMesh.Indices.Count} indices; triangle index counts must be divisible by three.");

            foreach (var range in SplitTriangleRanges(subMesh.Indices, mesh))
            {
                var sourceToSection = new Dictionary<uint, ushort>();
                var sectionSources = new List<uint>();
                var indices = new ushort[range.Count];
                for (var index = 0; index < range.Count; index++)
                {
                    var source = subMesh.Indices[range.Start + index];
                    if (source >= (uint)mesh.Positions.Count)
                        throw new InvalidDataException($"Mesh '{mesh.Name}' submesh references vertex {source} but has {mesh.Positions.Count} vertices.");
                    if (!sourceToSection.TryGetValue(source, out var sectionIndex))
                    {
                        if (sectionSources.Count >= MaxVerticesPerSection)
                            throw new NotSupportedException($"Mesh '{mesh.Name}' submesh uses more than {MaxVerticesPerSection} unique vertices. Safe section splitting is not available in this writer path.");
                        sectionIndex = checked((ushort)sectionSources.Count);
                        sourceToSection.Add(source, sectionIndex);
                        sectionSources.Add(source);
                    }
                    indices[index] = sectionIndex;
                }

                var vertices = new CommonVertex[sectionSources.Count];
                for (var sectionIndex = 0; sectionIndex < sectionSources.Count; sectionIndex++)
                {
                    var source = sectionSources[sectionIndex];
                    var position = mesh.Positions[(int)source];
                    var normal = mesh.Normals[(int)source];
                    var tangent = mesh.Tangents.Count > 0 ? mesh.Tangents[(int)source] : Vector4.Zero;
                    var uv0 = mesh.Uv0.Count > 0 ? mesh.Uv0[(int)source] : Vector2.Zero;
                    var uv1 = mesh.Uv1.Count > 0 ? mesh.Uv1[(int)source] : Vector2.Zero;
                    var color = mesh.Colors.Count > 0 ? mesh.Colors[(int)source] : Vector4.One;
                    vertices[sectionIndex] = new CommonVertex
                    {
                        Position = new Vector4(position.X, position.Y, position.Z, 1),
                        Normal = new Vector3(normal.X, normal.Y, normal.Z),
                        Tangent = new Vector3(tangent.X, tangent.Y, tangent.Z),
                        BiNormal = Vector3.Cross(normal, new Vector3(tangent.X, tangent.Y, tangent.Z)) * (tangent.W < 0 ? -1 : 1),
                        Uv = uv0,
                        Uv1 = uv1,
                        Colour = new Vector4(color.X, color.Y, color.Z, color.W),
                        BoneIndex = [],
                        BoneWeight = []
                    };
                }

                var material = new WeightedMaterial
                {
                    MaterialId = ModelMaterialEnum.default_type,
                    BinaryVertexFormat = VertexFormat.Static,
                    ModelName = SafeModelName(mesh.Name),
                    PivotPoint = Microsoft.Xna.Framework.Vector3.Zero,
                    TextureDirectory = string.Empty
                };
                var model = new RmvModel
                {
                    CommonHeader = RmvCommonHeader.CreateDefault(),
                    Material = material,
                    Mesh = new RmvMesh { VertexList = vertices, IndexList = indices }
                };
                var bounds = Microsoft.Xna.Framework.BoundingBox.CreateFromPoints(vertices.Select(v => new Microsoft.Xna.Framework.Vector3(v.Position.X, v.Position.Y, v.Position.Z)));
                model.UpdateBoundingBox(bounds);
                models.Add(model);
            }
        }

        if (models.Count == 0)
            throw new InvalidDataException($"Mesh '{mesh.Name}' contains no non-empty triangle submeshes.");

        var header = new RmvFileHeader { Version = RmvVersionEnum.RMV2_V7, LodCount = 1 };
        header.SkeletonName = string.Empty;
        var file = new RmvFile
        {
            Header = header,
            LodHeaders = [LodHeaderFactory.Create().CreateEmpty(RmvVersionEnum.RMV2_V7, 0, 0, 0)],
            ModelList = [models.ToArray()]
        };
        file.RecalculateOffsets();
        return ModelFactory.Create().Save(file);
    }

    private static IEnumerable<(int Start, int Count)> SplitTriangleRanges(IReadOnlyList<uint> indices, D4UnityMeshData mesh)
    {
        var start = 0;
        while (start < indices.Count)
        {
            var sourceToChunk = new HashSet<uint>();
            var count = 0;
            while (start + count < indices.Count)
            {
                var triangleStart = start + count;
                var triangle = indices.Skip(triangleStart).Take(3).ToArray();
                if (triangle.Length != 3)
                    break;
                foreach (var source in triangle)
                {
                    if (source >= (uint)mesh.Positions.Count)
                        throw new InvalidDataException($"Mesh '{mesh.Name}' submesh references vertex {source} but has {mesh.Positions.Count} vertices.");
                }

                var nextVertexCount = sourceToChunk.Count + triangle.Count(source => !sourceToChunk.Contains(source));
                var nextIndexCount = count + 3;
                if (count > 0 && (nextIndexCount > MaxIndicesPerSection || nextVertexCount > MaxVerticesPerSection))
                    break;

                foreach (var source in triangle)
                    sourceToChunk.Add(source);
                count += 3;
            }

            if (count == 0)
                throw new InvalidDataException($"Mesh '{mesh.Name}' submesh contains a triangle that cannot fit in an RMV2 section.");
            yield return (start, count);
            start += count;
        }
    }

    private static void ValidateChannelCount<T>(IReadOnlyList<T> channel, int vertexCount, string label, string meshName)
    {
        if (channel.Count != 0 && channel.Count != vertexCount)
            throw new InvalidDataException($"Mesh '{meshName}' {label} has {channel.Count} values for {vertexCount} vertices.");
    }

    private static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);
    private static bool IsFinite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    private static bool IsFinite(Vector4 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);

    private static string SafeModelName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var safe = new string(name.Select(c => invalid.Contains(c) || c is '/' or '\\' ? '_' : c).ToArray()).Trim();
        if (safe.Length == 0)
            return "DawnOfWar4Mesh";
        return safe.Length <= 127 ? safe : safe[..127];
    }
}
