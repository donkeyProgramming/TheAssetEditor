using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.Rendering.Materials;
using GameWorld.Core.Rendering.Materials.Shaders;
using Shared.GameFormats.RigidModel.MaterialHeaders;

namespace GameWorld.Core.Services;

public sealed record MeshPart(MeshObject Geometry, IRmvMaterial RmvMaterial, CapabilityMaterial Material, string Name);

/// <summary>Creates independent render resources for the selected parts. The caller owns the geometry.</summary>
public sealed class MeshPartBuilder(MeshBuilderService meshes, CapabilityMaterialFactory materials)
{
    public IReadOnlyList<MeshPart> Build(IEnumerable<ComplexMeshPart> parts)
    {
        var result = new List<MeshPart>();
        try
        {
            foreach (var part in parts.Where(x => x.IsRenderable))
            {
                var source = part.Source;
                var resolved = source.Material;
                var rmv = source.Model.Material.Clone();
                rmv.ModelName = part.Name;
                var shader = materials.Create(resolved.SourceMaterial, resolved.WsModelMaterial);
                var geometry = meshes.BuildMeshFromRmvModel(source.Model, part.SkeletonName);
                result.Add(new MeshPart(geometry, rmv, shader, part.Name));
                if (resolved.WsModelMaterial != null && !string.IsNullOrWhiteSpace(resolved.WsModelMaterialPath))
                    shader.RememberLoadedFrom(resolved.WsModelMaterialPath, geometry.VertexFormat);
            }
            return result;
        }
        catch
        {
            foreach (var part in result)
                part.Geometry.Dispose();
            throw;
        }
    }
}