using System.Collections;
using System.Collections.ObjectModel;

namespace GameWorld.Core.Services;

public enum ResolutionState
{
    Resolved = 0,
    Success = 0,
    PartiallyResolved = 1,
    Partial = 1,
    Failed = 2,
    Rejected = 3,
}

public enum ResolutionDiagnosticSeverity
{
    Warning,
    Error,
}

public enum ResolutionDiagnosticCategory
{
    Geometry,
    WsModel,
    Material,
    Texture,
    UnsupportedMesh,
    VariantMeshDefinition,
    Candidate,
}

public enum ResolutionDiagnosticCode
{
    GeometryMissing = 1,
    GeometryUnreadable = 2,
    GeometryMissingOrUnreadable = 1,
    WsModelMissing = 3,
    WsModelUnreadable = 4,
    WsModelMissingOrUnreadable = 3,
    MaterialMissing = 5,
    MaterialUnreadable = 6,
    MaterialMissingOrUnreadable = 5,
    TextureMissing = 7,
    TextureUnreadable = 8,
    TextureMissingOrUnreadable = 7,
    UnsupportedRmv2Mesh = 9,
    UnsupportedMesh = 9,
    VariantMeshDefinitionParseFailure = 10,
    VmdParseFailure = 10,
    VariantMeshDefinitionCycle = 11,
    VmdCycle = 11,
    VariantMeshCandidateRejected = 12,
    VmdCandidateRejected = 12,
    CandidateRejected = 12,
    WsModelMappingMissing = 13,
    WsModelMappingDuplicate = 14,
    UnsupportedModelInput = 15,
}

public sealed class ResolutionDiagnostic
{
    public ResolutionDiagnostic(
        ResolutionDiagnosticCode code,
        string message,
        ResolutionDiagnosticSeverity severity = ResolutionDiagnosticSeverity.Warning,
        string? path = null,
        int? lodIndex = null,
        int? partIndex = null)
    {
        Code = code;
        Message = message ?? throw new ArgumentNullException(nameof(message));
        Severity = severity;
        Path = path;
        LodIndex = lodIndex;
        PartIndex = partIndex;
    }

    public ResolutionDiagnosticCode Code { get; }
    public string Message { get; }
    public ResolutionDiagnosticSeverity Severity { get; }
    public string? Path { get; }
    public int? LodIndex { get; }
    public int? PartIndex { get; }

    public ResolutionDiagnosticCategory Category => Code switch
    {
        ResolutionDiagnosticCode.GeometryMissing or ResolutionDiagnosticCode.GeometryUnreadable => ResolutionDiagnosticCategory.Geometry,
        ResolutionDiagnosticCode.WsModelMissing or ResolutionDiagnosticCode.WsModelUnreadable
            or ResolutionDiagnosticCode.WsModelMappingMissing or ResolutionDiagnosticCode.WsModelMappingDuplicate => ResolutionDiagnosticCategory.WsModel,
        ResolutionDiagnosticCode.MaterialMissing or ResolutionDiagnosticCode.MaterialUnreadable => ResolutionDiagnosticCategory.Material,
        ResolutionDiagnosticCode.TextureMissing or ResolutionDiagnosticCode.TextureUnreadable => ResolutionDiagnosticCategory.Texture,
        ResolutionDiagnosticCode.UnsupportedRmv2Mesh => ResolutionDiagnosticCategory.UnsupportedMesh,
        ResolutionDiagnosticCode.VariantMeshDefinitionParseFailure or ResolutionDiagnosticCode.VariantMeshDefinitionCycle => ResolutionDiagnosticCategory.VariantMeshDefinition,
        ResolutionDiagnosticCode.VariantMeshCandidateRejected or ResolutionDiagnosticCode.UnsupportedModelInput => ResolutionDiagnosticCategory.Candidate,
        _ => ResolutionDiagnosticCategory.Candidate,
    };
}

public sealed class ResolutionDiagnostics : IReadOnlyList<ResolutionDiagnostic>
{
    public ResolutionDiagnostics(IEnumerable<ResolutionDiagnostic>? diagnostics = null)
    {
        Items = new ReadOnlyCollection<ResolutionDiagnostic>((diagnostics ?? []).ToList());
    }

    public static ResolutionDiagnostics Empty { get; } = new ResolutionDiagnostics();

    public IReadOnlyList<ResolutionDiagnostic> Items { get; }
    public IReadOnlyList<string> Messages => Items.Select(x => x.Message).ToList();
    public bool HasErrors => Items.Any(x => x.Severity == ResolutionDiagnosticSeverity.Error);
    public bool IsEmpty => Items.Count == 0;

    public int Count => Items.Count;
    public ResolutionDiagnostic this[int index] => Items[index];

    public IEnumerator<ResolutionDiagnostic> GetEnumerator() => Items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public static ResolutionDiagnostics FromMessages(IEnumerable<string>? messages)
    {
        var diagnostics = new List<ResolutionDiagnostic>();
        foreach (var message in messages ?? [])
        {
            var code = Classify(message);
            diagnostics.Add(new ResolutionDiagnostic(code, message));
        }
        return new ResolutionDiagnostics(diagnostics);
    }

    private static ResolutionDiagnosticCode Classify(string message)
    {
        if (message.Contains("cycle", StringComparison.OrdinalIgnoreCase))
            return ResolutionDiagnosticCode.VariantMeshDefinitionCycle;
        if (message.Contains("parse", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Unable to parse VariantMeshDefinition", StringComparison.OrdinalIgnoreCase))
            return ResolutionDiagnosticCode.VariantMeshDefinitionParseFailure;
        if (message.Contains("not found", StringComparison.OrdinalIgnoreCase)
            || message.Contains("could not be loaded", StringComparison.OrdinalIgnoreCase)
            || message.Contains("not an RMV2", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Empty candidate", StringComparison.OrdinalIgnoreCase)
            || message.Contains("No candidate", StringComparison.OrdinalIgnoreCase))
            return ResolutionDiagnosticCode.VariantMeshCandidateRejected;
        if (message.Contains("geometry", StringComparison.OrdinalIgnoreCase)
            && (message.Contains("missing", StringComparison.OrdinalIgnoreCase)
                || message.Contains("references missing", StringComparison.OrdinalIgnoreCase)))
            return ResolutionDiagnosticCode.GeometryMissing;
        if (message.Contains("geometry", StringComparison.OrdinalIgnoreCase)
            && message.Contains("Unable to read", StringComparison.OrdinalIgnoreCase))
            return ResolutionDiagnosticCode.GeometryUnreadable;
        if (message.Contains("WSModel", StringComparison.OrdinalIgnoreCase)
            && message.Contains("read", StringComparison.OrdinalIgnoreCase))
            return ResolutionDiagnosticCode.WsModelUnreadable;
        if (message.Contains("material", StringComparison.OrdinalIgnoreCase)
            && message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            return ResolutionDiagnosticCode.MaterialMissing;
        if (message.Contains("material", StringComparison.OrdinalIgnoreCase)
            && message.Contains("Unable to read", StringComparison.OrdinalIgnoreCase))
            return ResolutionDiagnosticCode.MaterialUnreadable;
        if (message.Contains("unsupported mesh", StringComparison.OrdinalIgnoreCase))
            return ResolutionDiagnosticCode.UnsupportedRmv2Mesh;
        return ResolutionDiagnosticCode.VariantMeshCandidateRejected;
    }
}
