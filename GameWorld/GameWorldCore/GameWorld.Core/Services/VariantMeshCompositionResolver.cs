using System.Collections.ObjectModel;
using System.IO;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.Vmd;
using static Shared.GameFormats.Vmd.VariantMeshDefinition;

namespace GameWorld.Core.Services;

/// <summary>
/// Resolves a VariantMeshDefinition into the default, renderable composition
/// without creating scene nodes.  The viewport still owns its scene-node
/// layout; exporters and other consumers can use this representation when
/// they need the same asset-selection rules without depending on MonoGame.
/// </summary>
public interface IVariantMeshCompositionResolver
{
    ResolvedVariantMeshComposition Resolve(PackFile inputFile);
}

public sealed class VariantMeshCompositionResolver : IVariantMeshCompositionResolver
{
    private readonly IPackFileService _packFileService;
    private readonly IModelAssetResolver _modelAssetResolver;
    private readonly IModelAssetTypeClassifier _assetTypeClassifier;

    public VariantMeshCompositionResolver(
        IPackFileService packFileService,
        IModelAssetResolver? modelAssetResolver = null)
    {
        _packFileService = packFileService;
        _modelAssetResolver = modelAssetResolver ?? new ModelAssetResolver(packFileService);
        _assetTypeClassifier = new ModelAssetTypeClassifier();
    }

    public ResolvedVariantMeshComposition Resolve(PackFile inputFile)
    {
        ArgumentNullException.ThrowIfNull(inputFile);

        var diagnostics = new List<string>();
        var resolutionDiagnostics = new List<ResolutionDiagnostic>();
        var activeDefinitions = new List<string>();
        var root = ResolveDefinition(inputFile, diagnostics, resolutionDiagnostics, activeDefinitions, "root");

        return new ResolvedVariantMeshComposition(inputFile, root, diagnostics, new ResolutionDiagnostics(resolutionDiagnostics));
    }

    private ResolvedVariantMeshNode? ResolveDefinition(
        PackFile file,
        List<string> diagnostics,
        List<ResolutionDiagnostic> resolutionDiagnostics,
        List<string> activeDefinitions,
        string context)
    {
        var definitionKey = GetDefinitionKey(file);
        var activeIndex = activeDefinitions.FindIndex(x => string.Equals(x, definitionKey, StringComparison.OrdinalIgnoreCase));
        if (activeIndex >= 0)
        {
            var cycle = activeDefinitions.Skip(activeIndex).Append(definitionKey);
            var message = $"VariantMeshDefinition cycle detected while resolving {context}: {string.Join(" -> ", cycle)}.";
            diagnostics.Add(message);
            resolutionDiagnostics.Add(new ResolutionDiagnostic(
                ResolutionDiagnosticCode.VariantMeshDefinitionCycle,
                message,
                ResolutionDiagnosticSeverity.Error,
                definitionKey));
            return null;
        }

        activeDefinitions.Add(definitionKey);
        try
        {
            VariantMesh definition;
            try
            {
                definition = VariantMeshDefinitionLoader.Load(file);
            }
            catch (Exception exception)
            {
                var message = $"Unable to parse VariantMeshDefinition '{DescribeFile(file)}' while resolving {context}: {exception.Message}";
                diagnostics.Add(message);
                resolutionDiagnostics.Add(new ResolutionDiagnostic(
                    ResolutionDiagnosticCode.VariantMeshDefinitionParseFailure,
                    message,
                    ResolutionDiagnosticSeverity.Error,
                    GetDefinitionKey(file)));
                return null;
            }

            return ResolveDefinition(
                definition,
                file,
                diagnostics,
                resolutionDiagnostics,
                activeDefinitions,
                context,
                definitionKey);
        }
        finally
        {
            activeDefinitions.RemoveAt(activeDefinitions.Count - 1);
        }
    }

    private ResolvedVariantMeshNode ResolveDefinition(
        VariantMesh definition,
        PackFile ownerFile,
        List<string> diagnostics,
        List<ResolutionDiagnostic> resolutionDiagnostics,
        List<string> activeDefinitions,
        string context,
        string definitionKey)
    {
        var node = new ResolvedVariantMeshNode(
            definitionKey,
            ownerFile,
            definition.ModelReference);

        if (string.IsNullOrWhiteSpace(definition.ModelReference) == false)
        {
            node.ResolvedModelReference = ResolveCandidate(
                definition.ModelReference,
                diagnostics,
                resolutionDiagnostics,
                activeDefinitions,
                $"model reference in {context}",
                VariantMeshCandidateKind.ModelReference);
        }

        foreach (var slot in definition.ChildSlots ?? [])
        {
            var resolvedSlot = new ResolvedVariantMeshSlot(
                slot.Name ?? string.Empty,
                slot.AttachmentPoint ?? string.Empty);

            // Preserve inline-before-external selection. Candidate outcomes are
            // additive and make the first successful choice independently auditable.
            foreach (var childMesh in slot.ChildMeshes ?? [])
            {
                var candidate = ResolveCandidate(
                    childMesh,
                    ownerFile,
                    diagnostics,
                    resolutionDiagnostics,
                    activeDefinitions,
                    $"slot '{resolvedSlot.Name}' in {context}");
                var selected = candidate?.HasRenderableContent == true;
                resolvedSlot.AddCandidateOutcome(new VariantMeshCandidateOutcome(
                    VariantMeshCandidateKind.InlineMesh,
                    childMesh.ModelReference,
                    selected ? VariantMeshCandidateSelectionReason.Selected : VariantMeshCandidateSelectionReason.NoRenderableContent,
                    selected,
                    selected
                        ? $"Selected inline mesh candidate for slot '{resolvedSlot.Name}' in {context}."
                        : $"Inline mesh candidate for slot '{resolvedSlot.Name}' in {context} had no renderable content."));
                if (selected)
                {
                    resolvedSlot.SelectedChild = candidate;
                    break;
                }
            }

            if (resolvedSlot.SelectedChild == null)
            {
                foreach (var childReference in slot.ChildReferences ?? [])
                {
                    var candidate = ResolveCandidate(
                        childReference.Reference,
                        diagnostics,
                        resolutionDiagnostics,
                        activeDefinitions,
                        $"slot '{resolvedSlot.Name}' in {context}",
                        VariantMeshCandidateKind.ExternalReference,
                        resolvedSlot);
                    if (candidate?.HasRenderableContent == true)
                    {
                        resolvedSlot.SelectedChild = candidate;
                        break;
                    }
                }
            }

            if (resolvedSlot.SelectedChild == null
                && ((slot.ChildMeshes?.Count ?? 0) > 0 || (slot.ChildReferences?.Count ?? 0) > 0))
            {
                var message = $"No candidate could be resolved for slot '{resolvedSlot.Name}' in {context}.";
                diagnostics.Add(message);
                var diagnostic = new ResolutionDiagnostic(ResolutionDiagnosticCode.VariantMeshCandidateRejected, message, ResolutionDiagnosticSeverity.Warning, null);
                resolutionDiagnostics.Add(diagnostic);
                resolvedSlot.ResolutionDiagnostics = new ResolutionDiagnostics([diagnostic]);
            }

            node.Slots.Add(resolvedSlot);
        }

        return node;
    }

    private ResolvedVariantMeshNode? ResolveCandidate(
        VariantMesh definition,
        PackFile ownerFile,
        List<string> diagnostics,
        List<ResolutionDiagnostic> resolutionDiagnostics,
        List<string> activeDefinitions,
        string context)
    {
        var node = ResolveInlineDefinition(definition, ownerFile, diagnostics, resolutionDiagnostics, activeDefinitions, context);
        if (node?.HasRenderableContent != true)
            return null;
        return node;
    }

    private ResolvedVariantMeshNode? ResolveInlineDefinition(
        VariantMesh definition,
        PackFile ownerFile,
        List<string> diagnostics,
        List<ResolutionDiagnostic> resolutionDiagnostics,
        List<string> activeDefinitions,
        string context)
    {
        var node = new ResolvedVariantMeshNode(
            $"{GetDefinitionKey(ownerFile)}::{context}",
            ownerFile,
            definition.ModelReference);

        if (string.IsNullOrWhiteSpace(definition.ModelReference) == false)
        {
            node.ResolvedModelReference = ResolveCandidate(
                definition.ModelReference,
                diagnostics,
                resolutionDiagnostics,
                activeDefinitions,
                $"model reference in {context}",
                VariantMeshCandidateKind.ModelReference);
        }

        foreach (var slot in definition.ChildSlots ?? [])
        {
            var resolvedSlot = new ResolvedVariantMeshSlot(
                slot.Name ?? string.Empty,
                slot.AttachmentPoint ?? string.Empty);

            foreach (var childMesh in slot.ChildMeshes ?? [])
            {
                var candidate = ResolveCandidate(childMesh, ownerFile, diagnostics, resolutionDiagnostics, activeDefinitions, $"slot '{resolvedSlot.Name}' in {context}");
                var selected = candidate?.HasRenderableContent == true;
                resolvedSlot.AddCandidateOutcome(new VariantMeshCandidateOutcome(
                    VariantMeshCandidateKind.InlineMesh,
                    childMesh.ModelReference,
                    selected ? VariantMeshCandidateSelectionReason.Selected : VariantMeshCandidateSelectionReason.NoRenderableContent,
                    selected,
                    selected
                        ? $"Selected inline mesh candidate for slot '{resolvedSlot.Name}' in {context}."
                        : $"Inline mesh candidate for slot '{resolvedSlot.Name}' in {context} had no renderable content."));
                if (selected)
                {
                    resolvedSlot.SelectedChild = candidate;
                    break;
                }
            }

            if (resolvedSlot.SelectedChild == null)
            {
                foreach (var childReference in slot.ChildReferences ?? [])
                {
                    var candidate = ResolveCandidate(
                        childReference.Reference,
                        diagnostics,
                        resolutionDiagnostics,
                        activeDefinitions,
                        $"slot '{resolvedSlot.Name}' in {context}",
                        VariantMeshCandidateKind.ExternalReference,
                        resolvedSlot);
                    if (candidate?.HasRenderableContent == true)
                    {
                        resolvedSlot.SelectedChild = candidate;
                        break;
                    }
                }
            }

            if (resolvedSlot.SelectedChild == null
                && ((slot.ChildMeshes?.Count ?? 0) > 0 || (slot.ChildReferences?.Count ?? 0) > 0))
            {
                diagnostics.Add($"No candidate could be resolved for slot '{resolvedSlot.Name}' in {context}.");
            }

            node.Slots.Add(resolvedSlot);
        }

        return node;
    }

    private ResolvedVariantMeshNode? ResolveCandidate(
        string? reference,
        List<string> diagnostics,
        List<ResolutionDiagnostic> resolutionDiagnostics,
        List<string> activeDefinitions,
        string context,
        VariantMeshCandidateKind kind,
        ResolvedVariantMeshSlot? outcomeSlot = null)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            var message = $"Empty candidate in {context}.";
            diagnostics.Add(message);
            resolutionDiagnostics.Add(new ResolutionDiagnostic(ResolutionDiagnosticCode.VariantMeshCandidateRejected, message, ResolutionDiagnosticSeverity.Warning, null));
            outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, VariantMeshCandidateSelectionReason.EmptyReference, false, message));
            return null;
        }

        var extensionType = _assetTypeClassifier.ClassifyExtension(reference);
        if (extensionType == ModelAssetType.Unsupported)
        {
            var message = $"Candidate '{reference}' in {context} has an unsupported VariantMesh extension.";
            diagnostics.Add(message);
            resolutionDiagnostics.Add(new ResolutionDiagnostic(ResolutionDiagnosticCode.UnsupportedModelInput, message, ResolutionDiagnosticSeverity.Warning, reference));
            outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, VariantMeshCandidateSelectionReason.UnsupportedExtension, false, message));
            return null;
        }

        var candidateFile = FindReference(reference);
        if (candidateFile == null)
        {
            var message = $"Candidate '{reference}' in {context} was not found; trying the next candidate.";
            diagnostics.Add(message);
            resolutionDiagnostics.Add(new ResolutionDiagnostic(ResolutionDiagnosticCode.VariantMeshCandidateRejected, message, ResolutionDiagnosticSeverity.Warning, reference));
            outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, VariantMeshCandidateSelectionReason.CandidateNotFound, false, message));
            return null;
        }

        if (IsVmd(candidateFile))
        {
            var diagnosticsBefore = resolutionDiagnostics.Count;
            var node = ResolveDefinition(candidateFile, diagnostics, resolutionDiagnostics, activeDefinitions, context);
            if (node?.HasRenderableContent == true)
            {
                var message = $"Selected external VariantMeshDefinition candidate '{reference}' in {context}.";
                outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, VariantMeshCandidateSelectionReason.Selected, true, message));
                return node;
            }

            var reason = resolutionDiagnostics.Skip(diagnosticsBefore).Any(x => x.Code == ResolutionDiagnosticCode.VariantMeshDefinitionCycle)
                ? VariantMeshCandidateSelectionReason.VariantMeshCycle
                : resolutionDiagnostics.Skip(diagnosticsBefore).Any(x => x.Code == ResolutionDiagnosticCode.VariantMeshDefinitionParseFailure)
                    ? VariantMeshCandidateSelectionReason.VariantMeshParseFailure
                    : VariantMeshCandidateSelectionReason.NoRenderableContent;
            var rejection = $"Nested VariantMeshDefinition candidate '{reference}' in {context} was rejected: {reason}.";
            outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, reason, false, rejection));
            return null;
        }

        if (!IsModel(candidateFile))
        {
            var message = $"Candidate '{DescribeFile(candidateFile)}' in {context} is not an RMV2, WSModel, or VariantMeshDefinition.";
            diagnostics.Add(message);
            resolutionDiagnostics.Add(new ResolutionDiagnostic(ResolutionDiagnosticCode.UnsupportedModelInput, message, ResolutionDiagnosticSeverity.Warning, candidateFile.Name));
            outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, VariantMeshCandidateSelectionReason.UnsupportedExtension, false, message));
            return null;
        }

        try
        {
            var asset = _modelAssetResolver.Resolve(candidateFile);
            var node = new ResolvedVariantMeshNode(
                GetDefinitionKey(candidateFile),
                candidateFile,
                null)
            {
                ModelAsset = asset
            };
            if (node.HasRenderableContent)
            {
                var message = $"Selected candidate '{reference}' in {context}.";
                outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, VariantMeshCandidateSelectionReason.Selected, true, message));
                return node;
            }

            var noContent = $"Candidate '{reference}' in {context} resolved without renderable content.";
            resolutionDiagnostics.Add(new ResolutionDiagnostic(ResolutionDiagnosticCode.VariantMeshCandidateRejected, noContent, ResolutionDiagnosticSeverity.Warning, reference));
            outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, VariantMeshCandidateSelectionReason.NoRenderableContent, false, noContent));
            return null;
        }
        catch (Exception exception)
        {
            var message = $"Candidate '{DescribeFile(candidateFile)}' in {context} could not be loaded; trying the next candidate. {exception.Message}";
            diagnostics.Add(message);
            resolutionDiagnostics.Add(new ResolutionDiagnostic(ResolutionDiagnosticCode.VariantMeshCandidateRejected, message, ResolutionDiagnosticSeverity.Warning, candidateFile.Name));
            outcomeSlot?.AddCandidateOutcome(new VariantMeshCandidateOutcome(kind, reference, VariantMeshCandidateSelectionReason.ModelResolutionFailed, false, message));
            return null;
        }
    }

    private PackFile? FindReference(string reference)
    {
        var normalizedReference = NormalizePackPath(reference).ToLowerInvariant();
        // Keep candidate lookup identical to ComplexMeshLoader: VMD paths are
        // pack-root-relative, not relative to the definition's containing
        // folder.  This also makes the default-candidate order deterministic
        // across the viewport and export paths.
        return _packFileService.FindFile(normalizedReference);
    }

    private string GetDefinitionKey(PackFile file)
        => NormalizeCyclePath(TryGetPackPath(file) ?? file.Name);

    private string? TryGetPackPath(PackFile file)
    {
        try
        {
            var fullPath = _packFileService.GetFullPath(file);
            return string.IsNullOrWhiteSpace(fullPath) ? file.Name : fullPath;
        }
        catch
        {
            return file.Name;
        }
    }

    private string DescribeFile(PackFile file)
        => TryGetPackPath(file) ?? file.Name;

    private static string NormalizePackPath(string path)
        => path.Replace('/', '\\').Trim().TrimStart('\\');

    private static string NormalizeCyclePath(string path)
        => NormalizePackPath(path).ToLowerInvariant();

    private bool IsVmd(PackFile file)
        => _assetTypeClassifier.Classify(file) == ModelAssetType.VariantMeshDefinition;

    private bool IsModel(PackFile file)
        => _assetTypeClassifier.Classify(file) is ModelAssetType.Rmv2 or ModelAssetType.WsModel;
}

public enum VariantMeshCandidateKind
{
    InlineMesh,
    ExternalReference,
    ModelReference,
}

public enum VariantMeshCandidateSelectionReason
{
    Selected,
    EmptyReference,
    CandidateNotFound,
    UnsupportedExtension,
    ModelResolutionFailed,
    VariantMeshParseFailure,
    VariantMeshCycle,
    NoRenderableContent,
}

public sealed class VariantMeshCandidateOutcome
{
    public VariantMeshCandidateOutcome(
        VariantMeshCandidateKind kind,
        string? reference,
        VariantMeshCandidateSelectionReason reason,
        bool isSelected,
        string message)
    {
        Kind = kind;
        Reference = reference;
        Reason = reason;
        IsSelected = isSelected;
        Message = message;
    }

    public VariantMeshCandidateKind Kind { get; }
    public string? Reference { get; }
    public VariantMeshCandidateSelectionReason Reason { get; }
    public bool IsSelected { get; }
    public string Message { get; }
}

public sealed class ResolvedVariantMeshComposition
{
    public ResolvedVariantMeshComposition(
        PackFile inputFile,
        ResolvedVariantMeshNode? root,
        IReadOnlyList<string> diagnostics)
        : this(inputFile, root, diagnostics, ResolutionDiagnostics.FromMessages(diagnostics))
    {
    }

    public ResolvedVariantMeshComposition(
        PackFile inputFile,
        ResolvedVariantMeshNode? root,
        IReadOnlyList<string> diagnostics,
        ResolutionDiagnostics resolutionDiagnostics)
    {
        InputFile = inputFile;
        Root = root;
        Diagnostics = new ReadOnlyCollection<string>(diagnostics.ToList());
        ResolutionDiagnostics = resolutionDiagnostics ?? ResolutionDiagnostics.Empty;
        ResolutionState = HasRenderableContent
            ? (ResolutionDiagnostics.IsEmpty ? ResolutionState.Resolved : ResolutionState.PartiallyResolved)
            : (ResolutionDiagnostics.IsEmpty ? ResolutionState.Rejected : ResolutionState.Failed);
        CandidateOutcomes = new ReadOnlyCollection<VariantMeshCandidateOutcome>(CollectCandidateOutcomes(root));
    }

    public PackFile InputFile { get; }
    public ResolvedVariantMeshNode? Root { get; }
    public IReadOnlyList<string> Diagnostics { get; }
    public ResolutionDiagnostics ResolutionDiagnostics { get; }
    public ResolutionState ResolutionState { get; }
    public IReadOnlyList<VariantMeshCandidateOutcome> CandidateOutcomes { get; }
    public bool HasRenderableContent => Root?.HasRenderableContent == true;

    private static List<VariantMeshCandidateOutcome> CollectCandidateOutcomes(ResolvedVariantMeshNode? node)
    {
        var outcomes = new List<VariantMeshCandidateOutcome>();
        if (node == null)
            return outcomes;

        foreach (var slot in node.Slots)
            outcomes.AddRange(slot.CandidateOutcomes);

        foreach (var slot in node.Slots)
        {
            if (slot.SelectedChild != null)
                outcomes.AddRange(CollectCandidateOutcomes(slot.SelectedChild));
        }

        if (node.ResolvedModelReference != null)
            outcomes.AddRange(CollectCandidateOutcomes(node.ResolvedModelReference));

        return outcomes;
    }
}

public sealed class ResolvedVariantMeshNode
{
    public ResolvedVariantMeshNode(string key, PackFile sourceFile, string? modelReference)
    {
        Key = key;
        SourceFile = sourceFile;
        ModelReference = modelReference;
    }

    public string Key { get; }
    public PackFile SourceFile { get; }
    public string? ModelReference { get; }
    public ResolvedModelAsset? ModelAsset { get; set; }
    public ResolvedVariantMeshNode? ResolvedModelReference { get; set; }
    public ResolutionDiagnostics ResolutionDiagnostics { get; set; } = ResolutionDiagnostics.Empty;
    public ResolutionState ResolutionState => ResolutionDiagnostics.IsEmpty
        ? ResolutionState.Resolved
        : ResolutionState.PartiallyResolved;
    public List<ResolvedVariantMeshSlot> Slots { get; } = [];

    public bool HasRenderableContent
        => (ModelAsset?.FirstLod.Count ?? 0) > 0
           || ResolvedModelReference?.HasRenderableContent == true
           || Slots.Any(x => x.SelectedChild?.HasRenderableContent == true);
}

public sealed class ResolvedVariantMeshSlot
{
    private readonly List<VariantMeshCandidateOutcome> _candidateOutcomes = [];

    public ResolvedVariantMeshSlot(string name, string attachmentPoint)
    {
        Name = name;
        AttachmentPoint = attachmentPoint;
    }

    public string Name { get; }
    public string AttachmentPoint { get; }
    public ResolvedVariantMeshNode? SelectedChild { get; set; }
    public ResolutionDiagnostics ResolutionDiagnostics { get; set; } = ResolutionDiagnostics.Empty;
    public IReadOnlyList<VariantMeshCandidateOutcome> CandidateOutcomes => _candidateOutcomes.AsReadOnly();

    internal void AddCandidateOutcome(VariantMeshCandidateOutcome outcome)
        => _candidateOutcomes.Add(outcome);
}
