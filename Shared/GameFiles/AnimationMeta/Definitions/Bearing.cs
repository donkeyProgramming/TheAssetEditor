using Shared.GameFormats.AnimationMeta.Parsing;

namespace Shared.GameFormats.AnimationMeta.Definitions
{
    [MetaData("BEARING", 10)]
    public class Bearing_v10 : DecodedMetaEntryBase
    {
        [MetaDataTag(5)]
        public float Unk { get; set; }
    }
}
