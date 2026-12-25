using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Services;

/// <summary>Ordered model composition. Only models have LODs; groups contain other models or groups.</summary>
public sealed class ComplexMesh(string name, ComplexMeshKind kind)
{
    public string Name { get; } = name;
    public ComplexMeshKind Kind { get; } = kind;
    public string AttachmentPointName { get; init; } = string.Empty;
    public string SkeletonName { get; init; } = string.Empty;
    public IReadOnlyList<string> DeclaredShaderPaths { get; init; } = [];
    public List<ComplexMesh> Children { get; } = [];
    public List<IReadOnlyList<ComplexMeshPart>> Lods { get; } = [];
    public IReadOnlyList<ComplexMeshPart> FirstLod => Lods.FirstOrDefault() ?? [];

    public ComplexMeshMetadata Metadata { get; init; } = ComplexMeshMetadata.Empty;

    /// <summary>Model leaves in definition order, with each base model before its attachments.</summary>
    public IEnumerable<ComplexMesh> Models() => Kind == ComplexMeshKind.Model
        ? [this]
        : Children.SelectMany(child => child.Models());

    public IEnumerable<ComplexMeshPart> FirstLodParts() => Models().SelectMany(model => model.FirstLod);

    // Match the scene's breadth-first skeleton choice: prefer the base model over nested attachments.
    public string GetSkeletonName()
    {
        var pending = new Queue<ComplexMesh>();
        pending.Enqueue(this);
        while (pending.TryDequeue(out var mesh))
        {
            if (!string.IsNullOrWhiteSpace(mesh.SkeletonName) && mesh.FirstLodParts().Any(x => x.IsRenderable))
                return mesh.SkeletonName;
            foreach (var child in mesh.Children)
                pending.Enqueue(child);
        }
        return string.Empty;
    }
}

public enum ComplexMeshKind { Variant, WsModel, Model, Slots, Slot }

/// <summary>Source data and loading diagnostics. In-memory models need not have pack files.</summary>
public sealed class ComplexMeshMetadata
{
    internal static ComplexMeshMetadata Empty { get; } = new();

    public RmvFile? Model { get; init; }
    public PackFile? InputFile { get; init; }
    public PackFile? GeometryFile { get; init; }
    public PackFile? WsModelFile { get; init; }
    public WsModelFile? WsModel { get; init; }
    public IReadOnlyList<string> Diagnostics { get; init; } = [];
}

/// <summary>One source part, including unsupported parts so the original LOD indices remain intact.</summary>
public sealed class ComplexMeshPart(int lodIndex, int partIndex, RmvModel model, ComplexMeshMaterial material,
    string skeletonName, string fallbackName)
{
    public int LodIndex { get; } = lodIndex;
    public int PartIndex { get; } = partIndex;
    public RmvModel Model { get; } = model;
    public ComplexMeshMaterial Material { get; } = material;
    public string Name { get; } = string.IsNullOrWhiteSpace(model.Material.ModelName) ? fallbackName : model.Material.ModelName;
    public string SkeletonName { get; } = skeletonName;
    public bool IsRenderable { get; } = ComplexMeshLoader.CanShowInScene(model);
    public string ShaderPath => Material.ShaderPath;
}
