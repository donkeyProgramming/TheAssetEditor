using System.IO;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.Vmd;
using Shared.GameFormats.WsModel;
using static Shared.GameFormats.Vmd.VariantMeshDefinition;

namespace GameWorld.Core.Services;

public sealed class ComplexMeshLoader(IPackFileService files, IModelAssetResolver resolver, IScopedLogger scopedLogger)
{
    private readonly ILogger _logger = scopedLogger.ForContext<ComplexMeshLoader>();

    public ComplexMesh Load(PackFile file, bool onlyLoadFirstMesh = false)
    {
        ArgumentNullException.ThrowIfNull(file);
        return LoadFile(file, string.Empty, onlyLoadFirstMesh, new HashSet<PackFile>());
    }

    private ComplexMesh LoadFile(PackFile file, string attachment, bool firstOnly, HashSet<PackFile> active)
    {
        try
        {
            if (file.Extension.Equals(".variantmeshdefinition", StringComparison.OrdinalIgnoreCase))
            {
                var variant = new ComplexMesh(file.Name, ComplexMeshKind.Variant);
                active.Add(file);
                AppendVariant(VariantMeshDefinitionLoader.Load(file), variant, attachment, firstOnly, active);
                active.Remove(file);
                return variant;
            }

            var asset = resolver.Resolve(file);
            var model = LoadModel(asset, attachment);
            if (!file.Extension.Equals(".wsmodel", StringComparison.OrdinalIgnoreCase))
                return model;

            return new ComplexMesh("WsModel - " + file.Name, ComplexMeshKind.WsModel)
            {
                Children = { model },
                DeclaredShaderPaths = DeclaredShaders(asset)
            };
        }
        catch (Exception exception)
        {
            var owner = files.GetPackFileContainer(file);
            var message = $"Failed to load file : '{file.Name}' from '{owner?.Name}' - IsCa:{owner?.IsCaPackFile}";
            _logger.Here().Error(exception, message);
            throw new InvalidDataException(message, exception);
        }
    }

    // An incomplete mapping falls back to RMV2 for rendering, but the preview still reports declared shaders.
    private IReadOnlyList<string> DeclaredShaders(ResolvedModelAsset asset)
    {
        if (asset.WsModel == null) return [];
        var materials = asset.MaterialsByLod.SelectMany(lod => lod).ToList();
        if (materials.Any(x => x.WsModelMaterialPath != null))
            return materials.Select(x => x.ShaderPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var shaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in asset.WsModel.MaterialList.Select(x => x.MaterialPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (files.FindFile(path) is { } material)
                    shaders.Add(new WsModelMaterialFile(material).ShaderPath);
            }
            catch (Exception e)
            {
                _logger.Here().Warning($"Cannot read shader declaration from '{path}': {e.Message}");
            }
        }
        return shaders.ToList();
    }

    private void AppendVariant(VariantMesh mesh, ComplexMesh parent, string attachment, bool firstOnly, HashSet<PackFile> active)
    {
        void AddReference(ComplexMesh target, string path, string bone)
        {
            var file = files.FindFile(path.ToLowerInvariant());
            if (file == null || active.Contains(file))
            {
                _logger.Here().Warning($"Skipping missing or circular model reference '{path}'");
                return;
            }
            target.Children.Add(LoadFile(file, bone, firstOnly, active));
        }

        if (mesh.ChildSlots.Count > 0)
        {
            var slots = new ComplexMesh("Slots", ComplexMeshKind.Slots);
            parent.Children.Add(slots);
            parent = slots;
        }
        if (!string.IsNullOrWhiteSpace(mesh.ModelReference))
            AddReference(parent, mesh.ModelReference, attachment);

        foreach (var slot in mesh.ChildSlots)
        {
            var bone = slot.AttachmentPoint ?? string.Empty;
            var group = new ComplexMesh($"{slot.Name} {bone}", ComplexMeshKind.Slot) { AttachmentPointName = bone };
            parent.Children.Add(group);
            // Preview only: stop before resolving unused alternatives, not before loading all parts of the chosen model.
            bool Done() => firstOnly && group.FirstLodParts().Any(part => part.IsRenderable);
            foreach (var child in slot.ChildMeshes)
            {
                if (Done()) break;
                AppendVariant(child, group, bone, firstOnly, active);
            }
            foreach (var reference in slot.ChildReferences)
            {
                if (Done()) break;
                AddReference(group, reference.Reference, bone);
            }
        }
    }

    public ComplexMesh LoadModel(ResolvedModelAsset asset, string attachment = "") =>
        CreateModel(files.GetFullPath(asset.GeometryFile), asset.Model.Header.SkeletonName, asset.PartsByLod, asset.Diagnostics, attachment);

    public ComplexMesh LoadModel(RmvFile model, string path, WsModelFile? wsModel = null)
    {
        var resolved = resolver.ResolveMaterials(model, wsModel, path);
        return CreateModel(path, model.Header.SkeletonName, resolved.PartsByLod, resolved.Diagnostics, string.Empty);
    }

    private ComplexMesh CreateModel(string path, string skeleton, IReadOnlyList<IReadOnlyList<ResolvedModelPart>> lods,
        IReadOnlyList<string> diagnostics, string attachment)
    {
        foreach (var diagnostic in diagnostics)
            _logger.Here().Warning(diagnostic);

        var model = new ComplexMesh(Path.GetFileName(path), ComplexMeshKind.Model) { SkeletonName = skeleton, AttachmentPointName = attachment };
        foreach (var lod in lods)
        {
            var parts = new List<ComplexMeshPart>(lod.Count);
            foreach (var part in lod)
            {
                var name = part.Model.Material.ModelName;
                var supported = CanShowInScene(part.Model);
                if (!supported)
                    _logger.Here().Warning($"Unsupported mesh {part.PartIndex} in LOD {part.LodIndex} of {path}: {part.Model.Material.MaterialId}");
                parts.Add(new ComplexMeshPart(string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(path) : name, skeleton, supported, part));
            }
            model.Lods.Add(parts);
        }
        return model;
    }

    // Other custom layouts contain channels the editor would lose when saving ordinary geometry.
    public static bool CanShowInScene(RmvModel model) => model.Material is WeightedMaterial
        && model.Mesh.VertexList.Length != 0
        && ModelMaterialEnumHelper.TryGetToolVertexFormat(model.Material.BinaryVertexFormat, out _)
        && (model.Mesh.VertexLayout == null || model.Material.BinaryVertexFormat == VertexFormat.RMV2_V9_Static);
}
