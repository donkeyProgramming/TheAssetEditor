using AnimationEditor.MountAnimationCreator.Services;
using AnimationEditor.MountAnimationCreator.ViewModels;
using Editors.RiderAnimationEditor;
using Editors.RiderAnimationEditor.Services;
using Editors.Shared.Core.Common;
using Editors.Shared.Core.Common.AnimationPlayer;
using Editors.Shared.Core.Common.BaseControl;
using Editors.Shared.Core.Common.ReferenceModel;
using GameWorld.Core.Animation;
using GameWorld.Core.Commands.Bone.Clipboard;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Microsoft.Xna.Framework;
using Newtonsoft.Json;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.Common;
using Clipboard = System.Windows.Clipboard;

namespace AnimationEditor.MountAnimationCreator
{
    public static class MountToolIds
    {
        public static string Rider => "Rider";
        public static string Mount => "Mount";
        public static string Generated => "Generated";
    }

    /// <summary>
    /// The Rider Animation Editor, for mounted rider animation sets. Synchronized Mount Change tab: refits a synchronized
    /// rider set made for one mount onto another by gluing a rider bone to a vertex of the new mount. Attached Mount
    /// Change tab: moves an attached rider set onto another mount. Synchronized ↔ Attached tab: converts between the two.
    /// </summary>
    public class MountAnimationCreatorViewModel : EditorHostBase, ISaveEditor, ICopyPasteEditor, IDisposable
    {
        public override Type EditorViewModelType => typeof(EditorView);
        private readonly IFileSaveService _fileSaveService;
        private readonly IStandardDialogs _standardDialogs;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly AnimationPlayerViewModel _animationPlayerViewModel;
        private readonly IPackFileService _pfs;
        private readonly SelectionManager _selectionManager;
        private readonly ISkeletonAnimationLookUpHelper _skeletonAnimationLookUpHelper;
        private readonly IEventHub _eventHub;
        private readonly IEditorManager _editorManager;
        private readonly LocalizationManager _loc;

        SceneObject _mount;
        SceneObject _rider;
        SceneObject _newAnimation;
        internal SceneObject Preview => _newAnimation;

        List<int> _mountVertexes = new();
        Rmv2MeshNode _mountVertexOwner;

        public AnimationSettingsViewModel AnimationSettings { get; set; } = new AnimationSettingsViewModel();
        public AnimationOutputSettings Output { get; } = new();
        public RiderAndMountSets Sets { get; private set; }
        public AttachPointViewModel AttachPoint { get; private set; }
        public AttachedMountChangeViewModel AttachedMountChange { get; private set; }
        public AttachedRiderConversionViewModel AttachedRiders { get; set; }

        public FilterCollection<SkeletonBoneNode> SelectedRiderBone { get; set; }

        public NotifyAttr<bool> CanPreview { get; set; } = new NotifyAttr<bool>(false);
        public NotifyAttr<bool> CanBatchProcess { get; set; } = new NotifyAttr<bool>(false);
        public NotifyAttr<string> PreviewStatus { get; } = new("");
        public NotifyAttr<string> BatchStatus { get; } = new("");

        bool _hasUnsavedChanges;
        /// <summary>The preview shows an animation that hasn't been saved with the current output settings.</summary>
        public bool HasUnsavedChanges { get => _hasUnsavedChanges; private set => SetProperty(ref _hasUnsavedChanges, value); }

        public bool CanCopy => _newAnimation.AnimationClip != null;
        public bool CanPaste => false;

        // Tests swap this, so that they leave the user's clipboard alone
        internal Action<string> WriteClipboard { get; set; } = Clipboard.SetText;

        public NotifyAttr<bool> DisplayGeneratedSkeleton { get; set; }
        public NotifyAttr<bool> DisplayGeneratedMesh { get; set; }

        public NotifyAttr<string> SelectedVertexesText { get; set; } = new NotifyAttr<string>("");

        public NotifyAttr<int> SelectedModeTab { get; }
        public static int SynchronizedMountChangeTab => 0;
        public static int AttachedMountChangeTab => 1;
        public static int AttachConversionTab => 2;

        public MountAnimationCreatorViewModel(IEditorHostParameters editorHostParameters,
            IPackFileService pfs,
            ISkeletonAnimationLookUpHelper skeletonAnimationLookUpHelper,
            SelectionManager selectionManager,
            AnimationPlayerViewModel animationPlayerViewModel,
            IFileSaveService fileSaveService,
            IStandardDialogs standardDialogs,
            IPackFileDialogs packFileDialogs,
            IEventHub eventHub,
            IEditorManager editorManager,
            LocalizationManager localizationManager) : base(editorHostParameters)
        {
            _standardDialogs = standardDialogs;
            _packFileDialogs = packFileDialogs;
            DisplayName = "Rider Animation Editor";
            _animationPlayerViewModel = animationPlayerViewModel;
            _fileSaveService = fileSaveService;
            _pfs = pfs;
            _skeletonAnimationLookUpHelper = skeletonAnimationLookUpHelper;
            _selectionManager = selectionManager;
            _eventHub = eventHub;
            _editorManager = editorManager;
            _loc = localizationManager;

            DisplayGeneratedSkeleton = new NotifyAttr<bool>(true, (value) => _newAnimation.ShowSkeleton.Value = value);
            DisplayGeneratedMesh = new NotifyAttr<bool>(true, (value) => { if (_newAnimation.MainNode != null) _newAnimation.ShowMesh.Value = value; });
            SelectedModeTab = new NotifyAttr<int>(SynchronizedMountChangeTab, OnModeTabChanged);
            SelectedVertexesText.Value = _loc.Get("MountAnimationCreator.RiderAttachment.NoVertex");

            SelectedRiderBone = new FilterCollection<SkeletonBoneNode>(null, (x) => UpdateCanSaveAndPreviewStates());

            AnimationSettings.SettingsChanged += () => TryReGenerateAnimation(null);

            Initialize();

            _eventHub.Register<PackFileContainerFilesAddedEvent>(this, x => OnPackFilesChanged(x.AddedFiles));
            _eventHub.Register<PackFileContainerFilesUpdatedEvent>(this, x => OnPackFilesChanged(x.ChangedFiles));
            // Any set may have come, changed or gone
            _eventHub.Register<PackFileContainerReloadedEvent>(this, _ => Sets.Reload());
            _eventHub.Register<PackFileContainerFilesRemovedEvent>(this, x =>
            {
                if (x.Reason != FileRemovalReason.Moved)
                    OnPackFilesChanged(x.RemovedFiles);
            });
            _eventHub.Register<PackFileContainerFolderRemovedEvent>(this, x => OnPackFilesChanged(x.RemovedFiles));
        }

        public void SetDebugInputParameters(AnimationToolInput rider, AnimationToolInput mount)
        {
            if (rider?.Mesh != null)
                _sceneObjectEditor.SetMesh(_rider, rider.Mesh);
            if (mount?.Mesh != null)
                _sceneObjectEditor.SetMesh(_mount, mount.Mesh);
        }

        void Initialize()
        {
            var riderItem = _sceneObjectViewModelBuilder.CreateAsset(MountToolIds.Rider, true, "Rider", Color.Black, null);
            var mountItem = _sceneObjectViewModelBuilder.CreateAsset(MountToolIds.Mount, true, "Mount", Color.Black, null);
            mountItem.Data.IsSelectable = true;

            var propAsset = _sceneObjectEditor.CreateAsset(MountToolIds.Generated, "Preview", Color.Red);
            _animationPlayerViewModel.RegisterAsset(propAsset);

            Sets = new RiderAndMountSets(riderItem.FragAndSlotSelection, mountItem.FragAndSlotSelection, UpdateCanSaveAndPreviewStates);

            Create(riderItem.Data, mountItem.Data, propAsset);
            SceneObjects.Add(riderItem);
            SceneObjects.Add(mountItem);
        }

        internal void Create(SceneObject rider, SceneObject mount, SceneObject newAnimation)
        {
            _newAnimation = newAnimation;
            _mount = mount;
            _rider = rider;

            _mount.SkeletonChanged += MountSkeletonChanged;
            _mount.AnimationChanged += TryReGenerateAnimation;
            _rider.SkeletonChanged += RiderSkeletonChanges;
            _rider.AnimationChanged += TryReGenerateAnimation;

            _newAnimation.AnimationChanged += OnPreviewChanged;
            Output.Changed += OnOutputChanged;

            AttachPoint = new AttachPointViewModel(_standardDialogs, _packFileDialogs, _pfs, _loc);
            AttachedMountChange = new AttachedMountChangeViewModel(rider, mount, newAnimation, _sceneObjectEditor, _standardDialogs, _pfs, _fileSaveService, _skeletonAnimationLookUpHelper, Output, Sets, AttachPoint, _loc);
            AttachedRiders = new AttachedRiderConversionViewModel(rider, mount, newAnimation, _sceneObjectEditor, _standardDialogs, _pfs, _fileSaveService, _skeletonAnimationLookUpHelper, Output, Sets, AttachPoint, _loc);
            AttachedMountChange.PreviewSaved += OnPreviewSaved;
            AttachedRiders.PreviewSaved += OnPreviewSaved;

            MountSkeletonChanged(_mount.Skeleton);
            RiderSkeletonChanges(_rider.Skeleton);
        }

        void OnPreviewChanged(AnimationClip clip) => HasUnsavedChanges = clip != null;

        // The same animation can be saved again under another name or version
        void OnOutputChanged() => HasUnsavedChanges = _newAnimation.AnimationClip != null;

        void OnPreviewSaved() => HasUnsavedChanges = false;

        // The tabs share the preview rider, each filling it with its own result
        void OnModeTabChanged(int tab)
        {
            AttachedMountChange.IsActive = tab == AttachedMountChangeTab;
            AttachedRiders.IsActive = tab == AttachConversionTab;
            _newAnimation.Offset = Matrix.Identity;
            if (tab == AttachConversionTab)
                AttachedRiders.ClearPreview();
            else
                TryReGenerateAnimation(null);
        }

        private void TryReGenerateAnimation(AnimationClip newValue = null)
        {
            UpdateCanSaveAndPreviewStates();
            if (SelectedModeTab.Value == AttachConversionTab)
            {
                AttachedRiders.OnSourceChanged();
                return;
            }
            if (SelectedModeTab.Value == AttachedMountChangeTab)
            {
                AttachedMountChange.OnSourceChanged();
                return;
            }

            if (CanPreview.Value)
                CreateMountAnimationAction();
            else if (_newAnimation != null)
                _sceneObjectEditor.SetAnimation(_newAnimation, null);
        }

        private void MountSkeletonChanged(GameSkeleton newValue)
        {
            UpdateCanSaveAndPreviewStates();
        }

        private void RiderSkeletonChanges(GameSkeleton newValue)
        {
            if (newValue == null)
                SelectedRiderBone.UpdatePossibleValues(null);
            else
                SelectedRiderBone.UpdatePossibleValues(SkeletonBoneNodeHelper.CreateFlatSkeletonList(newValue));

            // Try setting using root bone
            SelectedRiderBone.SelectedItem = SelectedRiderBone.PossibleValues.FirstOrDefault(x => string.Equals("root", x.BoneName, StringComparison.OrdinalIgnoreCase));
            AnimationSettings.IsRootNodeAnimation = SelectedRiderBone.SelectedItem != null;

            // Try setting using hip bone
            if (AnimationSettings.IsRootNodeAnimation == false)
                SelectedRiderBone.SelectedItem = SelectedRiderBone.PossibleValues.FirstOrDefault(x => string.Equals("bn_hips", x.BoneName, StringComparison.OrdinalIgnoreCase));

            UpdateCanSaveAndPreviewStates();
        }

        // New or changed animation sets show up in the set lists
        void OnPackFilesChanged(List<PackFile> files)
        {
            if (files.Any(IsAnimPack))
                Sets.Reload();
        }

        static bool IsAnimPack(PackFile file) => file.Name.EndsWith(".animpack", StringComparison.OrdinalIgnoreCase);

        void UpdateCanSaveAndPreviewStates()
        {
            var missing = new List<string>();
            if (_rider?.AnimationClip == null || _rider.Skeleton == null) missing.Add(_loc.Get("MountAnimationCreator.Needs.RiderAnimation"));
            if (_mount?.AnimationClip == null || _mount.Skeleton == null) missing.Add(_loc.Get("MountAnimationCreator.Needs.MountAnimation"));
            if (SelectedRiderBone.SelectedItem == null) missing.Add(_loc.Get("MountAnimationCreator.Needs.RiderBone"));
            if (_mountVertexes.Count == 0) missing.Add(_loc.Get("MountAnimationCreator.Needs.MountVertex"));
            CanPreview.Value = missing.Count == 0;
            PreviewStatus.Value = Needs(missing);

            var batchMissing = new List<string>();
            if (Sets?.RiderSet == null) batchMissing.Add(_loc.Get("MountAnimationCreator.Needs.RiderSet"));
            if (Sets?.MountSet == null) batchMissing.Add(_loc.Get("MountAnimationCreator.Needs.MountSet"));
            if (SelectedRiderBone.SelectedItem == null) batchMissing.Add(_loc.Get("MountAnimationCreator.Needs.RiderBone"));
            if (_mountVertexes.Count == 0) batchMissing.Add(_loc.Get("MountAnimationCreator.Needs.MountVertex"));
            CanBatchProcess.Value = batchMissing.Count == 0;
            BatchStatus.Value = Needs(batchMissing);

            AttachedRiders?.UpdateStates();
            AttachedMountChange?.UpdateStates();
        }

        string Needs(List<string> missing) => missing.Count == 0 ? "" : _loc.Get("MountAnimationCreator.Needs") + " " + string.Join(", ", missing);

        public void SetMountVertex()
        {
            var state = _selectionManager.GetState<VertexSelectionState>();
            if (state == null || state.CurrentSelection().Count == 0)
            {
                SelectedVertexesText.Value = _loc.Get("MountAnimationCreator.RiderAttachment.NoVertex");
                _mountVertexes.Clear();
                _mountVertexOwner = null;
                _standardDialogs.ShowDialogBox(_loc.Get("MountAnimationCreator.RiderAttachment.NoVertexSelected"), _loc.Get("MountAnimationCreator.RiderAttachment.MountVertex"));
            }
            else
            {
                SelectedVertexesText.Value = string.Format(_loc.Get("MountAnimationCreator.RiderAttachment.VertexesSelected"), state.CurrentSelection().Count);
                _mountVertexOwner = state.RenderObject as Rmv2MeshNode;
                _mountVertexes = new List<int>(state.CurrentSelection());
            }

            UpdateCanSaveAndPreviewStates();
            TryReGenerateAnimation(null);
        }

        public void CreateMountAnimationAction()
        {
            var newRiderAnim = CreateAnimationGenerator().GenerateMountAnimation(_mount.AnimationClip, _rider.AnimationClip);

            _sceneObjectEditor.CopyMeshFromOther(_newAnimation, _rider);
            _sceneObjectEditor.SetAnimationClip(_newAnimation, newRiderAnim, "Generated animation");
            _newAnimation.ShowSkeleton.Value = DisplayGeneratedSkeleton.Value;
            _newAnimation.ShowMesh.Value = DisplayGeneratedMesh.Value;
            UpdateCanSaveAndPreviewStates();
        }

        MountAnimationGeneratorService CreateAnimationGenerator()
        {
            return new MountAnimationGeneratorService(AnimationSettings, _mountVertexOwner, _mountVertexes.First(), SelectedRiderBone.SelectedItem.BoneIndex, _rider, _mount);
        }

        /// <summary>Starts over with an empty editor, in the same tab position.</summary>
        public void ResetEditor()
        {
            var answer = _standardDialogs.ShowYesNoBox(_loc.Get("MountAnimationCreator.Reset.Confirm"), _loc.Get("MountAnimationCreator.Buttons.Reset"));
            if (answer != ShowMessageBoxResult.OK)
                return;

            var fresh = _editorManager.Create(RiderAnimationEditorPlugin.MountToolEditor);
            _editorManager.Drop(fresh, this, true);
            HasUnsavedChanges = false;   // already asked
            _editorManager.CloseEditor(this);
            _editorManager.SetEditorAsCurrent(fresh);
        }

        /// <summary>Saves the animation made by the selected tab.</summary>
        public bool Save()
        {
            if (SelectedModeTab.Value == AttachedMountChangeTab)
                return AttachedMountChange.SaveSlot();
            if (SelectedModeTab.Value == AttachConversionTab)
                return AttachedRiders.SaveConvertedAnimation();
            return SaveSlot();
        }

        bool SaveSlot()
        {
            if (!CanPreview.Value || !Output.HasActiveContainer(_pfs, _standardDialogs, _loc))
                return false;

            var newAnimation = CreateAnimationGenerator().GenerateMountAnimation(_mount.AnimationClip, _rider.AnimationClip);
            Output.Save(_pfs, _fileSaveService, _skeletonAnimationLookUpHelper, newAnimation, _rider.Skeleton, _rider.AnimationName.Value);
            OnPreviewSaved();
            return true;
        }

        public void BatchProcessUsingFragmentsAction()
        {
            if (!CanBatchProcess.Value || !Output.HasActiveContainer(_pfs, _standardDialogs, _loc))
                return;

            var mountSet = Sets.MountSet;
            var riderSet = Sets.RiderSet;
            var name = _standardDialogs.ShowTextInputDialog(_loc.Get("MountAnimationCreator.Batch.NameTitle"), Output.SavePrefix.Value + riderSet.Name);
            if (name == null || !name.Result || string.IsNullOrWhiteSpace(name.Text))
                return;

            var generator = CreateAnimationGenerator();
            var service = new RiderSetBatchService(_pfs, _fileSaveService, _skeletonAnimationLookUpHelper, Output);
            var log = service.Process(riderSet, mountSet, name.Text.Trim(), slot =>
                MountAnimationGeneratorService.IsCopyOnlyAnimation(slot.RiderSlot)
                    ? RiderSlotResult.Keep("plays the same on any mount")
                    : new RiderSlotResult(generator.GenerateMountAnimation(slot.Mount, slot.Rider), ""));
            if (service.HasMade(_rider.AnimationName.Value, _mount.AnimationName.Value))
                OnPreviewSaved();
            _standardDialogs.ShowErrorViewDialog(_loc.Get("MountAnimationCreator.Batch.ResultTitle"), log, false);
        }

        /// <summary>Copies every frame of the preview to the clipboard, in the Keyframe Editor's format.</summary>
        public void Copy()
        {
            if (!CanCopy)
                return;

            _newAnimation.Player.Pause();
            var endFrame = _newAnimation.AnimationClip.DynamicFrames.Count;
            var jsonText = JsonConvert.SerializeObject(AnimationClipboardCreator.CreateFrameClipboard(_newAnimation.Skeleton, _newAnimation.AnimationClip, 0, endFrame));
            WriteClipboard(jsonText);
        }

        public void Paste() { }

        public void Dispose()
        {
            _eventHub.UnRegister(this);

            if (_newAnimation != null)
                _newAnimation.AnimationChanged -= OnPreviewChanged;

            if (_mount != null)
            {
                _mount.SkeletonChanged -= MountSkeletonChanged;
                _mount.AnimationChanged -= TryReGenerateAnimation;
            }

            if (_rider != null)
            {
                _rider.SkeletonChanged -= RiderSkeletonChanges;
                _rider.AnimationChanged -= TryReGenerateAnimation;
            }
        }
    }
}
