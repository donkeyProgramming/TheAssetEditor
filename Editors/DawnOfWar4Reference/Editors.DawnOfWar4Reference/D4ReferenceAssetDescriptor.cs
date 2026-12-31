using System.Text.Json;
using DawnOfWar4.AssetPipeline;

namespace Editors.DawnOfWar4Reference;

public sealed record D4ReferenceAssetDescriptor(int Version, D4AssetId Id, string TypeName, string Name, int? Width = null, int? Height = null, int? TextureFormat = null, int? MipCount = null)
{
    public int HierarchyUsageCount { get; init; }
    public bool HasHierarchyUsages { get; init; }

    public static D4ReferenceAssetDescriptor Deserialize(ReadOnlySpan<byte> bytes) =>
        JsonSerializer.Deserialize<D4ReferenceAssetDescriptor>(bytes) ?? throw new InvalidDataException("Invalid Dawn of War IV reference descriptor.");

    public byte[] Serialize() => JsonSerializer.SerializeToUtf8Bytes(this);
}
