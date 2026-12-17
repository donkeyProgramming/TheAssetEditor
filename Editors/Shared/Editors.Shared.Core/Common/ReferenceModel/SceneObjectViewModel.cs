using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using GameWorld.Core.Animation;
using GameWorld.Core.Services;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Editors.Shared.Core.Common.ReferenceModel
{
    public partial class SceneObjectViewModel : ObservableObject, IDisposable
    {
        private readonly IPackFileService _pfs;
        private readonly IStandardDialogs _uiProvider;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly SceneObjectEditor _sceneObjectBuilder;
        private readonly ISkeletonAnimationLookUpHelper _skeletonAnimationLookUpHelper;
        private bool _disposed;

        [ObservableProperty] string _headerName;
        [ObservableProperty] string _subHeaderName;
        [ObservableProperty] SceneObject _data;
        [ObservableProperty] bool _isVisible = true;
        [ObservableProperty] bool _isControlVisible = true;

        [ObservableProperty] bool _isEnabled = true;
        [ObservableProperty] bool _isExpanded = true;
        // Only editors that use META files (SuperView) offer picking them
        [ObservableProperty] bool _canPickMetaFiles;

        public SkeletonPreviewViewModel SkeletonInformation { get; set; }
        public BinAnimationViewModel FragAndSlotSelection { get; set; }

        public SceneObjectViewModel(
            IUiCommandFactory uiCommandFactory,
            IPackFileService packFileService,
            IStandardDialogs uiProvider,
            IPackFileDialogs packFileDialogs,
            SceneObject data,
            string headerName,
            SceneObjectEditor sceneObjectBuilder,
            ISkeletonAnimationLookUpHelper skeletonAnimationLookUpHelper,
            LocalizationManager localizationManager)
        {
            _pfs = packFileService;
            _uiProvider = uiProvider;
            _packFileDialogs = packFileDialogs;
            _sceneObjectBuilder = sceneObjectBuilder;
            _skeletonAnimationLookUpHelper = skeletonAnimationLookUpHelper;
            Data = data;
            HeaderName = headerName;

            SkeletonInformation = new SkeletonPreviewViewModel(Data);
            FragAndSlotSelection = new BinAnimationViewModel(sceneObjectBuilder, _pfs, skeletonAnimationLookUpHelper, Data, uiCommandFactory, uiProvider, localizationManager);

            Data.AnimationChanged += OnDataAnimationChanged;
            Data.SkeletonChanged += OnDataSkeletonChanged;
        }

        private void OnDataAnimationChanged(AnimationClip x) => OnSceneObjectChanged();
        private void OnDataSkeletonChanged(GameSkeleton x) => OnSceneObjectChanged();

        partial void OnIsVisibleChanged(bool value)
        {
            Data.ShowMesh.Value = value;
            Data.ShowSkeleton.Value = value;
        }

        public void ViewFragment() => FragAndSlotSelection.PreviewSelectedSlot();

        private void OnSceneObjectChanged()
        {
            SubHeaderName = "";

            if (Data.Skeleton != null)
                SubHeaderName = Data.Skeleton.SkeletonName;

            if (Data.AnimationClip != null)
                SubHeaderName += " - " + Data.AnimationName.Value;
        }

        public void BrowseMesh()
        {
            var result = _packFileDialogs.DisplayBrowseDialog([".variantmeshdefinition", ".wsmodel", ".rigid_model_v2"]);
            if (result.Result == true && result.File != null)
            {
                var file = result.File;
                _sceneObjectBuilder.SetMesh(Data, file, askBeforeDroppingAnimation: true);
            }
        }

        public void BrowseAnimation()
        {
            if (Data.Skeleton == null)
            {
                _uiProvider.ShowDialogBox("Load a mesh first. The animation list only shows animations for its skeleton.", "No skeleton");
                return;
            }

            var skeletonName = Path.GetFileNameWithoutExtension(Data.SkeletonName.Value);
            var animationsForSkeleton = _skeletonAnimationLookUpHelper.GetAnimationsForSkeleton(skeletonName)
                .Select(x => x.AnimationFile)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var result = _packFileDialogs.DisplayBrowseDialog([".anim"], animationsForSkeleton.Contains);
            if (result.Result == true && result.File != null)
                FragAndSlotSelection.SetAnimationFile(result.File);
        }

        /// <summary>The loaded animation was saved to this file, which may not be the one it came from.</summary>
        public void OnAnimationSaved(PackFile file)
        {
            Data.AnimationFile = file;
            Data.AnimationName.Value = _pfs.GetFullPath(file);
            FragAndSlotSelection.ShowAnimationFile(file);
            OnSceneObjectChanged();
        }

        public void BrowseMetaFile()
        {
            var result = _packFileDialogs.DisplayBrowseDialog([".anm.meta"]);
            if (result.Result == true && result.File != null)
                FragAndSlotSelection.SetMetaFile(result.File);
        }

        public void ClearMetaFile() => FragAndSlotSelection.SetMetaFile(null);

        public void BrowsePersistMetaFile()
        {
            var result = _packFileDialogs.DisplayBrowseDialog([".anm.meta"]);
            if (result.Result == true && result.File != null)
                FragAndSlotSelection.SetPersistMetaFile(result.File);
        }

        public void ClearPersistMetaFile() => FragAndSlotSelection.SetPersistMetaFile(null);

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            Data.AnimationChanged -= OnDataAnimationChanged;
            Data.SkeletonChanged -= OnDataSkeletonChanged;
        }
    }
}
