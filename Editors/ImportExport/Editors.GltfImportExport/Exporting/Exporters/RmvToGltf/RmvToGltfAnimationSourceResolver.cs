using System.Collections.ObjectModel;
using GameWorld.Core.Services;
using Shared.Core.PackFiles.Models;

namespace Editors.GltfImportExport.Exporting.Exporters.RmvToGltf;

/// <summary>
/// The animation catalog available for an RMV2, WSModel, or composed VMD
/// export.  It retains the original animation references and their pack-file
/// containers so callers can resolve the exact selected file later.
/// </summary>
public sealed class GltfAnimationCatalog
{
    public GltfAnimationCatalog(
        string? skeletonName,
        bool hasSkeletonFile,
        IReadOnlyList<AnimationReference> animations,
        IReadOnlyList<string> diagnostics)
    {
        SkeletonName = skeletonName;
        HasSkeletonFile = hasSkeletonFile;
        Animations = new ReadOnlyCollection<AnimationReference>(animations.ToList());
        Diagnostics = new ReadOnlyCollection<string>(diagnostics.ToList());
    }

    public string? SkeletonName { get; }
    public bool HasSkeletonFile { get; }
    public IReadOnlyList<AnimationReference> Animations { get; }
    public IReadOnlyList<string> Diagnostics { get; }
}

public interface IGltfAnimationCatalogResolver
{
    GltfAnimationCatalog Resolve(PackFile inputFile);
}

/// <summary>
/// Resolves the animation catalog using the same model order and skeleton
/// lookup as the exporter.
/// </summary>
public sealed class GltfAnimationCatalogResolver : IGltfAnimationCatalogResolver
{
    private readonly ComplexMeshLoader _complexMeshLoader;
    private readonly ISkeletonAnimationLookUpHelper _skeletonAnimationLookUpHelper;

    public GltfAnimationCatalogResolver(
        ComplexMeshLoader complexMeshLoader,
        ISkeletonAnimationLookUpHelper skeletonAnimationLookUpHelper)
    {
        _complexMeshLoader = complexMeshLoader;
        _skeletonAnimationLookUpHelper = skeletonAnimationLookUpHelper;
    }

    public GltfAnimationCatalog Resolve(PackFile inputFile)
    {
        ArgumentNullException.ThrowIfNull(inputFile);

        var source = IsVariantMeshDefinition(inputFile)
            ? ResolveVariantMeshSource(inputFile)
            : ResolveModelSource(inputFile);

        var diagnostics = new List<string>(source.Diagnostics);
        var skeletonName = source.SkeletonName;
        if (string.IsNullOrWhiteSpace(skeletonName))
            return new GltfAnimationCatalog(null, false, [], diagnostics);

        try
        {
            var skeletonFile = _skeletonAnimationLookUpHelper.GetSkeletonFileFromName(skeletonName);
            if (skeletonFile == null)
            {
                diagnostics.Add($"Skeleton '{skeletonName}' was not found in the loaded packs.");
                return new GltfAnimationCatalog(skeletonName, false, [], diagnostics);
            }

            var animations = _skeletonAnimationLookUpHelper.GetAnimationsForSkeleton(skeletonName);
            return new GltfAnimationCatalog(skeletonName, true, animations, diagnostics);
        }
        catch (Exception exception)
        {
            diagnostics.Add($"Unable to load animation catalog for skeleton '{skeletonName}': {exception.Message}");
            return new GltfAnimationCatalog(skeletonName, false, [], diagnostics);
        }
    }

    private RmvToGltfAnimationSource ResolveModelSource(PackFile inputFile)
    {
        try
        {
            var asset = _complexMeshLoader.LoadModel(inputFile);
            var diagnostics = new List<string>(asset.Metadata.Diagnostics);
            var skeletonName = SelectSharedSkeletonName([asset], diagnostics);
            return new RmvToGltfAnimationSource(skeletonName, diagnostics);
        }
        catch (Exception exception)
        {
            return new RmvToGltfAnimationSource(
                null,
                [$"Unable to resolve model '{inputFile.Name}' for animation export: {exception.Message}"]);
        }
    }

    private RmvToGltfAnimationSource ResolveVariantMeshSource(PackFile inputFile)
    {
        ComplexMesh composition;
        try
        {
            composition = _complexMeshLoader.LoadForExport(inputFile);
        }
        catch (Exception exception)
        {
            return new RmvToGltfAnimationSource(
                null,
                [$"Unable to resolve VariantMeshDefinition '{inputFile.Name}' for animation export: {exception.Message}"]);
        }

        var diagnostics = new List<string>(composition.Metadata.Diagnostics);
        var assets = composition.Models().ToList();
        if (assets.Count == 0)
        {
            diagnostics.Add($"VariantMeshDefinition '{inputFile.Name}' has no renderable model components.");
            return new RmvToGltfAnimationSource(null, diagnostics);
        }

        var skeletonName = SelectSharedSkeletonName(assets, diagnostics);
        return new RmvToGltfAnimationSource(skeletonName, diagnostics);
    }

    /// <summary>
    /// Selects the first non-empty component skeleton, matching the composed
    /// exporter.  Different component skeletons are reported to the caller;
    /// they must not silently change the animation source.
    /// </summary>
    internal static string? SelectSharedSkeletonName(
        IEnumerable<ComplexMesh> assets,
        ICollection<string>? diagnostics = null)
    {
        var names = assets
            .Select(x => x.SkeletonName)
            .Where(x => string.IsNullOrWhiteSpace(x) == false)
            .ToList();
        var selected = names.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(selected))
            return null;

        foreach (var other in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.Equals(other, selected, StringComparison.OrdinalIgnoreCase))
                continue;

            diagnostics?.Add(
                $"Composed models use different skeletons ('{selected}' and '{other}'); "
                + $"using '{selected}' for the shared glTF skeleton.");
            break;
        }

        return selected;
    }

    private static bool IsVariantMeshDefinition(PackFile file)
        => file.Name.EndsWith(".variantmeshdefinition", StringComparison.OrdinalIgnoreCase);

    private sealed class RmvToGltfAnimationSource
    {
        public RmvToGltfAnimationSource(string? skeletonName, IReadOnlyList<string> diagnostics)
        {
            SkeletonName = skeletonName;
            Diagnostics = diagnostics;
        }

        public string? SkeletonName { get; }
        public IReadOnlyList<string> Diagnostics { get; }
    }
}



