using Shared.GameFormats.AnimationMeta.Parsing;

namespace Shared.GameFormats.AnimationMeta.Definitions
{
    [MetaData("RIDER_IDLE_SPEED_SCALE", 10)]
    public class RiderIdleSpeedScale : DecodedMetaEntryBase
    {
        [MetaDataTag(5, "Likely speeds up/slows down rider animations.")]
        public float AnimationSpeedScale { get; set; }
    }
}
