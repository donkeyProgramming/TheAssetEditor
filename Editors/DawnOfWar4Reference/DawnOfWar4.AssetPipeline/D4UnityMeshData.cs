using System.Numerics;

namespace DawnOfWar4.AssetPipeline;

public sealed record D4UnitySubMesh(IReadOnlyList<uint> Indices, int MaterialSlot);

public sealed record D4UnityMeshData(
    string Name,
    IReadOnlyList<Vector3> Positions,
    IReadOnlyList<Vector3> Normals,
    IReadOnlyList<Vector4> Tangents,
    IReadOnlyList<Vector2> Uv0,
    IReadOnlyList<Vector2> Uv1,
    IReadOnlyList<Vector4> Colors,
    IReadOnlyList<D4UnitySubMesh> SubMeshes);
