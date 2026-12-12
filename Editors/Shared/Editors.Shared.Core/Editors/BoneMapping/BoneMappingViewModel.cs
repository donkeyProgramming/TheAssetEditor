using System.Text.RegularExpressions;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Misc;
using Shared.Core.Services;
using Shared.Ui.Common;

namespace Editors.Shared.Core.Editors.BoneMapping
{
    public class BoneMappingViewModel : NotifyPropertyChangedImpl
    {
       // protected IAssetEditorWindow _parentWindow;
        protected RemappedAnimatedBoneConfiguration _configuration;
        protected readonly LocalizationManager _localizationManager;
        private readonly IStandardDialogs _standardDialogs;

        public FilterCollection<AnimatedBone> MeshBones { get; set; }
        public FilterCollection<AnimatedBone> ParentModelBones { get; set; }

        public NotifyAttr<bool> OnlyShowUsedBones { get; set; }
        public NotifyAttr<string> MeshSkeletonName { get; set; }
        public NotifyAttr<string> ParentSkeletonName { get; set; }
        public NotifyAttr<bool> ShowTransformSection { get; set; } = new NotifyAttr<bool>(false);
        public NotifyAttr<bool> ShowApplyButton { get; set; } = new NotifyAttr<bool>(false);

        public ICommand ClearMeshBonesFilterCommand { get; }
        public ICommand ClearParentModelBonesFilterCommand { get; }

        public BoneMappingViewModel(LocalizationManager localizationManager, IStandardDialogs standardDialogs)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            MeshBones = new FilterCollection<AnimatedBone>(null, OnBoneSelected);
            ParentModelBones = new FilterCollection<AnimatedBone>(null, OnParentBoneSelected);
            OnlyShowUsedBones = new NotifyAttr<bool>(true, (x) => MeshBones.RefreshFilter());
            ClearMeshBonesFilterCommand = new RelayCommand(() => MeshBones.Filter = "");
            ClearParentModelBonesFilterCommand = new RelayCommand(() => ParentModelBones.Filter = "");
        }

        public void Initialize(/*IAssetEditorWindow parentWindow,*/ RemappedAnimatedBoneConfiguration configuration)
        {
            //_parentWindow = parentWindow;
            _configuration = configuration;
            CreateFromConfiguration(_configuration);

            MeshBones.SelectedItem = MeshBones.Values.FirstOrDefault();
            MeshBones.SearchFilterExtended += FilterMeshBones;
            MeshBones.RefreshFilter();

            ParentModelBones.SearchFilterExtended += FilterMeshBones;
            ParentModelBones.RefreshFilter();
        }

        void CreateFromConfiguration(RemappedAnimatedBoneConfiguration config)
        {
            var boneSelector = _configuration?.SkeletonBoneHighlighter;
            _configuration = config;
            if (_configuration.SkeletonBoneHighlighter == null)
                _configuration.SkeletonBoneHighlighter = boneSelector;

            MeshBones.UpdatePossibleValues(config.MeshBones);
            MeshSkeletonName = new NotifyAttr<string>(config.MeshSkeletonName);

            ParentModelBones.UpdatePossibleValues(config.ParentModelBones);
            ParentSkeletonName = new NotifyAttr<string>(config.ParnetModelSkeletonName);
        }

        void FilterMeshBones(FilterCollection<AnimatedBone> value, Regex regex)
        {
            AnimatedBoneHelper.FilterBoneList(regex, OnlyShowUsedBones.Value, value.PossibleValues);
        }

        public virtual void ClearBindingSelfAndChildren()
        {
            if (MeshBones.SelectedItem == null)
            {
                ShowError("KitbasherTool.BoneMapping.NoBoneSelected");
                return;
            }

            MeshBones.SelectedItem.ClearMapping();
            MappingUpdated();
        }

        public virtual void AutoMapSelfAndChildrenByName()
        {
            if (MeshBones.SelectedItem == null)
            {
                ShowError("KitbasherTool.BoneMapping.NoBoneSelected");
                return;
            }

            BoneMappingHelper.AutomapDirectBoneLinksBasedOnNames(MeshBones.SelectedItem, ParentModelBones.PossibleValues);
            MappingUpdated();
        }

        public virtual void AutoMapSelfAndChildrenByHierarchy()
        {
            if (MeshBones.SelectedItem == null)
            {
                ShowError("KitbasherTool.BoneMapping.NoMeshBoneSelected");
                return;
            }
            if (ParentModelBones.SelectedItem == null)
            {
                ShowError("KitbasherTool.BoneMapping.NoParentModelBoneSelected");
                return;
            }

            BoneMappingHelper.AutomapDirectBoneLinksBasedOnHierarchy(MeshBones.SelectedItem, ParentModelBones.SelectedItem);
            MappingUpdated();
        }

        public virtual void ClearBindingSelf()
        {
            if (MeshBones.SelectedItem == null)
            {
                ShowError("KitbasherTool.BoneMapping.NoMeshBoneSelected");
                return;
            }

            MeshBones.SelectedItem.ClearMapping(false);
            MappingUpdated();
        }

        public virtual void CopyMappingToAllChildren()
        {
            if (MeshBones.SelectedItem == null)
            {
                ShowError("KitbasherTool.BoneMapping.NoMeshBoneSelected");
                return;
            }

            MeshBones.SelectedItem.ApplySelfToChildren();
            MappingUpdated();
        }

        private void OnParentBoneSelected(AnimatedBone bone)
        {
            if (bone == null)
                return;

            MeshBones.SelectedItem.MappedBoneIndex.Value = bone.BoneIndex.Value;
            MeshBones.SelectedItem.MappedBoneName.Value = bone.Name.Value;

            if (_configuration.SkeletonBoneHighlighter != null)
                _configuration.SkeletonBoneHighlighter.SelectParentSkeletonBone(bone.BoneIndex.Value);
            MappingUpdated();
        }

        private void OnBoneSelected(AnimatedBone bone)
        {
            if (_configuration.SkeletonBoneHighlighter != null)
            {
                if (bone == null)
                    _configuration.SkeletonBoneHighlighter.SelectMeshSkeletonBone(-1);
                else
                {
                    _configuration.SkeletonBoneHighlighter.SelectMeshSkeletonBone(bone.BoneIndex.Value);
                    if (bone.MappedBoneIndex.Value != -1)
                        _configuration.SkeletonBoneHighlighter.SelectParentSkeletonBone(bone.MappedBoneIndex.Value);
                }
            }
        }

        void ShowError(string key) =>
            _standardDialogs.ShowDialogBox(_localizationManager.Get(key), _localizationManager.Get("KitbasherTool.BoneMapping.ErrorTitle"));

        protected virtual void MappingUpdated()
        { }

        public bool OnOkButton()
        {
            var res = Validate(out var errorText);
            if (res == false)
            {
                var message = string.Format(_localizationManager.Get("KitbasherTool.BoneMapping.ConfirmWithValidationError"), errorText);
                var title = _localizationManager.Get("KitbasherTool.BoneMapping.ErrorTitle");
                if (_standardDialogs.ShowYesNoBox(message, title) != ShowMessageBoxResult.OK)
                    return false;
            }

            ApplyChanges();
            //_parentWindow.CloseWindow();
            return true;
        }

        public void OnCancelButton()
        {
           // _parentWindow.CloseWindow();
        }

        protected virtual void ApplyChanges()
        {
        }

        public virtual bool Validate(out string errorText)
        {
            errorText = "";
            return true;
        }
    }
}
