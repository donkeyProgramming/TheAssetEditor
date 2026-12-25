using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.RigidModel.Vertex;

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

    public IEnumerable<ComplexMeshPart> FirstLodParts() => Kind == ComplexMeshKind.Model
        ? Lods.FirstOrDefault() ?? []
        : Children.SelectMany(child => child.FirstLodParts());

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

/// <summary>One source part, including unsupported parts so the original LOD indices remain intact.</summary>
public sealed class ComplexMeshPart(string name, string skeletonName, bool isRenderable, ResolvedModelPart source)
{
    public string Name { get; } = name;
    public string SkeletonName { get; } = skeletonName;
    public bool IsRenderable { get; } = isRenderable;
    public string ShaderPath => Source.Material.ShaderPath;
    internal ResolvedModelPart Source { get; } = source;
}
