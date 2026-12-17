using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using GameWorld.Core.Animation;
using GameWorld.Core.Services;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.AnimationPack;
using Shared.Ui.Common;

namespace Editors.Shared.Core.Common.ReferenceModel
{
    public partial class BinAnimationViewModel : ObservableObject
    {
        private readonly SceneObject _sceneObject;
        private readonly SceneObjectEditor _sceneObjectEditor;
        private readonly IPackFileService _pfs;
        private readonly ISkeletonAnimationLookUpHelper _skeletonAnimationLookUpHelper;
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        [ObservableProperty] FilterCollection<IAnimationBinGenericFormat> _fragmentList;
        [ObservableProperty] FilterCollection<AnimationBinEntryGenericFormat> _fragmentSlotList;
        [ObservableProperty] string? _metaDataName;
        [ObservableProperty] string? _metaDataPersistName;
        [ObservableProperty] string? _animationFileName;

        bool _isSettingAnimationFile;
        // Selections AE makes itself (skeleton change, reload) don't ask the scene object first
        bool _isReselecting;

        public BinAnimationViewModel(SceneObjectEditor sceneObjectEditor, IPackFileService pfs, ISkeletonAnimationLookUpHelper skeletonAnimationLookUpHelper, SceneObject sceneObject, IUiCommandFactory uiCommandFactory, IStandardDialogs standardDialogs, LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _sceneObjectEditor = sceneObjectEditor;
            _pfs = pfs;
            _skeletonAnimationLookUpHelper = skeletonAnimationLookUpHelper;
            _sceneObject = sceneObject;
            _uiCommandFactory = uiCommandFactory;

            FragmentList = new FilterCollection<IAnimationBinGenericFormat>(null, (value) => OnFragmentSelected(value, FragmentSlotList, _sceneObject.SkeletonName.Value), CanSelectFragment)
            {
                // Each box's text is the filter: typing to search shouldn't unload the animation
                SearchFilter = (value, rx) => { return rx.Match(value.FullPath).Success; },
                KeepSelectionWhileFiltering = true,
                ItemText = x => x.FullPath,
            };
            FragmentSlotList = new FilterCollection<AnimationBinEntryGenericFormat>(null, OnAnimationSlotSelected, CanSelectSlot)
            {
                SearchFilter = (value, rx) => { return rx.Match(value.SlotName).Success; },
                KeepSelectionWhileFiltering = true,
                ItemText = x => x.SlotName,
            };

            OnSkeletonChange(_sceneObject.Skeleton);
            _sceneObject.SkeletonChanged += OnSkeletonChange;
        }

        public void PreviewSelectedSlot()
        {
            if (FragmentList.SelectedItem != null)
                _uiCommandFactory.Create<OpenEditorCommand>().ExecuteAsWindow(FragmentList.SelectedItem.PackFileReference.FileName, 800, 900);
        }


        // Re-setting the same item (UpdatePossibleValues does) isn't a new pick
        bool CanSelectFragment(IAnimationBinGenericFormat value) =>
            _isReselecting || ReferenceEquals(value, FragmentList.SelectedItem) || _sceneObject.CanReplaceAnimation();

        bool CanSelectSlot(AnimationBinEntryGenericFormat value)
        {
            if (_isReselecting || _isSettingAnimationFile || ReferenceEquals(value, FragmentSlotList.SelectedItem))
                return true;
            var (meta, persistMeta, _) = FindMetaFiles(value);
            return _sceneObject.CanReplaceAnimation(meta, persistMeta);
        }

        private void OnSkeletonChange(GameSkeleton newValue)
        {
            _isReselecting = true;
            FragmentList.SelectedItem = null;
            FragmentSlotList.SelectedItem = null;
            _isReselecting = false;

            if (newValue == null)
            {
                FragmentList.UpdatePossibleValues(null);
                FragmentSlotList.UpdatePossibleValues(null);
                return;
            }

            var skeletonName = Path.GetFileNameWithoutExtension(_sceneObject.SkeletonName.Value);
            var allPossibleFragments = LoadFragmentsForSkeleton(skeletonName);
            FragmentList.UpdatePossibleValues(allPossibleFragments);
        }

        /// <summary>Reloads the bin list, keeping the selected bin and <paramref name="slot"/> where they're still there.</summary>
        public void ReloadFragments(AnimationBinEntryGenericFormat? slot)
        {
            var selectedBin = FragmentList.SelectedItem?.FullPath;
            if (_sceneObject.Skeleton == null)
                return;

            _isReselecting = true;
            try
            {
                FragmentList.UpdatePossibleValues(LoadFragmentsForSkeleton(Path.GetFileNameWithoutExtension(_sceneObject.SkeletonName.Value)));
                if (selectedBin == null)
                    return;

                FragmentList.SelectedItem = FragmentList.PossibleValues.FirstOrDefault(x => x.FullPath == selectedBin);
                if (FragmentList.SelectedItem != null && slot != null)
                    FragmentSlotList.SelectedItem = FragmentSlotList.PossibleValues.FirstOrDefault(x => x.SlotName == slot.SlotName && x.AnimationFile == slot.AnimationFile);
            }
            finally
            {
                _isReselecting = false;
            }
        }

        List<IAnimationBinGenericFormat> LoadFragmentsForSkeleton(string skeletonName, bool onlyPacksThatCanBeSaved = false)
        {
            var outputFragments = new List<IAnimationBinGenericFormat>();
            var animPacks = PackFileServiceUtility.GetAllAnimPacks(_pfs);
            foreach (var animPack in animPacks)
            {
                if (onlyPacksThatCanBeSaved == true)
                {
                    if (_pfs.GetPackFileContainer(animPack).IsCaPackFile)
                        continue;
                }

                var animPackFile = AnimationPackSerializer.Load(animPack.DataSource.ReadDataAsChunk(), _pfs.GetFullPath(animPack));
                var fragments = animPackFile.GetGenericAnimationSets(skeletonName);
                foreach (var fragment in fragments)
                    outputFragments.Add(fragment);
            }
            return outputFragments;
        }

        void OnFragmentSelected(IAnimationBinGenericFormat value, FilterCollection<AnimationBinEntryGenericFormat> animationSlotsCollection, string skeletonName)
        {
            if (value == null)
            {
                animationSlotsCollection.UpdatePossibleValues(null);
                return;
            }

            var newSkeletonName = value.SkeletonName;
            var existingSkeletonName = Path.GetFileNameWithoutExtension(skeletonName);
            if (newSkeletonName != existingSkeletonName)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("AnimationSets.WrongSkeleton"), value.Name, newSkeletonName, existingSkeletonName), _localizationManager.Get("Dialog.ErrorTitle"));
                return;
            }

            // The slot box drops its slot when its list changes, which picking the bin already asked about
            var wasReselecting = _isReselecting;
            _isReselecting = true;
            animationSlotsCollection.UpdatePossibleValues(value.Entries);
            _isReselecting = wasReselecting;
        }

        // An animation picked from the packs, not a slot: clears the slot and its meta, keeps the fragment's persistent meta
        public void SetAnimationFile(PackFile file)
        {
            if (_sceneObject.CanReplaceAnimation(null, _sceneObject.PersistMetaData) == false)
                return;

            _isSettingAnimationFile = true;
            FragmentSlotList.SelectedItem = null;
            _isSettingAnimationFile = false;

            var fullPath = _pfs.GetFullPath(file);
            _sceneObjectEditor.SetAnimation(_sceneObject, file, fullPath);
            _sceneObjectEditor.SetMetaFile(_sceneObject, null, _sceneObject.PersistMetaData);

            MetaDataName = null;
            ShowAnimationFile(file);
        }

        public void ShowAnimationFile(PackFile file) => AnimationFileName = "[" + _pfs.GetPackFileContainer(file)?.Name + "] " + _pfs.GetFullPath(file);

        // A META picked from the packs, or none, in place of the one the slot names. The animation and slot stay.
        public void SetMetaFile(PackFile? file)
        {
            if (_sceneObject.CanReplaceAnimation(file, _sceneObject.PersistMetaData) == false)
                return;

            _sceneObjectEditor.SetMetaFile(_sceneObject, file, _sceneObject.PersistMetaData);
            MetaDataName = file == null ? null : _pfs.GetFullPath(file);
        }

        // A persistent META picked from the packs, or none, in place of the bin's
        public void SetPersistMetaFile(PackFile? file)
        {
            if (_sceneObject.CanReplaceAnimation(_sceneObject.MetaData, file) == false)
                return;

            _sceneObjectEditor.SetMetaFile(_sceneObject, _sceneObject.MetaData, file);
            MetaDataPersistName = file == null ? null : _pfs.GetFullPath(file);
        }

        void OnAnimationSlotSelected(AnimationBinEntryGenericFormat value)
        {
            if (_isSettingAnimationFile)
                return;

            AnimationReference? animationReference = null;
            if (string.IsNullOrWhiteSpace(value?.AnimationFile) == false)
            {
                // Some vanilla bin entries name animations that don't exist; they load as none
                var file = _pfs.FindFile(value.AnimationFile);
                if (file != null)
                    animationReference = _skeletonAnimationLookUpHelper.FindAnimationRefFromPackFile(file);
            }

            var (meta, persistMeta, persistFullpath) = FindMetaFiles(value);

            _sceneObjectEditor.SetAnimation(_sceneObject, animationReference?.AnimationFile);
            _sceneObjectEditor.SetMetaFile(_sceneObject, meta, persistMeta);

            MetaDataName = value?.MetaFile;
            MetaDataPersistName = persistFullpath;
            if (animationReference != null)
                AnimationFileName = "[" + animationReference?.Container.Name + "] " + animationReference?.AnimationFile;
            else
                AnimationFileName = null;
        }

        // The META a slot names and the persistent one of its bin, with the path the bin gives for the latter
        (PackFile? Meta, PackFile? PersistMeta, string? PersistPath) FindMetaFiles(AnimationBinEntryGenericFormat? slot)
        {
            PackFile? meta = null;
            PackFile? persistMeta = null;
            string? persistFullpath = null;

            if (string.IsNullOrWhiteSpace(slot?.MetaFile) == false)
                meta = _pfs.FindFile(slot.MetaFile);

            var persist = FragmentSlotList.PossibleValues.FirstOrDefault(x => x.SlotName == "PERSISTENT_METADATA_ALIVE");
            if (persist != null && string.IsNullOrWhiteSpace(persist.MetaFile) == false)
            {
                persistMeta = _pfs.FindFile(persist.MetaFile);
                persistFullpath = persist.MetaFile;
            }

            if (persistMeta == null)
            {
                var persistFlying = FragmentSlotList.PossibleValues.FirstOrDefault(x => x.SlotName == "PERSISTENT_METADATA_FLYING");
                if (persistFlying != null && string.IsNullOrWhiteSpace(persistFlying.MetaFile) == false)
                { 
                    persistMeta = _pfs.FindFile(persistFlying.MetaFile);
                    persistFullpath = persistFlying.MetaFile;
                }
            }

            return (meta, persistMeta, persistFullpath);
        }
    }
}
