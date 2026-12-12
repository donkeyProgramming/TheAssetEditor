using System.Text.Json.Serialization;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Commands.Bone.Clipboard
{
    public class BoneTransformClipboardData
    {
        [JsonInclude]
        public string SkeletonName;
        [JsonInclude]
        public Dictionary<int, Frame> Frames = new();
        public struct Frame
        {
            [JsonInclude]
            public Dictionary<string, Vector3> BoneIdToPosition = new();
            [JsonInclude]
            public Dictionary<string, Quaternion> BoneIdToQuaternion = new();
            [JsonInclude]
            public Dictionary<string, Vector3> BoneIdToScale = new();
            public Frame() { }
        }
    }
}
