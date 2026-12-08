using Shared.GameFormats.AnimationMeta.Parsing;

namespace Shared.GameFormats.AnimationMeta.Definitions
{
    [MetaData("RESCALE", 10)]
    public class ReScale : DecodedMetaEntryBase
    {
        [MetaDataTag(5, "")]
        public float Scale { get; set; }
    }
}
