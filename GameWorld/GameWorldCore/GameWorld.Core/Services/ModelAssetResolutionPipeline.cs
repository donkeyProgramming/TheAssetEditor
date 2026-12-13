using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Services;

public enum ModelAssetType
{
    Unsupported,
    Rmv2,
    WsModel,
    VariantMeshDefinition,
}

public interface IModelAssetTypeClassifier
{
    ModelAssetType Classify(PackFile file);
    ModelAssetType ClassifyExtension(string reference);
}

public sealed class ModelAssetTypeClassifier : IModelAssetTypeClassifier
{
    public ModelAssetType Classify(PackFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return ClassifyExtension(file.Name);
    }

    public ModelAssetType ClassifyExtension(string reference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);

        if (reference.EndsWith(".rigid_model_v2", StringComparison.OrdinalIgnoreCase))
            return ModelAssetType.Rmv2;
        if (reference.EndsWith(".wsmodel", StringComparison.OrdinalIgnoreCase))
            return ModelAssetType.WsModel;
        if (reference.EndsWith(".variantmeshdefinition", StringComparison.OrdinalIgnoreCase))
            return ModelAssetType.VariantMeshDefinition;

        return ModelAssetType.Unsupported;
    }
}

public sealed class ResolvedGeometryAsset
{
    public ResolvedGeometryAsset(
        PackFile inputFile,
        PackFile geometryFile,
        PackFile? wsModelFile,
        WsModelFile? wsModel,
        RmvFile model,
        IReadOnlyList<string> diagnostics,
        IEnumerable<ResolutionDiagnostic> resolutionDiagnostics)
    {
        InputFile = inputFile;
        GeometryFile = geometryFile;
        WsModelFile = wsModelFile;
        WsModel = wsModel;
        Model = model;
        Diagnostics = diagnostics;
        ResolutionDiagnostics = new ResolutionDiagnostics(resolutionDiagnostics);
        ResolutionState = ResolutionDiagnostics.IsEmpty
            ? ResolutionState.Resolved
            : ResolutionState.PartiallyResolved;
    }

    public PackFile InputFile { get; }
    public PackFile GeometryFile { get; }
    public PackFile? WsModelFile { get; }
    public WsModelFile? WsModel { get; }
    public RmvFile Model { get; }
    public IReadOnlyList<string> Diagnostics { get; }
    public ResolutionDiagnostics ResolutionDiagnostics { get; }
    public ResolutionState ResolutionState { get; }
}

public interface IModelGeometryResolutionStage
{
    ResolvedGeometryAsset Resolve(PackFile inputFile);
}

public sealed class ModelGeometryResolutionStage : IModelGeometryResolutionStage
{
    private readonly ModelAssetResolver _resolver;

    public ModelGeometryResolutionStage(IPackFileService? packFileService = null)
        : this(new ModelAssetResolver(packFileService))
    {
    }

    public ModelGeometryResolutionStage(ModelAssetResolver resolver)
    {
        _resolver = resolver;
    }

    public ResolvedGeometryAsset Resolve(PackFile inputFile)
        => _resolver.ResolveGeometry(inputFile);
}

public interface ILodPartMaterialResolutionStage
{
    ResolvedModelMaterials Resolve(RmvFile model, WsModelFile? wsModel = null, string? modelPath = null);
}

public sealed class LodPartMaterialResolutionStage : ILodPartMaterialResolutionStage
{
    private readonly ModelAssetResolver _resolver;

    public LodPartMaterialResolutionStage(IPackFileService? packFileService = null)
        : this(new ModelAssetResolver(packFileService))
    {
    }

    public LodPartMaterialResolutionStage(ModelAssetResolver resolver)
    {
        _resolver = resolver;
    }

    public ResolvedModelMaterials Resolve(RmvFile model, WsModelFile? wsModel = null, string? modelPath = null)
        => _resolver.ResolveMaterials(model, wsModel, modelPath);
}

public interface IModelAssetResolutionPipeline
{
    ResolvedModelAsset Resolve(PackFile inputFile);
}

public sealed class ModelAssetResolutionPipeline : IModelAssetResolutionPipeline
{
    private readonly IModelAssetTypeClassifier _classifier;
    private readonly IModelGeometryResolutionStage _geometryStage;
    private readonly ILodPartMaterialResolutionStage _materialStage;

    public ModelAssetResolutionPipeline(
        IModelAssetTypeClassifier classifier,
        IModelGeometryResolutionStage geometryStage,
        ILodPartMaterialResolutionStage materialStage)
    {
        _classifier = classifier;
        _geometryStage = geometryStage;
        _materialStage = materialStage;
    }

    public ResolvedModelAsset Resolve(PackFile inputFile)
    {
        ArgumentNullException.ThrowIfNull(inputFile);

        if (_classifier.Classify(inputFile) is ModelAssetType.Unsupported or ModelAssetType.VariantMeshDefinition)
        {
            throw new ModelAssetResolutionException(
                $"Unsupported model input '{inputFile.Name}'. Expected a .rigid_model_v2 or .wsmodel file.",
                new ResolutionDiagnostic(
                    ResolutionDiagnosticCode.UnsupportedModelInput,
                    $"Unsupported model input '{inputFile.Name}'. Expected a .rigid_model_v2 or .wsmodel file.",
                    ResolutionDiagnosticSeverity.Error,
                    inputFile.Name));
        }

        var geometry = _geometryStage.Resolve(inputFile);
        var materials = _materialStage.Resolve(
            geometry.Model,
            geometry.WsModel,
            geometry.WsModelFile?.Name);

        var diagnostics = geometry.Diagnostics.Concat(materials.Diagnostics).Distinct().ToList();
        var resolutionDiagnostics = geometry.ResolutionDiagnostics.Concat(materials.ResolutionDiagnostics).ToList();

        return new ResolvedModelAsset(
            geometry.InputFile,
            geometry.GeometryFile,
            geometry.WsModelFile,
            geometry.WsModel,
            geometry.Model,
            materials.PartsByLod,
            diagnostics,
            resolutionDiagnostics);
    }
}
