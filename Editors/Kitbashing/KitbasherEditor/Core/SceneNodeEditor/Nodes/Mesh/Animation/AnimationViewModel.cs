using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Core.RootScene;
using Editors.KitbasherEditor.Events;
using Editors.Shared.Core.Editors.BoneMapping;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Shared.Core.Events;
using Shared.Core.Services;
using Shared.Ui.Common;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Animation
{
    public partial class AnimationViewModel : ObservableObject, IDisposable
    {
        private readonly KitbasherRootScene _kitbasherRootScene;
        private readonly ISkeletonAnimationLookUpHelper _animLookUp;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;
        private readonly IEventHub _eventHub;
        Rmv2MeshNode? _meshNode;

        [ObservableProperty] public partial string SkeletonName { get; set; } = string.Empty;
        [ObservableProperty] public partial List<AnimatedBone> AnimatedBones  { get; set; }
        [ObservableProperty] public partial FilterCollection<AnimatedBone> AttachableBones { get; set; } = new(null);
        [ObservableProperty] public partial int AnimationMatrixOverride { get; set; } = -1;

        public AnimationViewModel(KitbasherRootScene kitbasherRootScene, ISkeletonAnimationLookUpHelper animLookUp, IStandardDialogs standardDialogs, LocalizationManager localizationManager, IEventHub eventHub)
        {
            _kitbasherRootScene = kitbasherRootScene;
            _animLookUp = animLookUp;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _eventHub = eventHub;
        }

        public void Initialize(Rmv2MeshNode meshNode)
        {
            _meshNode = meshNode;

            AnimationMatrixOverride = _meshNode.AnimationMatrixOverride;
            SkeletonName = _meshNode.Geometry.SkeletonName;

            var skeletonFile = _animLookUp.GetSkeletonFileFromName(SkeletonName);
            var bones = _meshNode.Geometry.GetUniqeBlendIndices();

            if (skeletonFile == null)
                SkeletonName = SkeletonName + "[MISSING from packs]";

            // Make sure the bones are valid, mapping can cause issues! 
            if (bones.Count != 0 && skeletonFile != null)
            {
                var activeBonesMin = bones.Min(x => x);
                var activeBonesMax = bones.Max(x => x);
                var skeletonBonesMax = skeletonFile.Bones.Max(x => x.Id);

                var hasValidBoneMapping = activeBonesMin >= 0 && skeletonBonesMax >= activeBonesMax;
                if (!hasValidBoneMapping)
                    _standardDialogs.ShowDialogBox(_localizationManager.Get("KitbasherTool.InvalidBones"), _localizationManager.Get("Dialog.WarningTitle"));

                var boneList = AnimatedBoneHelper.CreateFlatSkeletonList(skeletonFile);

                if (skeletonFile != null && hasValidBoneMapping)
                {
                    AnimatedBones = boneList
                        .OrderBy(x => x.BoneIndex.Value)
                        .ToList();
                }
            }

            var existingSkeletonMeshNode = _meshNode.GetParentModel();
            var meshNodes = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(existingSkeletonMeshNode);
            var existingSkeltonName = meshNodes.First().Geometry.SkeletonName;

            var existingSkeletonFile = _animLookUp.GetSkeletonFileFromName(existingSkeltonName);
            if (existingSkeletonFile != null)
                AttachableBones.UpdatePossibleValues(AnimatedBoneHelper.CreateFlatSkeletonList(existingSkeletonFile), new AnimatedBone(-1, "none"));

            AttachableBones.SelectedItemChanged += ModelBoneList_SelectedItemChanged;
            AttachableBones.SearchFilter = (value, rx) => { return rx.Match(value.Name.Value).Success; };
            AttachableBones.SelectedItem = AttachableBones.PossibleValues.FirstOrDefault(x => x.Name.Value == _meshNode.AttachmentPointName);
        }

        private void ModelBoneList_SelectedItemChanged(AnimatedBone newValue)
        {
            var mainNode = _meshNode.GetParentModel() as MainEditableNode;
            if (mainNode == null)
                return;

            if (newValue != null && newValue.BoneIndex.Value != -1)
            {
                _meshNode.AttachmentPointName = newValue.Name.Value;
                _meshNode.AttachmentBoneResolver = new SkeletonBoneAnimationResolver(_kitbasherRootScene, newValue.BoneIndex.Value);
            }
            else
            {
                _meshNode.AttachmentPointName = null;
                _meshNode.AttachmentBoneResolver = null;
            }
        }

        partial void OnAnimationMatrixOverrideChanged(int value)
        {
            if (_meshNode == null || _meshNode.AnimationMatrixOverride == value)
                return;

            _meshNode.AnimationMatrixOverride = value;
            _eventHub.Publish(new KitbashPanelEditedEvent(_meshNode));
        }

        public void Dispose()
        {
            AttachableBones.SelectedItemChanged -= ModelBoneList_SelectedItemChanged;
        }

    }
}
