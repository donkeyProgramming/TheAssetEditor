using Editors.KeyframeEditor;
using Editors.KeyframeEditor.Commands;

namespace AnimationEditor.AnimationKeyframeEditor
{
    internal class CopyPastePose
    {
        private readonly AnimationKeyframeEditorViewModel _parent;

        public CopyPastePose(AnimationKeyframeEditorViewModel parent)
        {
            _parent = parent;
        }

        public void PastePreviousEditedNodesIntoCurrentPose()
        {
            var currentFrame = _parent.Rider.Player.CurrentFrame;
            if (!_parent.CheckAnimationLoaded())
                return;

            if (_parent.GetModifiedBones()  == null || _parent.GetModifiedBones().Count == 0)
            {
                _parent.ShowMessage("AnimationKeyframeEditor.Dialog.NoBonesModified");
                return;
            }

            _parent.Pause();
            _parent.CommandFactory.CreateWithBuilder<PasteIntoSelectedBonesTransformBoneCommand>().Configure(x => x.Configure(
                _parent.Rider.AnimationClip.DynamicFrames[_parent.GetModifiedFrameNr()].Clone(),
                _parent.Rider.AnimationClip, currentFrame, _parent.GetModifiedBones(),
                _parent.PastePosition.Value, _parent.PasteRotation.Value, true)).BuildAndExecute();

            if (_parent.IncrementFrameAfterCopyOperation.Value)
            {
                _parent.NextFrame();
            }
        }
    }
}
