using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Editors.Shared.Core.Common;
using Editors.Shared.Core.Common.BaseControl;
using Editors.Shared.Core.Common.ReferenceModel;
using GameWorld.Core.Animation;
using Microsoft.Xna.Framework;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Shared.GameFormats.Animation;
using Shared.Ui.BaseDialogs.MathViews;

namespace Editor.VisualSkeletonEditor.SkeletonEditor
{
    public partial class SkeletonEditorViewModel : EditorHostBase, IFileEditor, ISaveableEditor, IBoneGizmoTarget
    {
        SceneObject _techSkeletonNode;

        private readonly IPackFileService _packFileService;
        private readonly CopyPasteManager _copyPasteManager;
        private readonly IStandardDialogs _packFileUiProvider;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly IFileSaveService _packFileSaveService;
        private readonly BoneGizmoComponent _gizmo;
        private readonly UnsavedChangesGuard _unsavedChanges;

        [ObservableProperty] string _skeletonName = "";
        [ObservableProperty] string _refMeshName = "";
        [ObservableProperty] string _sourceSkeletonName = "";
        [ObservableProperty] bool _showBonesAsWorldTransform  = true;
        [ObservableProperty] ObservableCollection<SkeletonBoneNode> _bones = new();
        [ObservableProperty] SkeletonBoneNode? _selectedBone = null;
        [ObservableProperty] bool _isTechSkeleton = false;
        [ObservableProperty] float _boneVisualScale = 1.5f;
        [ObservableProperty] float _boneScale = 1;
        [ObservableProperty] Vector3ViewModel _selectedBoneRotationOffset;
        [ObservableProperty] Vector3ViewModel _selectedBoneTranslationOffset;
        [ObservableProperty] string _selectedBoneName;
        [ObservableProperty] bool _showSkeleton = true;
        [ObservableProperty] bool _showRefMesh = true;
        [ObservableProperty] bool _showSelectedBoneAxes = true;

        // Moving and turning the selected bone in the 3D view
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsSelectTool), nameof(IsMoveTool), nameof(IsRotateTool))]
        BoneEditTool _editTool = BoneEditTool.Select;
        public bool IsSelectTool { get => EditTool == BoneEditTool.Select; set { if (value) EditTool = BoneEditTool.Select; } }
        public bool IsMoveTool { get => EditTool == BoneEditTool.Move; set { if (value) EditTool = BoneEditTool.Move; } }
        public bool IsRotateTool { get => EditTool == BoneEditTool.Rotate; set { if (value) EditTool = BoneEditTool.Rotate; } }

        // Follows the undo history: set by every edit of the skeleton and cleared by loading or saving it (or undoing back
        // to that point), so the tab, closing it, and a reload after another program changed the file know whether there
        // are edits that would be lost
        [ObservableProperty] bool _hasUnsavedChanges;

        // The source skeleton name and the bones as bytes before and after each edit; the selection is the bone index
        readonly SnapshotEditHistory<int> _history;
        private readonly LocalizationManager _localizationManager;
        bool _applyingSnapshot;
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;
        public override System.Windows.Input.ICommand UndoCommand { get; }
        public override System.Windows.Input.ICommand RedoCommand { get; }

        public override Type EditorViewModelType => typeof(EditorView);

        public SkeletonEditorViewModel(
            IPackFileService pfs,
            CopyPasteManager copyPasteManager,
            IEditorHostParameters editorHostParameters,
            IStandardDialogs packFileUiProvider,
            IPackFileDialogs packFileDialogs,
            IFileSaveService packFileSaveService,
            LocalizationManager localizationManager,
            BoneGizmoComponent gizmo,
            UnsavedChangesGuard unsavedChanges)
            : base(editorHostParameters)
        {
            _unsavedChanges = unsavedChanges;
            _gizmo = gizmo;
            _localizationManager = localizationManager;
            DisplayName = "Skeleton Editor";

            _packFileService = pfs;
            _copyPasteManager = copyPasteManager;
            _packFileUiProvider = packFileUiProvider;
            _packFileDialogs = packFileDialogs;
            _packFileSaveService = packFileSaveService;
            _selectedBoneRotationOffset = new Vector3ViewModel(0, 0, 0, x=> HandleTranslationChanged());
            _selectedBoneTranslationOffset = new Vector3ViewModel(0, 0, 0, x => HandleTranslationChanged());

            _history = new SnapshotEditHistory<int>(CaptureSnapshot, () => SelectedBone?.BoneIndex ?? -1, ApplySnapshot);
            _history.Changed += () =>
            {
                HasUnsavedChanges = _history.HasUnsavedChanges;
                OnPropertyChanged(nameof(CanUndo));
                OnPropertyChanged(nameof(CanRedo));
            };

            UndoCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(UndoAction);
            RedoCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(RedoAction);

            Initialize();
        }

        void Initialize()
        {
            var assetNode = _sceneObjectViewModelBuilder.CreateAsset("Skeleton", false, "SkeletonNode", Color.Black, null);
            assetNode.IsControlVisible = false;
            _techSkeletonNode = assetNode.Data;

            SceneObjects.Add(assetNode);
            _techSkeletonNode.SkeletonSceneNode.ShowSelectedBoneAxes = ShowSelectedBoneAxes;

            GameWorld!.AddComponent(_gizmo);
            _gizmo.Connect(this);
            UpdateGizmo();
        }

        public override void Close()
        {
            _gizmo.Disconnect();
            GameWorld?.RemoveComponent(_gizmo);
            _gizmo.Dispose();
            base.Close();
        }

        partial void OnShowBonesAsWorldTransformChanged(bool value) => RefreshBoneInformation(SelectedBone);
        partial void OnSelectedBoneChanged(SkeletonBoneNode? value)
        {
            // A drag belongs to the bone it started on
            _gizmo.InterruptDrag();
            RefreshBoneInformation(value);
            UpdateGizmo();
        }
        partial void OnEditToolChanged(BoneEditTool value) => UpdateGizmo();
        partial void OnShowSelectedBoneAxesChanged(bool value) => _techSkeletonNode.SkeletonSceneNode.ShowSelectedBoneAxes = value;
        partial void OnIsTechSkeletonChanged(bool value) => SetTechSkeletonTransform(value);
        partial void OnBoneVisualScaleChanged(float value) => _techSkeletonNode?.SelectedBoneScale(value);
        partial void OnBoneScaleChanged(float value)
        {
            BoneTransformHandler.Scale(SelectedBone, _techSkeletonNode.Skeleton, (float)BoneScale);
            if (SelectedBone != null)
                Edited();
        }
        partial void OnSelectedBoneNameChanged(string value) => UpdateSelectedBoneName(value);
        partial void OnShowSkeletonChanged(bool value) => _techSkeletonNode.ShowSkeleton.Value = value;
        partial void OnShowRefMeshChanged(bool value) => _techSkeletonNode.ShowMesh.Value = value;
        partial void OnSourceSkeletonNameChanged(string value) => Edited();


        public PackFile CurrentFile { get; private set; }

        // Loads the given file itself, not whatever a lookup of its path finds first, so a reload after another
        // program changed it shows that file
        public void LoadFile(PackFile file)
        {
            // Throws before anything changes if it can't be read, so a save can't write the open skeleton over it
            _ = new GameSkeleton(AnimationFile.Create(file), null);

            var skeletonPath = _packFileService.GetFullPath(file);
            CurrentFile = file;
            DisplayName = Path.GetFileName(skeletonPath);

            SelectedBone = null;
            SkeletonName = skeletonPath;
            _techSkeletonNode.SkeletonName.Value = ""; // SetSkeleton skips the path it has, and the file may be the open one again
            SceneObjectEditor.SetSkeleton(_techSkeletonNode, file);
            RefreshBoneList();
            IsTechSkeleton = skeletonPath.ToLower().Contains("tech");
            _applyingSnapshot = true;
            SourceSkeletonName = _techSkeletonNode.Skeleton.SkeletonName;
            _applyingSnapshot = false;
            _history.InitializeFromCurrent();
        }

        void RefreshBoneList(int boneToSelect = -1)
        {
            Bones.Clear();
            if (_techSkeletonNode?.Skeleton == null)
                return;

            var bones = SkeletonBoneNodeHelper.CreateBoneOverview(_techSkeletonNode.Skeleton);
            foreach (var bone in bones)
                Bones.Add(bone);

            if (boneToSelect >= 0)
                SelectedBone = FindBone(Bones, boneToSelect);
        }

        // Bones holds the tree's roots, so a bone index is looked up through the children
        static SkeletonBoneNode? FindBone(IEnumerable<SkeletonBoneNode> nodes, int boneIndex)
        {
            foreach (var node in nodes)
            {
                if (node.BoneIndex == boneIndex)
                    return node;
                var found = FindBone(node.Children, boneIndex);
                if (found != null)
                    return found;
            }
            return null;
        }

        void RefreshBoneInformation(SkeletonBoneNode selectedBone)
        {
            SelectedBoneRotationOffset.DisableCallbacks = true;
            SelectedBoneTranslationOffset.DisableCallbacks = true;

            if (selectedBone == null)
            {
                SelectedBoneName = "";
                _techSkeletonNode?.SelectedBoneIndex(-1);
                SelectedBoneRotationOffset.Clear();
                SelectedBoneTranslationOffset.Clear();
            }
            else
            {
                var boneIndex = selectedBone.BoneIndex;
                var position = _techSkeletonNode.Skeleton.Translation[boneIndex];
                var rotation = _techSkeletonNode.Skeleton.Rotation[boneIndex];
                if (ShowBonesAsWorldTransform)
                {
                    var worldMatrix = _techSkeletonNode.Skeleton.GetWorldTransform(boneIndex);
                    worldMatrix.Decompose(out _, out rotation, out position);
                }

                var eulerRotation = MathUtil.QuaternionToEulerDegree(rotation);

                SelectedBoneName = SelectedBone.BoneName;
                _techSkeletonNode.SelectedBoneIndex(boneIndex);
                SelectedBoneRotationOffset.Set(eulerRotation);
                SelectedBoneTranslationOffset.Set(position);
            }

            SelectedBoneRotationOffset.DisableCallbacks = false;
            SelectedBoneTranslationOffset.DisableCallbacks = false;
        }

        void UpdateSelectedBoneName(string newName)
        {
            if (SelectedBone == null)
                return;

            // Selecting a bone sets its own name here too
            if (_techSkeletonNode.Skeleton.BoneNames[SelectedBone.BoneIndex] == newName)
                return;

            SelectedBone.BoneName = newName;
            _techSkeletonNode.Skeleton.BoneNames[SelectedBone.BoneIndex] = newName;
            Edited();
        }

        private void SetTechSkeletonTransform(bool value)
        {
            if (value)
                _techSkeletonNode.Offset = Matrix.CreateScale(1, 1, -1);
            else
                _techSkeletonNode.Offset = Matrix.Identity;
        }

        private void HandleTranslationChanged()
        {
            BoneTransformHandler.Translate(SelectedBone,
                _techSkeletonNode.Skeleton, 
                SelectedBoneTranslationOffset.GetAsVector3(),
                SelectedBoneRotationOffset.GetAsVector3(),
                ShowBonesAsWorldTransform);
            if (SelectedBone != null)
                Edited();
        }

        void UpdateGizmo()
        {
            _gizmo.Tool = EditTool;
            _gizmo.IsEnabled = EditTool != BoneEditTool.Select && SelectedBone != null;
        }

        // --- IBoneGizmoTarget: the selected bone as the 3D view shows it

        public Vector3? SelectedBoneDisplayPosition =>
            SelectedBone == null || _techSkeletonNode?.Skeleton == null ? null : BoneTransformHandler.GetDisplayPosition(_techSkeletonNode.Skeleton, SelectedBone.BoneIndex, _techSkeletonNode.Offset);

        // Moving goes along the axes the bone's values are shown in, so one handle changes one of them; turning goes
        // around the bone's own axes, the ones its axis marker draws
        public Quaternion GetHandleOrientation(BoneEditTool tool)
        {
            if (SelectedBone == null || _techSkeletonNode?.Skeleton == null)
                return Quaternion.Identity;

            var frame = tool == BoneEditTool.Rotate ? BoneGizmoFrame.Bone : ShowBonesAsWorldTransform ? BoneGizmoFrame.World : BoneGizmoFrame.Parent;
            return BoneTransformHandler.GetDisplayFrame(_techSkeletonNode.Skeleton, SelectedBone.BoneIndex, _techSkeletonNode.Offset, frame);
        }

        public bool BeginBoneGesture()
        {
            if (SelectedBone == null || _techSkeletonNode?.Skeleton == null)
                return false;
            _history.BeginGesture();
            return true;
        }

        public void MoveSelectedBone(Vector3 displayDelta)
        {
            if (SelectedBone == null)
                return;
            BoneTransformHandler.MoveInDisplaySpace(_techSkeletonNode.Skeleton, SelectedBone.BoneIndex, _techSkeletonNode.Offset, displayDelta);
            RefreshBoneInformation(SelectedBone);
            Edited();
        }

        public void TurnSelectedBone(Matrix displayDelta)
        {
            if (SelectedBone == null)
                return;
            BoneTransformHandler.TurnInDisplaySpace(_techSkeletonNode.Skeleton, SelectedBone.BoneIndex, _techSkeletonNode.Offset, displayDelta);
            RefreshBoneInformation(SelectedBone);
            Edited();
        }

        public void EndBoneGesture(bool cancelled)
        {
            if (!_history.IsGestureActive)
                return;
            if (cancelled)
                _history.CancelGesture();
            else
                _history.EndGesture();
        }

        public void BakeSkeletonAction()
        {
            _techSkeletonNode.Skeleton.BakeScaleIntoSkeleton();
            Edited();
        }

        public void FocusSelectedBoneAction()
        {
            if (SelectedBone == null)
                return;

            var worldPos = _techSkeletonNode.Skeleton.GetWorldTransform(SelectedBone.BoneIndex).Translation;
            FocusService.LookAt(worldPos);
        }

        public void CreateBoneAction()
        {
            if (SelectedBone == null)
                return;

            ChangeBones(() => _techSkeletonNode.Skeleton.CreateChildBone(SelectedBone.BoneIndex));
        }

        public void DuplicateBoneAction() => ChangeBones(() => BoneManipulator.Duplicate(SelectedBone, _techSkeletonNode.Skeleton));

        public void DeleteBoneAction() => ChangeBones(() => BoneManipulator.Delete(SelectedBone, _techSkeletonNode.Skeleton));

        // Every bone action that changes the skeleton adds or removes bones
        void ChangeBones(Action change)
        {
            change();
            RefreshBoneList();
            Edited();
        }

        public void CopyBoneAction()
        {
            if (SelectedBone == null)
            {
                _packFileUiProvider.ShowDialogBox(_localizationManager.Get("SkeletonEditor.NoBoneSelected"), _localizationManager.Get("Dialog.ErrorTitle"));
                return;
            }

            BoneManipulator.Copy(_copyPasteManager, SelectedBone, _techSkeletonNode.Skeleton);
            RefreshBoneList();
        }

        public void PasteBoneAction()
        {
            ChangeBones(() =>
            {
                if (!BoneManipulator.Paste(_copyPasteManager, SelectedBone, _techSkeletonNode.Skeleton))
                    _packFileUiProvider.ShowDialogBox(_localizationManager.Get("SkeletonEditor.NothingToPaste"), _localizationManager.Get("Dialog.ErrorTitle"));
            });
        }

        public void SaveSkeletonAction() => Save();

        public bool Save()
        {
            if (_techSkeletonNode.Skeleton == null)
                return false;

            if (_techSkeletonNode.Skeleton.HasBoneScale())
            {
                _packFileUiProvider.ShowDialogBox("Skeleton has scale, this needs to be baked before the skeleton can be saved");
                return false;
            }

            var skeletonClip = AnimationClip.CreateSkeletonAnimation(_techSkeletonNode.Skeleton);
            var animFile = skeletonClip.ConvertToFileFormat(_techSkeletonNode.Skeleton);
            animFile.Header.SkeletonName = SourceSkeletonName;
            var animationBytes = AnimationFile.ConvertToBytes(animFile);

            var result = _packFileSaveService.Save(SkeletonName, animationBytes, false);
            if (result == null)
                return false;

            // The saved file may be a new one in the editable pack, and that is the one to watch from now on
            CurrentFile = result;
            SkeletonName = _packFileService.GetFullPath(result);

            var invMatrixFile = _techSkeletonNode.Skeleton.CreateInvMatrixFile();
            var invMatrixPath = Path.ChangeExtension(SkeletonName, ".bone_inv_trans_mats");
            if (_packFileSaveService.Save(invMatrixPath, invMatrixFile.GetBytes(), false) == null)
                return false;

            _history.MarkSaved();
            return true;
        }

        // Records an edit already made to the skeleton as one undo step
        void Edited()
        {
            if (!_applyingSnapshot && _techSkeletonNode?.Skeleton != null)
                _history.RecordChange();
        }

        byte[] CaptureSnapshot()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(SourceSkeletonName ?? "");
            writer.Write(_techSkeletonNode.Skeleton.SaveState());
            writer.Flush();
            return stream.ToArray();
        }

        void ApplySnapshot(byte[] bytes, int selectedBoneIndex)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            var sourceSkeletonName = reader.ReadString();
            var state = reader.ReadBytes((int)(reader.BaseStream.Length - reader.BaseStream.Position));

            _applyingSnapshot = true;
            try
            {
                _techSkeletonNode.Skeleton.LoadState(state);
                SourceSkeletonName = sourceSkeletonName;
                SelectedBone = null;
                RefreshBoneList(selectedBoneIndex);
                if (SelectedBone != null)
                    BoneScale = _techSkeletonNode.Skeleton.Scale[SelectedBone.BoneIndex];
            }
            finally
            {
                _applyingSnapshot = false;
            }
        }

        public void UndoAction()
        {
            Shared.Ui.Common.WpfHelpers.CommitFocusedTextBox();
            _history.Undo();
        }

        public void RedoAction()
        {
            Shared.Ui.Common.WpfHelpers.CommitFocusedTextBox();
            _history.Redo();
        }

        public void LoadSkeletonAction()
        {
            if (!_unsavedChanges.MayReplace(this))
                return;

            var result = _packFileDialogs.DisplayBrowseDialog([".anim"]);
            if (!result.Result || result.File == null)
                return;

            try
            {
                LoadFile(result.File);
            }
            catch (Exception e)
            {
                _packFileUiProvider.ShowDialogBox($"Unable to load skeleton '{_packFileService.GetFullPath(result.File)}'\n\n" + e.Message);
            }
        }

        public void LoadRefMeshAction()
        {
            var result = _packFileDialogs.DisplayBrowseDialog([".variantmeshdefinition", ".wsmodel", ".rigid_model_v2"]);
            if (result.Result && result.File != null)
            {
                var file = result.File;
                SceneObjectEditor.SetMesh(_techSkeletonNode, file, false);
                RefMeshName = _packFileService.GetFullPath(file);
            }
        }
    }
}
