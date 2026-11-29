using Shared.GameFormats.AnimationMeta.Parsing;

namespace Editors.AnimationMeta.SuperView.Visualisation
{
    /// <summary>
    /// Why the preview drew a tag only in part, or not at all: a file that is not in the loaded packs, a missing docking
    /// slot or bone, or values the drawing refuses. ReasonKey is a localisation key with one {0}, filled with Detail.
    /// </summary>
    public sealed record MetaDataBuildProblem(ParsedMetadataAttribute Source, string ReasonKey, string Detail = "");
}
