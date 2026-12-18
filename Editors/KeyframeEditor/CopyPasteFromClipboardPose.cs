using Editors.KeyframeEditor;
using Editors.KeyframeEditor.Commands;
using GameWorld.Core.Commands.Bone.Clipboard;
using Newtonsoft.Json;

namespace AnimationEditor.AnimationKeyframeEditor
{
    internal class CopyPasteFromClipboardPose
    {
        private readonly AnimationKeyframeEditorViewModel _parent;

        public CopyPasteFromClipboardPose(AnimationKeyframeEditorViewModel parent)
        {
            _parent = parent;
        }

        // Null if the clipboard holds no copied frames, after telling the user
        private BoneTransformClipboardData ParseClipboard()
        {
            BoneTransformClipboardData frames = null;
            try
            {
                frames = JsonConvert.DeserializeObject<BoneTransformClipboardData>(_parent.ReadClipboard());
            }
            catch (JsonException)
            {
            }

            if (frames == null)
                _parent.ShowMessage("AnimationKeyframeEditor.Dialog.InvalidClipboard");
            return frames;
        }

        private bool ConfirmSkeleton(BoneTransformClipboardData frames, string skeletonName) =>
            frames.SkeletonName == skeletonName || _parent.DontWarnDifferentSkeletons.Value ||
            _parent.Confirm("AnimationKeyframeEditor.Dialog.DifferentSkeleton", frames.SkeletonName, skeletonName);

        private bool ConfirmPaste(string skeletonName, int firstFrame, int pastedFrames, int frameCount, bool onlySelectedBones)
        {
            var addedFrames = Math.Max(0, firstFrame + pastedFrames - frameCount);
            var key = onlySelectedBones ? "AnimationKeyframeEditor.Dialog.ConfirmPasteSelectedBones" : "AnimationKeyframeEditor.Dialog.ConfirmPaste";
            return _parent.Confirm(key, pastedFrames, firstFrame, skeletonName, addedFrames);
        }

        public int GetClipboardFramesLength()
        {
            return ParseClipboard()?.Frames.Count ?? 0;
        }

        public void  CopyCurrentFrameUpToEndFrame()
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            _parent.Pause();
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            var endFrame = _parent.Rider.Player.AnimationClip.DynamicFrames.Count;
            var skeleton = _parent.Rider.Skeleton;
            var frames = _parent.Rider.AnimationClip;
            var jsonText = JsonConvert.SerializeObject(AnimationClipboardCreator.CreateFrameClipboard(skeleton, frames, currentFrame, endFrame));
            _parent.WriteClipboard(jsonText);
            _parent.ShowMessage("AnimationKeyframeEditor.Dialog.FramesCopied", currentFrame, endFrame - 1);
        }

        public void CopySingle()
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            _parent.Pause();
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            var skeleton = _parent.Rider.Skeleton;
            var frames = _parent.Rider.AnimationClip;
            var jsonText = JsonConvert.SerializeObject(AnimationClipboardCreator.CreateFrameClipboard(skeleton, frames, currentFrame, currentFrame + 1));
            _parent.WriteClipboard(jsonText);

            if (_parent.IncrementFrameAfterCopyOperation.Value)
                _parent.NextFrame();
        }

        public void PasteSingle()
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            _parent.Pause();
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            var skeleton = _parent.Rider.Skeleton;
            var parsedClipboardFrame = ParseClipboard();
            if (parsedClipboardFrame == null)
                return;

            if (!ConfirmSkeleton(parsedClipboardFrame, skeleton.SkeletonName))
                return;

            _parent.CommandFactory.CreateWithBuilder<PasteWholeInRangeTransformFromClipboardBoneCommand>().Configure(x => x.Configure(
                skeleton, 
                parsedClipboardFrame,
                _parent.Rider.AnimationClip, 
                currentFrame, 1, 
                _parent.PastePosition.Value, _parent.PasteRotation.Value, true)).BuildAndExecute();

            if (_parent.IncrementFrameAfterCopyOperation.Value)
            {
                _parent.NextFrame();
            }
        }

        public void PasteMultipleUpToRange(int pastedFramesLength)
        {
            if (!_parent.CheckAnimationLoaded())
                return;
            
            _parent.Pause();
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            var maxFrame = _parent.Rider.AnimationClip.DynamicFrames.Count;
            var skeleton = _parent.Rider.Skeleton;

            var parsedClipboardFrame = ParseClipboard();
            if (parsedClipboardFrame == null)
                return;

            if (!ConfirmSkeleton(parsedClipboardFrame, skeleton.SkeletonName))
                return;

            var framesCount = parsedClipboardFrame.Frames.Keys.Count;
            if (pastedFramesLength > framesCount)
            {
                _parent.ShowMessage("AnimationKeyframeEditor.Dialog.RangeTooLong", pastedFramesLength, framesCount);
                return;
            }

            if (!ConfirmPaste(skeleton.SkeletonName, currentFrame, pastedFramesLength, maxFrame, false))
                return;

            _parent.CommandFactory.CreateWithBuilder<PasteWholeInRangeTransformFromClipboardBoneCommand>().Configure(x => x.Configure(
                skeleton, 
                parsedClipboardFrame,
               _parent.Rider.AnimationClip,
               currentFrame, pastedFramesLength,
               _parent.PastePosition.Value, _parent.PasteRotation.Value, true)).BuildAndExecute();

            if (_parent.IncrementFrameAfterCopyOperation.Value)
            {
                _parent.NextFrame();
            }
        }

        public void PasteAll()
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            _parent.Pause();
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            var skeleton = _parent.Rider.Skeleton;
            var parsedClipboardFrame = ParseClipboard();
            if (parsedClipboardFrame == null)
                return;

            if (!ConfirmSkeleton(parsedClipboardFrame, skeleton.SkeletonName))
                return;

            var pastedFramesLength = parsedClipboardFrame.Frames.Count;
            var maxFrame = _parent.Rider.Player.AnimationClip.DynamicFrames.Count;

            if (!ConfirmPaste(skeleton.SkeletonName, 0, pastedFramesLength, maxFrame, false))
                return;

            _parent.CommandFactory.CreateWithBuilder<PasteWholeTransformFromClipboardBoneCommand>().Configure(x => x.Configure(
                skeleton, 
                parsedClipboardFrame, 
                _parent.Rider.AnimationClip,
                _parent.PastePosition.Value, _parent.PasteRotation.Value, true)).BuildAndExecute();

            if (_parent.IncrementFrameAfterCopyOperation.Value)
            {
                _parent.NextFrame();
            }
        }

        public void PasteAllIntoSelectedNodes()
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            if (!_parent.CheckBonesSelected())
                return;

            _parent.Pause();
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            var skeleton = _parent.Rider.Skeleton;
            var maxFrame = _parent.Rider.Player.AnimationClip.DynamicFrames.Count;
            var parsedClipboardFrame = ParseClipboard();
            if (parsedClipboardFrame == null)
                return;

            if (!ConfirmSkeleton(parsedClipboardFrame, skeleton.SkeletonName))
                return;


            var pastedFramesLength = parsedClipboardFrame.Frames.Count;

            if (!ConfirmPaste(skeleton.SkeletonName, 0, pastedFramesLength, maxFrame, true))
                return;

            _parent.CommandFactory.CreateWithBuilder<PasteIntoSelectedBonesTransformFromClipboardBoneCommand>().Configure(x => x.Configure(
                skeleton, 
                parsedClipboardFrame, 
                _parent.Rider.AnimationClip,
                _parent.GetSelectedBones(), 
                _parent.PastePosition.Value, _parent.PasteRotation.Value, true)).BuildAndExecute();

            if (_parent.IncrementFrameAfterCopyOperation.Value)
            {
                _parent.Rider.Player.CurrentFrame++;
            }
        }

        public void PasteMultipleUpToRangeIntoSelectedBones(int pastedFramesLength)
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            if (!_parent.CheckBonesSelected())
                return;

            _parent.Pause();
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            var maxFrame = _parent.Rider.AnimationClip.DynamicFrames.Count;
            var skeleton = _parent.Rider.Skeleton;

            var parsedClipboardFrame = ParseClipboard();
            if (parsedClipboardFrame == null)
                return;

            if (!ConfirmSkeleton(parsedClipboardFrame, skeleton.SkeletonName))
                return;

            var framesCount = parsedClipboardFrame.Frames.Keys.Count;
            if (pastedFramesLength > framesCount)
            {
                _parent.ShowMessage("AnimationKeyframeEditor.Dialog.RangeTooLong", pastedFramesLength, framesCount);
                return;
            }

            if (!ConfirmPaste(skeleton.SkeletonName, currentFrame, pastedFramesLength, maxFrame, true))
                return;

            _parent.CommandFactory.CreateWithBuilder<PasteIntoSelectedBonesInRangeTransformFromClipboardBoneCommand>().Configure(x => x.Configure(
                skeleton, 
                parsedClipboardFrame, 
                _parent.Rider.AnimationClip,
                currentFrame, pastedFramesLength, 
                _parent.GetSelectedBones(), 
                _parent.PastePosition.Value, _parent.PasteRotation.Value, true)).BuildAndExecute();

            if (_parent.IncrementFrameAfterCopyOperation.Value)
            {
                _parent.NextFrame();
            }
        }

        public void PasteSingleIntoSelectedBones()
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            if (!_parent.CheckBonesSelected())
                return;

            _parent.Pause();
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            var skeleton = _parent.Rider.Skeleton;
            var parsedClipboardFrame = ParseClipboard();
            if (parsedClipboardFrame == null)
                return;

            if (!ConfirmSkeleton(parsedClipboardFrame, skeleton.SkeletonName))
                return;

            _parent.CommandFactory.CreateWithBuilder<PasteIntoSelectedBonesInRangeTransformFromClipboardBoneCommand>().Configure(x => x.Configure(
                skeleton, 
                parsedClipboardFrame, 
                _parent.Rider.AnimationClip,
                currentFrame, 1, 
                _parent.GetSelectedBones(),
                _parent.PastePosition.Value, _parent.PasteRotation.Value, true)).BuildAndExecute();

            if (_parent.IncrementFrameAfterCopyOperation.Value)
            {
                _parent.NextFrame();
            }
        }
    }
}
