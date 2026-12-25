using GameWorld.Core.Animation;
using GameWorld.Core.SceneNodes;

namespace GameWorld.Core.Services;

public sealed class SceneNodeBuilder(MeshPartBuilder parts)
{
    public SceneNode CreateFromComplexMesh(ComplexMesh mesh, AnimationPlayer? animationPlayer = null, bool onlyLoadRootNode = false)
    {
        SceneNode node = mesh.Kind switch
        {
            ComplexMeshKind.Variant => new VariantMeshNode(mesh.Name),
            ComplexMeshKind.WsModel => new WsModelGroup(mesh.Name),
            ComplexMeshKind.Model => new Rmv2ModelNode(mesh.Name),
            ComplexMeshKind.Slots => new SlotsNode(mesh.Name),
            ComplexMeshKind.Slot => new SlotNode(mesh.Name, mesh.AttachmentPointName),
            _ => throw new ArgumentOutOfRangeException(nameof(mesh))
        };

        if (node is Rmv2ModelNode)
        {
            foreach (var lod in CreateLods(mesh, animationPlayer, onlyLoadRootNode))
                node.AddObject(lod);
        }
        foreach (var child in mesh.Children)
        {
            var instance = CreateFromComplexMesh(child, animationPlayer, onlyLoadRootNode);
            if (node is SlotNode)
            {
                instance.IsVisible = node.Children.Count == 0;
                instance.IsExpanded = false;
            }
            node.AddObject(instance);
        }
        if (node is SlotNode && node.Name.Contains("stump_", StringComparison.Ordinal))
            node.IsVisible = node.IsExpanded = false;
        return node;
    }

    public List<Rmv2LodNode> CreateLods(ComplexMesh model, AnimationPlayer? player, bool firstOnly = false)
    {
        var lods = new List<Rmv2LodNode>();
        for (var i = 0; i < model.Lods.Count; i++)
        {
            var lod = new Rmv2LodNode($"Lod {i}", i);
            foreach (var part in parts.Build(model.Lods[i]))
                lod.AddObject(new Rmv2MeshNode(part.Geometry, part.RmvMaterial, part.Material, player)
                {
                    AttachmentPointName = i == 0 ? model.AttachmentPointName : string.Empty
                });
            lods.Add(lod);
            if (firstOnly) break;
        }
        return lods;
    }
}