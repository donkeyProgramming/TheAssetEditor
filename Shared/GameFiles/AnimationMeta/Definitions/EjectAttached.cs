using Microsoft.Xna.Framework;
using Shared.GameFormats.AnimationMeta.Parsing;

namespace Shared.GameFormats.AnimationMeta.Definitions
{

    [MetaData("EJECT_ATTACHED", 10)]
    public class EjectAttached_v10 : DecodedMetaEntryBase
    {
        [MetaDataTag(5)]
        public Vector3 Direction { get; set; }
    }
}
