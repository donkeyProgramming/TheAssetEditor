using Shared.GameFormats.AnimationMeta.Parsing;

namespace Shared.GameFormats.AnimationMeta.Definitions
{

    [MetaData("IMPACT_SPEED", 10)]
    public class ImpactSpeed_v10 : DecodedMetaEntryBase
    {
        [MetaDataTag(5)]
        public float Speed { get; set; }
    }
}
