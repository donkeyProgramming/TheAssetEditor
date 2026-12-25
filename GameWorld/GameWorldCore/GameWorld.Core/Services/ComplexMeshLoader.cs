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

public sealed class ComplexMeshLoader(IPackFileService? files = null, IScopedLogger? scopedLogger = null)
{
    private readonly ILogger? _logger = scopedLogger?.ForContext<ComplexMeshLoader>();

    private enum Selection { All, Preview, Export }

    public ComplexMesh Load(PackFile file, bool onlyLoadFirstMesh = false) =>
        Load(file, onlyLoadFirstMesh ? Selection.Preview : Selection.All);

    // Export can use source parts even when the viewport does not support their vertex layout.
    public ComplexMesh LoadForExport(PackFile file) => Load(file, Selection.Export);

    private ComplexMesh Load(PackFile file, Selection selection)
    {
        ArgumentNullException.ThrowIfNull(file);
        return LoadFile(file, string.Empty, selection, new HashSet<string>(StringComparer.OrdinalIgnoreCase), []);
    }

    private ComplexMesh LoadFile(PackFile file, string attachment, Selection selection, HashSet<string> active, List<string> diagnostics)
    {
        try
        {
            if (file.Extension.Equals(".variantmeshdefinition", StringComparison.OrdinalIgnoreCase))
            {
                var variant = new ComplexMesh(file.Name, ComplexMeshKind.Variant)
                {
                    Metadata = new ComplexMeshMetadata { InputFile = file, Diagnostics = diagnostics }
                };
                var key = NormalizePath(files?.TryGetFullPath(file) ?? file.Name);
                if (!active.Add(key))
                {
                    diagnostics.Add($"VariantMeshDefinition cycle detected at '{key}'.");
                    _logger?.Here().Warning(diagnostics[^1]);
                    return variant;
                }
                try
                {
                    AppendVariant(VariantMeshDefinitionLoader.Load(file), variant, attachment, selection, active, diagnostics);
                }
                finally
                {
                    active.Remove(key);
                }
                return variant;
            }

            var model = LoadModel(file, attachment);
            if (selection == Selection.Export || !file.Extension.Equals(".wsmodel", StringComparison.OrdinalIgnoreCase))
                return model;

            return new ComplexMesh("WsModel - " + file.Name, ComplexMeshKind.WsModel)
            {
                Children = { model },
                DeclaredShaderPaths = DeclaredShaders(model)
            };
        }
        catch (Exception exception)
        {
            var owner = files?.GetPackFileContainer(file);
            var message = $"Failed to load file : '{file.Name}' from '{owner?.Name}' - IsCa:{owner?.IsCaPackFile}";
            _logger?.Here().Error(exception, message);
            throw new InvalidDataException(message, exception);
        }
    }

    // An incomplete mapping falls back to RMV2 for rendering, but the preview still reports declared shaders.
    private IReadOnlyList<string> DeclaredShaders(ComplexMesh asset)
    {
        if (asset.Metadata.WsModel is not { } wsModel) return [];
        var materials = asset.Lods.SelectMany(lod => lod).Select(part => part.Material).ToList();
        if (materials.Any(x => x.WsModelMaterialPath != null))
            return materials.Select(x => x.ShaderPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var shaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in wsModel.MaterialList.Select(x => x.MaterialPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (files?.FindFile(path) is { } material)
                    shaders.Add(new WsModelMaterialFile(material).ShaderPath);
            }
            catch (Exception e)
            {
                _logger?.Here().Warning($"Cannot read shader declaration from '{path}': {e.Message}");
            }
        }
        return shaders.ToList();
    }

    private static string NormalizePath(string path) => path.Replace('/', '\\').Trim().TrimStart('\\').ToLowerInvariant();

    private void AppendVariant(VariantMesh mesh, ComplexMesh parent, string attachment, Selection selection,
        HashSet<string> active, List<string> diagnostics)
    {
        void AddReference(ComplexMesh target, string path, string bone)
        {
            var file = files?.FindFile(NormalizePath(path));
            if (file == null)
            {
                diagnostics.Add($"Candidate '{path}' in '{target.Name}' was not found.");
                _logger?.Here().Warning(diagnostics[^1]);
                return;
            }
            try
            {
                var child = LoadFile(file, bone, selection, active, diagnostics);
                if (child.Kind == ComplexMeshKind.Variant && child.Children.Count == 0)
                    return;
                if (selection == Selection.All || child.FirstLodParts().Any(Selectable))
                    target.Children.Add(child);
            }
            catch (InvalidDataException e) when (selection != Selection.All)
            {
                diagnostics.Add($"Candidate '{path}' in '{target.Name}' could not be loaded; trying the next candidate. {e.InnerException?.Message ?? e.Message}");
            }
        }

        bool Selectable(ComplexMeshPart part) => selection == Selection.Export || part.IsRenderable;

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
            bool Done() => selection != Selection.All && group.FirstLodParts().Any(Selectable);
            foreach (var child in slot.ChildMeshes)
            {
                if (Done()) break;
                AppendVariant(child, group, bone, selection, active, diagnostics);
                // The scene shows the first child, so an empty inline group must not hide a later fallback.
                if (selection != Selection.All && !Done())
                    group.Children.Clear();
            }
            foreach (var reference in slot.ChildReferences)
            {
                if (Done()) break;
                AddReference(group, reference.Reference, bone);
            }
            if (selection != Selection.All && !Done() && (slot.ChildMeshes.Count > 0 || slot.ChildReferences.Count > 0))
                diagnostics.Add($"No candidate could be resolved for slot '{slot.Name}'.");
        }
    }

    /// <summary>Load a single model without the scene grouping used for WSModel and variant files.</summary>
    public ComplexMesh LoadModel(PackFile input, string attachment = "")
    {
        ArgumentNullException.ThrowIfNull(input);
        var geometry = input;
        WsModelFile? wsModel = null;
        if (input.Extension.Equals(".wsmodel", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                wsModel = new WsModelFile(input);
            }
            catch (Exception e)
            {
                throw new InvalidDataException($"Unable to read WSModel '{input.Name}'.", e);
            }
            if (string.IsNullOrWhiteSpace(wsModel.GeometryPath))
                throw new InvalidDataException($"WSModel '{input.Name}' does not specify a geometry file.");
            geometry = files?.FindFile(wsModel.GeometryPath)
                ?? throw new InvalidDataException($"WSModel '{input.Name}' references missing geometry '{wsModel.GeometryPath}'.");
        }
        else if (!input.Extension.Equals(".rigid_model_v2", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Unsupported model input '{input.Name}'. Expected a .rigid_model_v2 or .wsmodel file.");

        RmvFile model;
        try
        {
            model = ModelFactory.Create().Load(geometry.DataSource.ReadData());
        }
        catch (Exception e)
        {
            throw new InvalidDataException($"Unable to read geometry '{geometry.Name}'.", e);
        }
        return CreateModel(model, files?.GetFullPath(geometry) ?? geometry.Name, wsModel, input, geometry, attachment);
    }

    public ComplexMesh LoadModel(RmvFile model, string path, WsModelFile? wsModel = null) =>
        CreateModel(model, path, wsModel, null, null, string.Empty);

    private ComplexMesh CreateModel(RmvFile model, string path, WsModelFile? wsModel, PackFile? input, PackFile? geometry, string attachment)
    {
        ArgumentNullException.ThrowIfNull(model);
        var diagnostics = new List<string>();
        var wsFile = wsModel == null ? null : input;
        if (wsModel == null && path.EndsWith(".rigid_model_v2", StringComparison.OrdinalIgnoreCase)
            && files?.FindFile(Path.ChangeExtension(path, ".wsmodel")) is { } sibling)
        {
            try
            {
                wsModel = new WsModelFile(sibling);
                wsFile = sibling;
            }
            catch (Exception e)
            {
                diagnostics.Add($"Unable to read sibling WSModel '{sibling.Name}'; using RMV2 materials. {e.Message}");
            }
        }

        var mesh = new ComplexMesh(Path.GetFileName(path), ComplexMeshKind.Model)
        {
            SkeletonName = model.Header.SkeletonName,
            AttachmentPointName = attachment,
            Metadata = new ComplexMeshMetadata
            {
                Model = model,
                InputFile = input,
                GeometryFile = geometry,
                WsModelFile = wsFile,
                WsModel = wsModel,
                Diagnostics = diagnostics
            }
        };
        var mappings = wsModel == null ? null : MaterialMappings(model, wsModel, wsFile?.Name ?? path, diagnostics);
        var fallbackName = Path.GetFileNameWithoutExtension(path);
        for (var lod = 0; lod < model.ModelList.Length; lod++)
        {
            var models = model.ModelList[lod];
            var parts = new List<ComplexMeshPart>(models.Length);
            for (var index = 0; index < models.Length; index++)
            {
                var source = models[index];
                var materialPath = mappings?[(lod, index)];
                var wsMaterial = materialPath == null ? null : LoadMaterial(materialPath, source, lod, index, diagnostics);
                var material = ComplexMeshMaterial.Create(source.Material, wsMaterial, materialPath, files);
                var part = new ComplexMeshPart(lod, index, source, material, mesh.SkeletonName, fallbackName);
                if (!part.IsRenderable)
                    _logger?.Here().Warning($"Unsupported mesh {index} in LOD {lod} of {path}: {source.Material.MaterialId}");
                parts.Add(part);
            }
            mesh.Lods.Add(parts);
        }
        foreach (var diagnostic in diagnostics)
            _logger?.Here().Warning(diagnostic);
        return mesh;
    }

    // Ignore entries for absent geometry, but never apply a partial or ambiguous set of overrides.
    private static Dictionary<(int, int), string>? MaterialMappings(RmvFile model, WsModelFile wsModel, string path, List<string> diagnostics)
    {
        var mappings = new Dictionary<(int, int), string>();
        foreach (var entry in wsModel.MaterialList)
        {
            if ((uint)entry.LodIndex >= model.ModelList.Length || (uint)entry.PartIndex >= model.ModelList[entry.LodIndex].Length)
                continue;
            if (!mappings.TryAdd((entry.LodIndex, entry.PartIndex), entry.MaterialPath))
            {
                diagnostics.Add($"WSModel '{path}' contains duplicate material mappings; using RMV2 materials.");
                return null;
            }
        }
        if (mappings.Count == model.ModelList.Sum(lod => lod.Length))
            return mappings;
        diagnostics.Add($"WSModel '{path}' does not contain one material mapping for every RMV2 LOD/part; using RMV2 materials.");
        return null;
    }

    private WsModelMaterialFile? LoadMaterial(string path, RmvModel source, int lod, int index, List<string> diagnostics)
    {
        if (files?.FindFile(path) is not { } file)
        {
            diagnostics.Add($"WSModel material '{path}' for LOD {lod}, part {index} was not found; using RMV2 material.");
            return null;
        }
        try
        {
            var material = new WsModelMaterialFile(file);
            BuildingTextureLayers.PickTextures(material, source);
            return material;
        }
        catch (Exception e)
        {
            diagnostics.Add($"Unable to read WSModel material '{path}' for LOD {lod}, part {index}; using RMV2 material. {e.Message}");
            return null;
        }
    }

    // Other custom layouts contain channels the editor would lose when saving ordinary geometry.
    public static bool CanShowInScene(RmvModel model) => model.Material is WeightedMaterial
        && model.Mesh.VertexList.Length != 0
        && ModelMaterialEnumHelper.TryGetToolVertexFormat(model.Material.BinaryVertexFormat, out _)
        && (model.Mesh.VertexLayout == null || model.Material.BinaryVertexFormat == VertexFormat.RMV2_V9_Static);
}
