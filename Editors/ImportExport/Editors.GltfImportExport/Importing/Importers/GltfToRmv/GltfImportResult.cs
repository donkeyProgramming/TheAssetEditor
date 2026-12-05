namespace Editors.GltfImportExport.Importing;

/// <summary>An <see cref="ImportResult"/> with what the glTF importer has to say about materials, scaling and the source's
/// front direction, shown as extra sections when the import ends.</summary>
public sealed record GltfImportResult(
    bool Succeeded,
    IReadOnlyList<string> OutputPaths,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors,
    Exception? Exception = null,
    HumanoidScaleImportSummary? HumanoidScale = null,
    MaterialImportSummary? MaterialSummary = null,
    SourceForwardImportSummary? SourceForward = null)
    : ImportResult(Succeeded, OutputPaths, Warnings, Errors, Exception)
{
    public static GltfImportResult Success(
        IReadOnlyList<string> outputPaths,
        IReadOnlyList<string>? warnings = null,
        HumanoidScaleImportSummary? humanoidScale = null,
        MaterialImportSummary? materialSummary = null,
        SourceForwardImportSummary? sourceForward = null) =>
        new(
            true,
            outputPaths,
            warnings ?? [],
            [],
            HumanoidScale: humanoidScale,
            MaterialSummary: materialSummary,
            SourceForward: sourceForward);

    public static new GltfImportResult Failure(Exception exception) =>
        new(false, [], [], [exception.Message], exception);

    public static new GltfImportResult Failure(IReadOnlyList<string> errors) =>
        new(false, [], [], errors);

    public override IReadOnlyList<ImportResultSection> Details
    {
        get
        {
            var sections = new List<ImportResultSection>();
            if (MaterialSummary != null)
            {
                var materialItems = MaterialSummary.MaskedMaterials
                    .Select(item => $"Alpha-masked material \"{item.MaterialName}\": WH3 alpha test turned on, base colour cutoff {item.AlphaCutoff:0.###}.")
                    .Concat(MaterialSummary.SkippedSemantics.Select(item =>
                        $"Material \"{item.MaterialName}\": skipped the glTF {GetMaterialSemanticDisplayName(item.Semantic)} channel, which has no reliable game equivalent."))
                    .ToList();
                if (materialItems.Count != 0)
                    sections.Add(new("Materials:", materialItems));
            }

            if (HumanoidScale != null)
            {
                var scale = HumanoidScale;
                sections.Add(new("Automatic humanoid scaling:",
                [
                    scale.SourceHeight != null ? $"Source height: {scale.SourceHeight.Value:0.####}" : "Source height: not measured",
                    scale.ReferenceHeight != null ? $"humanoid01 reference height: {scale.ReferenceHeight.Value:0.####}" : "humanoid01 reference height: not measured",
                    $"Scale factor: {scale.ScaleFactor:0.######}",
                    scale.Reason,
                ]));
            }

            if (SourceForward != null)
                sections.Add(new("Source front direction:", [$"Used: {SourceForward.SourceDirection}", SourceForward.Conversion]));

            return sections;
        }
    }

    private static string GetMaterialSemanticDisplayName(string semantic) => semantic switch
    {
        "Emissive" => "emissive",
        "Occlusion" => "occlusion",
        _ => $"\"{semantic}\"",
    };
}

public sealed record HumanoidScaleImportSummary(
    bool Applied,
    float? SourceHeight,
    float? ReferenceHeight,
    float ScaleFactor,
    string Reason);

public sealed record SourceForwardImportSummary(
    string SourceDirection,
    string Conversion);

public sealed record MaterialImportSummary(
    IReadOnlyList<MaskedMaterialImportSummary> MaskedMaterials,
    IReadOnlyList<SkippedMaterialSemantic> SkippedSemantics);

public sealed record MaskedMaterialImportSummary(
    string MaterialName,
    float AlphaCutoff);

public sealed record SkippedMaterialSemantic(
    string MaterialName,
    string Semantic);
