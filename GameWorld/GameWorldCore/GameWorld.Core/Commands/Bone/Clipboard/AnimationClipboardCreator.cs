using GameWorld.Core.Animation;

namespace GameWorld.Core.Commands.Bone.Clipboard
{
    /// <summary>Copies an animation's frames into the clipboard format the bone paste commands read.</summary>
    public static class AnimationClipboardCreator
    {
        public static BoneTransformClipboardData CreateFrameClipboard(GameSkeleton skeleton, AnimationClip currentFrames, int startFrame, int endFrame)
        {
            var output = new BoneTransformClipboardData();

            output.SkeletonName = skeleton.SkeletonName;

            for (int frameNr = startFrame; frameNr < endFrame; frameNr++)
            {

                var frames = new BoneTransformClipboardData.Frame();
                for (int boneId = 0; boneId < currentFrames.DynamicFrames[frameNr].Position.Count; boneId++)
                {
                    var transform = currentFrames.DynamicFrames[frameNr];
                    var boneName = skeleton.GetBoneNameByIndex(boneId);

                    frames.BoneIdToPosition.Add(boneName, transform.Position[boneId]);
                    frames.BoneIdToQuaternion.Add(boneName, transform.Rotation[boneId]);
                    frames.BoneIdToScale.Add(boneName, transform.Scale[boneId]);
                }
                output.Frames.Add(frameNr, frames);
            }

            return output;
        }
    }
}
