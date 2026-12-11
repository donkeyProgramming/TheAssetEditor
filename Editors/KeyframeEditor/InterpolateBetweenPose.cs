using Editors.KeyframeEditor;
using Editors.KeyframeEditor.Commands;

namespace AnimationEditor.AnimationKeyframeEditor
{
    internal class InterpolateBetweenPose
    {
        private readonly AnimationKeyframeEditorViewModel _parent;
        
        public int KeyFrameNrA {
            get => _keyframeNrA;
            private set
            {
                _keyframeNrA = value;
            }
        }
        private int _keyframeNrA;

        public int KeyFrameNrB
        {
            get => _keyframeNrB;
            private set
            {
                _keyframeNrB = value;
            }
        }
        private int _keyframeNrB;

        public InterpolateBetweenPose(AnimationKeyframeEditorViewModel parent) 
        {
            _parent = parent;
        }

        public void Reset()
        {
            _keyframeNrA = -1;
            _keyframeNrB = -1;
            _parent.SelectedFrameAInterpolation.Value = "-";
            _parent.SelectedFrameBInterpolation.Value = "-";
        }

        private bool Check()
        {
            var noKeyframeSelected = false;

            if (_keyframeNrA == -1) noKeyframeSelected = true;
            if (_keyframeNrB == -1) noKeyframeSelected = true;
            
            if(noKeyframeSelected)
            {
                _parent.ShowMessage("AnimationKeyframeEditor.Dialog.SelectKeyframes");
                return false;
            }

            if (!_parent.CheckAnimationLoaded())
                return false;


            return true;
        }

        private bool CheckForBones()
        {
            if (_parent.InterpolationOnlyOnSelectedBones)
            {
                if (!_parent.CheckBonesSelected())
                {
                    _parent.InterpolationOnlyOnSelectedBones = false;
                    return false;
                }
            }
            return true;
        }

        public void  ApplySingleFrame()
        {
            if(_parent.InterpolationOnlyOnSelectedBones)
                ApplyOnCurrentFrameSelectedBones();
            else
                ApplyOnCurrentFrame();
        }

        public void ApplyMultipleFrame()
        {
            if (_parent.InterpolationOnlyOnSelectedBones)
                ApplyAcrossFramesSelectedBones();
            else
                ApplyAcrossFrames();
        }

        private void ApplyOnCurrentFrame()
        {
            if (!Check()) return;
            _parent.CommandFactory.CreateWithBuilder<InterpolateFramesBoneCommand>().Configure(x => x.Configure(
                _parent.Rider.AnimationClip,
                _parent.Rider.Player.CurrentFrame,
                _keyframeNrA,
                _keyframeNrB,
                _parent.Skeleton,
                _parent.InterpolationValue,
                _parent.PastePosition.Value,
                _parent.PasteRotation.Value,
                true)).BuildAndExecute();
        }

        private void ApplyOnCurrentFrameSelectedBones()
        {
            if (!CheckForBones()) return;
            if (!Check()) return;

            _parent.CommandFactory.CreateWithBuilder<InterpolateFramesSelectedBonesBoneCommand>().Configure(x => x.Configure(
            _parent.Rider.AnimationClip,
            _parent.Rider.Player.CurrentFrame,
            _keyframeNrA,
            _keyframeNrB,
            _parent.Skeleton,
            _parent.InterpolationValue,
            _parent.GetSelectedBones(),
            _parent.PastePosition.Value,
            _parent.PasteRotation.Value,
            true)).BuildAndExecute();
        }

        private void ApplyAcrossFrames()
        {
            if (!Check()) return;

        }

        private void ApplyAcrossFramesSelectedBones()
        {
            if (!CheckForBones()) return;
            if (!Check()) return;

        }

        public void SelectFrameA(int frameNrA)
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            _keyframeNrA = frameNrA;
        }

        public void SelectFrameB(int frameNrB)
        {
            if (!_parent.CheckAnimationLoaded())
                return;

            _keyframeNrB = frameNrB;
        }        


    }
}
