namespace DawnOfWar4.AssetPipeline;

public sealed record D4MeshCandidate(D4AssetId Id, string Name, long VertexCount, long IndexCount, string SourceBundle)
{
    public string StableId => Id.StableId;
}
