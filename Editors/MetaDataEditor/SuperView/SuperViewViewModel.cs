using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.AnimationMeta.Presentation;
using Editors.Shared.Core.Common;
using Editors.Shared.Core.Common.BaseControl;
using Editors.Shared.Core.Common.ReferenceModel;
using Editors.SuperView.Editing;
using Editors.SuperView.Problems;
using Editors.SuperView.Timeline;
using Editors.SuperView.Visualisation;
using Microsoft.Xna.Framework;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.AnimationMeta.Definitions;
using Shared.GameFormats.AnimationMeta.Parsing;
using Shared.Ui.Common.Timeline;

namespace Editors.SuperView
{
    public partial class SuperViewViewModel : EditorHostBase, ISaveAsEditor, IMultiFileEditor, IUndoRedoEditor, ICopyPasteEditor, IDeleteEditor
    {
        SceneObjectViewModel _asset;

        private readonly IPackFileService _packFileService;
        private readonly IEventHub _eventHub;
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly SceneObjectEditor _sceneObjectBuilder;
        private readonly MetaDataFileParser _metaDataFileParser;
        private readonly IMetaDataBuilder _metaDataFactory;
        private readonly LocalizationManager _localizationManager;
        private readonly CombatMetaDataEditSession _editSession;
        private readonly CombatMetaDataGizmoComponent _gizmo;
        private readonly MetaDataMarkerPickerComponent _markerPicker;
        private readonly IFileSaveService _fileSaveService;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly IMessageDialogs _messageDialogs;
        private readonly UnsavedChangesGuard _unsavedChanges;

        // Which of a splash attack's points the gizmo is on: the one picked in the viewport, the start when picked in the list.
        CombatMetaDataPoint _splashPoint = CombatMetaDataPoint.SplashStart;
        bool _selectingMarker;

        [ObservableProperty] MetaDataEditorViewModel _persistentMetaEditor;
        [ObservableProperty] MetaDataEditorViewModel _metaEditor;
        [ObservableProperty] int _selectedTabControllerIndex = 0;
        [ObservableProperty] bool _showVfx = true;

        // The battle entity's vfx_filter_id, offered from the ids the metas' EFFECT tags carry: a tag whose id is neither 0 nor
        // this does not play on that entity. Picked, it holds across animations; until then it is the lowest id the metas carry.
        [ObservableProperty] List<int> _vfxFilterIds = [];
        [ObservableProperty] int? _vfxFilterId;
        bool _showingVfxFilter;

        // Preview-only stand-ins for what the game supplies while the unit plays (see IMetaDataBuilder); none of it is saved.
        [ObservableProperty] bool _hideDistanceCulledEffects;
        [ObservableProperty] string _auraVfx = "";
        [ObservableProperty] string _weaponVfx = "";

        // The 3D view's tool: select only (no gizmo), move, or rotate the selected tag.
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsSelectTool), nameof(IsMoveTool), nameof(IsRotateTool))]
        MetaDataEditTool _editTool = MetaDataEditTool.Select;
        public bool IsSelectTool { get => EditTool == MetaDataEditTool.Select; set { if (value) EditTool = MetaDataEditTool.Select; } }
        public bool IsMoveTool { get => EditTool == MetaDataEditTool.Move; set { if (value) EditTool = MetaDataEditTool.Move; } }
        public bool IsRotateTool { get => EditTool == MetaDataEditTool.Rotate; set { if (value) EditTool = MetaDataEditTool.Rotate; } }
        public bool CanEditSelectedIn3D => _editSession.CurrentSource != null;
        public bool CanRotateSelectedIn3D => _editSession.CanRotate;
        public bool CanUndo => CurrentEditor?.CanUndo == true;
        public bool CanRedo => CurrentEditor?.CanRedo == true;
        public bool CanCopy => CurrentEditor?.CanCopy == true;
        public bool CanPaste => CurrentEditor?.CanPaste == true;
        public bool CanDelete => CurrentEditor?.CanDelete == true;

        // What is wrong in the two META files, for the list under them; picking one opens its tag.
        public ObservableCollection<MetaDataProblem> Problems { get; } = [];
        [ObservableProperty] MetaDataProblem? _selectedProblem;
        public bool HasProblems => Problems.Count > 0;
        public string ProblemsHeader => string.Format(_localizationManager.Get("SuperView.Problems.Header"), Problems.Count);
        bool _showingProblems;

        // The META files the selected slot names. One that is named but not in any loaded pack can be created empty; one
        // that is not named has nothing to show.
        public string AnimationMetaFilePath => _asset?.FragAndSlotSelection.MetaDataName ?? "";
        public string PersistentMetaFilePath => _asset?.FragAndSlotSelection.MetaDataPersistName ?? "";
        public bool CanCreateAnimationMetaFile => MetaEditor?.CurrentFile == null && !string.IsNullOrWhiteSpace(AnimationMetaFilePath);
        public bool CanCreatePersistentMetaFile => PersistentMetaEditor?.CurrentFile == null && !string.IsNullOrWhiteSpace(PersistentMetaFilePath);
        public bool IsAnimationMetaFileNotNamed => MetaEditor?.CurrentFile == null && string.IsNullOrWhiteSpace(AnimationMetaFilePath);
        public bool IsPersistentMetaFileNotNamed => PersistentMetaEditor?.CurrentFile == null && string.IsNullOrWhiteSpace(PersistentMetaFilePath);

        public override Type EditorViewModelType => typeof(EditorView);
        public bool HasUnsavedChanges => PersistentMetaEditor.HasUnsavedChanges || MetaEditor.HasUnsavedChanges;


        public SuperViewViewModel(
            IPackFileService packFileService,
            IEventHub eventHub,
            IUiCommandFactory uiCommandFactory,
            SceneObjectEditor sceneObjectBuilder,
            IEditorHostParameters editorHostParameters,
            MetaDataFileParser metaDataFileParser,
            IMetaDataBuilder metaDataFactory,
            LocalizationManager localizationManager,
            CombatMetaDataEditSession editSession,
            CombatMetaDataGizmoComponent gizmo,
            MetaDataMarkerPickerComponent markerPicker,
            IFileSaveService fileSaveService,
            IPackFileDialogs packFileDialogs,
            IMessageDialogs messageDialogs,
            UnsavedChangesGuard unsavedChanges)
            : base(editorHostParameters)
        {
            _packFileService = packFileService;
            _eventHub = eventHub;
            _uiCommandFactory = uiCommandFactory;
            _sceneObjectBuilder = sceneObjectBuilder;
            _metaDataFileParser = metaDataFileParser;
            _metaDataFactory = metaDataFactory;
            _localizationManager = localizationManager;
            _editSession = editSession;
            _gizmo = gizmo;
            _markerPicker = markerPicker;
            _fileSaveService = fileSaveService;
            _packFileDialogs = packFileDialogs;
            _messageDialogs = messageDialogs;
            _unsavedChanges = unsavedChanges;
            UpdateDisplayName();

            // Added to this editor's world only: registered as game components, they would join every editor's.
            GameWorld!.AddComponent(_gizmo);
            GameWorld.AddComponent(_markerPicker);
            _markerPicker.Connect(GetMarkers, SelectMarker, FocusMarker, ClearMarkerSelection);
            _editSession.ValueChanged += OnEditValueChanged;
            _editSession.HistoryChanged += NotifyEditState;

            Initialize();
            eventHub.Register<ScopedFileSavedEvent>(this, OnFileSaved);
            eventHub.Register<SceneObjectUpdateEvent>(this, OnSceneObjectUpdated);
            eventHub.Register<MetaDataAttributeChangedEvent>(this, OnMetaDataAttributeChanged);
            eventHub.Register<SelecteMetaDataAttributeChangedEvent>(this, OnSelectedMetaDataAttributeChanged);
            eventHub.Register<PackFileContainerFilesAddedEvent>(this, x => OnPackFilesChanged(x.Container, x.AddedFiles));
            eventHub.Register<PackFileContainerFilesUpdatedEvent>(this, x => OnPackFilesChanged(x.Container, x.ChangedFiles));
            eventHub.Register<PackFileContainerReloadedEvent>(this, x => OnPathsChanged(x.Container.GetAllFiles().Keys));
        }

        // A vfx file, or a texture, model, material or animation a particle may draw, changed in a pack: forget what was
        // loaded from it and rebuild, so the scene shows it without the tab being reopened.
        static readonly string[] s_reloaded = [".dds", ".rigid_model_v2", ".wsmodel", ".material", ".anim"];

        void OnPackFilesChanged(IPackFileContainer container, List<PackFile> files) => OnPathsChanged(files.Select(x => _packFileService.GetFullPath(x, container)));

        void OnPathsChanged(IEnumerable<string> changed)
        {
            var paths = changed
                .Where(x => x.StartsWith("vfx", StringComparison.OrdinalIgnoreCase) || s_reloaded.Any(e => x.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (paths.Count == 0)
                return;
            _metaDataFactory.Forget(paths);
            RecreateMetaDataInformation();
        }

        private void OnSelectedMetaDataAttributeChanged(SelecteMetaDataAttributeChangedEvent @event)
        {
            RecreateMetaDataInformation();
            ShowTimelineSelection();
            if (!_selectingMarker)
                _splashPoint = CombatMetaDataPoint.SplashStart;
            UpdateEditTarget();
        }

        void OnMetaDataAttributeChanged(MetaDataAttributeChangedEvent @event)
        {
            RecreateMetaDataInformation();
            RebuildTimeline();
        }

        void OnMetaDataChanged(SceneObject sceneObject) => RecreateMetaDataInformation();

        partial void OnSelectedTabControllerIndexChanged(int value)
        {
            ShowTimelineSelection();
            UpdateEditTarget();
            UpdateDisplayName();
        }

        // The file that Save As, Undo and Redo work on
        void UpdateDisplayName() => DisplayName = CurrentEditor?.CurrentFile?.Name ?? "Super view";

        partial void OnShowVfxChanged(bool value)
        {
            _metaDataFactory.ShowVfx = value;
            RecreateMetaDataInformation();
        }

        partial void OnHideDistanceCulledEffectsChanged(bool value)
        {
            _metaDataFactory.HideDistanceCulled = value;
            RecreateMetaDataInformation();
        }

        partial void OnAuraVfxChanged(string value)
        {
            _metaDataFactory.AuraVfx = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            RecreateMetaDataInformation();
        }

        partial void OnWeaponVfxChanged(string value)
        {
            _metaDataFactory.WeaponVfx = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            RecreateMetaDataInformation();
        }

        [RelayCommand] void BrowseAuraVfx() => AuraVfx = BrowseVfx() ?? AuraVfx;
        [RelayCommand] void BrowseWeaponVfx() => WeaponVfx = BrowseVfx() ?? WeaponVfx;
        [RelayCommand] void ClearAuraVfx() => AuraVfx = "";
        [RelayCommand] void ClearWeaponVfx() => WeaponVfx = "";

        // A vfx file picked from the packs, named as an EFFECT tag names it: its path under vfx/.
        string? BrowseVfx()
        {
            static bool UnderVfx(string path) => path.StartsWith("vfx\\", StringComparison.OrdinalIgnoreCase) || path.StartsWith("vfx/", StringComparison.OrdinalIgnoreCase);
            var result = _packFileDialogs.DisplayBrowseDialog([".xml"], path => UnderVfx(path.TrimStart('\\', '/')));
            if (!result.Result || result.File == null)
                return null;
            var path = _packFileService.GetFullPath(result.File).TrimStart('\\', '/');
            return UnderVfx(path) ? path[4..] : path;
        }

        partial void OnVfxFilterIdChanged(int? value)
        {
            if (_showingVfxFilter || value == null || value == _metaDataFactory.VfxFilterId)
                return;
            _metaDataFactory.VfxFilterId = value;
            RecreateMetaDataInformation();
        }

        private void OnFileSaved(ScopedFileSavedEvent evnt)
        {
            // The file that was written, in the active pack or project. Looking its path up in all the packs could find another
            // pack's copy that overrides it.
            if (evnt.FileOwner == PersistentMetaEditor)
            {
                DropIfSavedOver(MetaEditor, PersistentMetaEditor.CurrentFile, evnt.NewPath);
                _sceneObjectBuilder.SetMetaFile(_asset.Data, _asset.Data.MetaData, PersistentMetaEditor.CurrentFile);
                _asset.FragAndSlotSelection.MetaDataPersistName = evnt.NewPath;
            }
            else if (evnt.FileOwner == MetaEditor)
            {
                DropIfSavedOver(PersistentMetaEditor, MetaEditor.CurrentFile, evnt.NewPath);
                _sceneObjectBuilder.SetMetaFile(_asset.Data, MetaEditor.CurrentFile, _asset.Data.PersistMetaData);
                _asset.FragAndSlotSelection.MetaDataName = evnt.NewPath;
            }
            else
                throw new Exception($"Unable to determine file owner when reciving a file save event in SuperView. Owner:{evnt.FileOwner}, File:{evnt.NewPath}");
        }

        // One tab's file can be saved over the one the other tab has open. That tab drops its old version here, so setting
        // the files loads it again.
        void DropIfSavedOver(MetaDataEditorViewModel otherTab, PackFile savedFile, string path)
        {
            if (otherTab.CurrentFile != savedFile)
                return;
            if (otherTab.HasUnsavedChanges)
            {
                var message = string.Format(_localizationManager.Get("EditorManager.ReloadFileSavedInAnotherTab"), path);
                if (_messageDialogs.ShowYesNoBox(message, _localizationManager.Get("EditorManager.ReloadChangedFileTitle")) != ShowMessageBoxResult.OK)
                    return;
            }
            otherTab.LoadFile(null);
        }

        void Initialize()
        {
            PersistentMetaEditor = new MetaDataEditorViewModel(_uiCommandFactory, _metaDataFileParser, _eventHub);
            MetaEditor = new MetaDataEditorViewModel(_uiCommandFactory, _metaDataFileParser, _eventHub);
            // Undo and Redo are the open tab's file's: its field edits and the moves and turns made in the view
            PersistentMetaEditor.HistoryChanged += NotifyEditState;
            MetaEditor.HistoryChanged += NotifyEditState;
            
            var assetViewModel = _sceneObjectViewModelBuilder.CreateAsset("SuperViewRoot", true, "Root", Color.Black,null);
            assetViewModel.CanPickMetaFiles = true;
            SceneObjects.Add(assetViewModel);

            assetViewModel.Data.MetaDataChanged += OnMetaDataChanged;
            assetViewModel.Data.AnimationChanged += OnAnimationChanged;
            assetViewModel.Data.ConfirmAnimationReplace = MayReplaceMetaFiles;

            // New, delete, move and paste rebuild an editor's Tags
            PersistentMetaEditor.TagsRebuilt += OnPersistentTagsRebuilt;
            MetaEditor.TagsRebuilt += OnAnimationTagsRebuilt;
            Player.TimelineItemClicked += OnTimelineItemClicked;

            _asset = assetViewModel;
            _asset.FragAndSlotSelection.PropertyChanged += OnSlotSelectionChanged;
            OnSceneObjectUpdated(new SceneObjectUpdateEvent(_asset.Data, false, false, false, true));
        }

        void RecreateMetaDataInformation()
        {
            // The builder keeps what an unchanged tag built, so only what it no longer returns is cleaned up.
            var old = SceneObjects.SelectMany(x => x.Data.MetaDataItems).ToList();
            foreach (var item in SceneObjects)
            {
                item.Data.MetaDataItems.Clear();
                item.Data.Player.AnimationRules.Clear();
            }

            var persist = PersistentMetaEditor.ParsedFile;
            var meta = MetaEditor.ParsedFile;

            _asset.Data.MetaDataItems = _metaDataFactory.Create(persist, meta, MetaEditor.SelectedAttribute, _asset.Data.MainNode, _asset.Data, _asset.Data.Player, _asset.FragAndSlotSelection.FragmentList.SelectedItem);
            foreach (var t in old.Except(_asset.Data.MetaDataItems))
                t.CleanUp();
            _asset.Data.Player.Refresh();

            var ids = MetaDataBuilder.VfxFilterIds(persist, meta);
            var filter = _metaDataFactory.VfxFilterId ?? ids.FirstOrDefault();
            _showingVfxFilter = true;
            VfxFilterIds = filter == 0 || ids.Contains(filter) ? ids : [.. ids.Append(filter).Order()];
            VfxFilterId = filter;
            _showingVfxFilter = false;
            RebuildProblems();
        }

        // Filled again only when a line changes, so the one picked stays picked across the rebuild that opening its tag starts.
        void RebuildProblems()
        {
            if (PersistentMetaEditor == null || MetaEditor == null)
                return;
            var problems = MetaDataProblem.Create(PersistentMetaEditor.Tags, MetaEditor.Tags, _metaDataFactory.Problems, _localizationManager);
            if (problems.SequenceEqual(Problems))
                return;

            _showingProblems = true;
            var picked = SelectedProblem;
            Problems.Clear();
            foreach (var problem in problems)
                Problems.Add(problem);
            SelectedProblem = Problems.FirstOrDefault(x => x == picked);
            _showingProblems = false;
            OnPropertyChanged(nameof(HasProblems));
            OnPropertyChanged(nameof(ProblemsHeader));
        }

        partial void OnSelectedProblemChanged(MetaDataProblem? value)
        {
            if (_showingProblems || value == null)
                return;
            var start = ParsedMetadataTimeRange.TryCreate(value.Source, out var range) && float.IsFinite(range.StartTime) && !range.IsWholeAnimationRange
                ? range.StartTime
                : (float?)null;
            OpenTag(value.Owner, value.Source, start);
            FocusMarker(value.Source);
        }

        // Asked before the user's pick brings other META files. The slots of a bin share its persistent META, so edits to
        // that one alone are not in the way of going through them.
        bool MayReplaceMetaFiles(PackFile? newMeta, PackFile? newPersistent)
        {
            var losesEdits = MetaEditor.HasUnsavedChanges && !KeepsEdits(MetaEditor, newMeta)
                || PersistentMetaEditor.HasUnsavedChanges && !KeepsEdits(PersistentMetaEditor, newPersistent);
            return !losesEdits || _unsavedChanges.MayReplace(this);
        }

        // Edits are kept when their file is loaded again. By path: a game pack can give another object for the same file.
        bool KeepsEdits(MetaDataEditorViewModel editor, PackFile? next)
        {
            if (!editor.HasUnsavedChanges || editor.CurrentFile == null || next == null)
                return false;
            return editor.CurrentFile == next
                || _packFileService.GetPackFileContainer(editor.CurrentFile) == _packFileService.GetPackFileContainer(next)
                && _packFileService.TryGetFullPath(editor.CurrentFile) is { } path
                && string.Equals(path, _packFileService.TryGetFullPath(next), StringComparison.OrdinalIgnoreCase);
        }

        private void OnSceneObjectUpdated(SceneObjectUpdateEvent e)
        {
            var (persistent, animation) = (PersistentMetaEditor.ParsedFile, MetaEditor.ParsedFile);
            if (KeepsEdits(PersistentMetaEditor, e.Owner.PersistMetaData) == false)
                PersistentMetaEditor.LoadFile(e.Owner.PersistMetaData);
            if (KeepsEdits(MetaEditor, e.Owner.MetaData) == false)
                MetaEditor.LoadFile(e.Owner.MetaData);
            // A file read again has new tags: the 3D edits' undo steps point at the old ones.
            if (PersistentMetaEditor.ParsedFile != persistent)
                _editSession.ResetDocument(PersistentMetaEditor);
            if (MetaEditor.ParsedFile != animation)
                _editSession.ResetDocument(MetaEditor);

            RecreateMetaDataInformation();
            RebuildTimeline();
            UpdateEditTarget();
            NotifyMetaFileState();
            UpdateDisplayName();
            _eventHub.PublishGlobalEvent(new EditorFilesOpenedEvent(this));
        }

        public IEnumerable<PackFile> OpenFiles => new[] { PersistentMetaEditor?.CurrentFile, MetaEditor?.CurrentFile }.OfType<PackFile>().Distinct();

        // Save leaves an unchanged file alone
        public IEnumerable<PackFile> FilesToSave => new[] { PersistentMetaEditor, MetaEditor }.Where(x => x.HasUnsavedChanges).Select(x => x.CurrentFile).OfType<PackFile>().Distinct();

        public void ReloadFile(PackFile file, PackFile newFile)
        {
            // Throws before anything is dropped if it can't be read
            _metaDataFileParser.ParseFile(newFile.DataSource.ReadData());

            var persistent = PersistentMetaEditor.CurrentFile == file ? newFile : _asset.Data.PersistMetaData;
            var animation = MetaEditor.CurrentFile == file ? newFile : _asset.Data.MetaData;
            foreach (var editor in new[] { PersistentMetaEditor, MetaEditor }.Where(x => x.CurrentFile == file))
                editor.LoadFile(null); // Its edits go, and the same file loads again
            _sceneObjectBuilder.SetMetaFile(_asset.Data, animation, persistent);
        }

        void OnSlotSelectionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(BinAnimationViewModel.MetaDataName) or nameof(BinAnimationViewModel.MetaDataPersistName))
                NotifyMetaFileState();
        }

        void NotifyMetaFileState()
        {
            OnPropertyChanged(nameof(AnimationMetaFilePath));
            OnPropertyChanged(nameof(PersistentMetaFilePath));
            OnPropertyChanged(nameof(CanCreateAnimationMetaFile));
            OnPropertyChanged(nameof(CanCreatePersistentMetaFile));
            OnPropertyChanged(nameof(IsAnimationMetaFileNotNamed));
            OnPropertyChanged(nameof(IsPersistentMetaFileNotNamed));
        }

        public void CreateAnimationMetaFile()
        {
            if (CanCreateAnimationMetaFile && CreateEmptyMetaFile(AnimationMetaFilePath) is { } file)
                _sceneObjectBuilder.SetMetaFile(_asset.Data, file, _asset.Data.PersistMetaData);
        }

        public void CreatePersistentMetaFile()
        {
            if (CanCreatePersistentMetaFile && CreateEmptyMetaFile(PersistentMetaFilePath) is { } file)
                _sceneObjectBuilder.SetMetaFile(_asset.Data, _asset.Data.MetaData, file);
        }

        // An empty version 2 META, the version WH3's files use, at the path the slot names, in the active pack or project.
        PackFile? CreateEmptyMetaFile(string path)
        {
            var bytes = _metaDataFileParser.GenerateBytes(2, new ParsedMetadataFile { Version = 2 });
            return _fileSaveService.Save(path, bytes, false);
        }

        void OnAnimationChanged(GameWorld.Core.Animation.AnimationClip? clip) => RebuildTimeline();
        // Tags added, deleted, moved or pasted: the document's 3D undo steps may point at tags no longer in it.
        void OnPersistentTagsRebuilt() => OnTagsRebuilt(PersistentMetaEditor);
        void OnAnimationTagsRebuilt() => OnTagsRebuilt(MetaEditor);
        void OnTagsRebuilt(MetaDataEditorViewModel editor)
        {
            _editSession.ResetDocument(editor);
            RebuildTimeline();
        }

        // One marker per timed tag in both META files, on the animation player's scrub bar.
        void RebuildTimeline()
        {
            if (_asset == null)
                return;

            var sources = PersistentMetaEditor.Tags.Select(x => new MetaDataInspectionSource(x._input, MetaDataDocumentOwner.Persistent, x.HasError() == null))
                .Concat(MetaEditor.Tags.Select(x => new MetaDataInspectionSource(x._input, MetaDataDocumentOwner.Animation, x.HasError() == null)));
            var index = MetaDataInspectionIndex.Create(sources);

            var clipDuration = _asset.Data.Player.GetAnimationLengthUs() / 1_000_000.0;
            var persistentName = _localizationManager.Get("MetadataEditor.Tabs.Persistent");
            var animationName = _localizationManager.Get("MetadataEditor.Tabs.Animation");
            var wholeAnimation = _localizationManager.Get("SuperView.Timeline.WholeAnimation");

            Player.SelectedTimelineItem = null;
            Player.TimelineItems.Clear();
            foreach (var item in index.Items.Where(x => x.MarkerKind != null))
            {
                var ownerName = item.Owner == MetaDataDocumentOwner.Persistent ? persistentName : animationName;
                Player.TimelineItems.Add(new MetaDataTimelineItem(item, clipDuration, ownerName, wholeAnimation));
            }
            ShowTimelineSelection();
            RebuildProblems();
        }

        // Highlights the marker of the tag selected on the open tab
        void ShowTimelineSelection()
        {
            if (Player == null || PersistentMetaEditor == null || MetaEditor == null)
                return;
            var owner = CurrentOwner;
            var selected = EditorOf(owner).SelectedAttribute;
            Player.SelectedTimelineItem = selected == null
                ? null
                : Player.TimelineItems.OfType<MetaDataTimelineItem>().FirstOrDefault(x => x.Item.Owner == owner && ReferenceEquals(x.Item.Source, selected));
        }

        void OnTimelineItemClicked(ITimelineItem clicked)
        {
            if (clicked is MetaDataTimelineItem item)
                OpenTag(item.Item.Owner, item.Item.Source, item.Start);
        }

        // A tag's tab, the tag selected, and the animation at the given time
        void OpenTag(MetaDataDocumentOwner owner, ParsedMetadataAttribute source, double? time)
        {
            ShowTab(owner);
            if (FindTag(EditorOf(owner), source) is { } tag)
                EditorOf(owner).SelectedTag = tag;
            if (time != null)
                Player.SetAnimationTime(time.Value);
        }

        MetaDataDocumentOwner CurrentOwner => SelectedTabControllerIndex == 0 ? MetaDataDocumentOwner.Persistent : MetaDataDocumentOwner.Animation;
        MetaDataEditorViewModel CurrentEditor => EditorOf(CurrentOwner);
        MetaDataEditorViewModel EditorOf(MetaDataDocumentOwner owner) => owner == MetaDataDocumentOwner.Persistent ? PersistentMetaEditor : MetaEditor;
        void ShowTab(MetaDataDocumentOwner owner) => SelectedTabControllerIndex = owner == MetaDataDocumentOwner.Persistent ? 0 : 1;
        static MetaDataEntry? FindTag(MetaDataEditorViewModel editor, ParsedMetadataAttribute source) => editor.Tags.FirstOrDefault(x => ReferenceEquals(x._input, source));

        public void Load(AnimationToolInput debugDataToLoad)
        {
            _sceneObjectBuilder.SetMesh(_asset.Data, debugDataToLoad.Mesh);

            // Hack :(
            if (debugDataToLoad.AnimationSlot != null)
            {
                var frag = _asset.FragAndSlotSelection.FragmentList.PossibleValues.FirstOrDefault(x => x.FullPath == debugDataToLoad.FragmentName);
                _asset.FragAndSlotSelection.FragmentList.SelectedItem = frag;

                var slot = _asset.FragAndSlotSelection.FragmentSlotList.PossibleValues.First(x => x.SlotName == debugDataToLoad.AnimationSlot.Value);
                _asset.FragAndSlotSelection.FragmentSlotList.SelectedItem = slot;
            }
        }


        public void RefreshAction() => _asset.Data.TriggerMeshChanged();

        ISpatialMetaDataPreview? FindPreview(ParsedMetadataAttribute? source) =>
            source == null ? null : _asset?.Data.MetaDataItems.OfType<ISpatialMetaDataPreview>().FirstOrDefault(x => ReferenceEquals(x.Source, source));

        // The gizmo goes on the tag selected on the open tab, when the tag is drawn in the scene and has a point to move.
        void UpdateEditTarget()
        {
            if (_editSession == null || PersistentMetaEditor == null || MetaEditor == null)
                return;

            _gizmo.InterruptDrag();
            var editor = CurrentEditor;
            var source = editor.SelectedAttribute;
            var point = source is SplashAttack_v3 or SplashAttack_v10 ? _splashPoint : CombatMetaDataPoint.Position;
            // Looked up on every call: a rebuild replaces the instance that draws the tag.
            if (FindPreview(source) == null || !_editSession.SetTarget(editor, source!, point, () => FindPreview(source)?.ReferenceWorldTransform ?? Matrix.Identity))
                _editSession.ClearTarget(editor);

            if (EditTool == MetaDataEditTool.Rotate && !_editSession.CanRotate)
                EditTool = MetaDataEditTool.Move;
            UpdateGizmo();
            NotifyEditState();
        }

        partial void OnEditToolChanged(MetaDataEditTool value) => UpdateGizmo();

        void UpdateGizmo()
        {
            _gizmo.TransformMode = EditTool == MetaDataEditTool.Rotate ? CombatMetaDataTransformMode.Rotate : CombatMetaDataTransformMode.Translate;
            _gizmo.IsEnabled = EditTool != MetaDataEditTool.Select && _editSession.CurrentSource != null;
        }

        void NotifyEditState()
        {
            OnPropertyChanged(nameof(CanEditSelectedIn3D));
            OnPropertyChanged(nameof(CanRotateSelectedIn3D));
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
            OnPropertyChanged(nameof(HasUnsavedChanges));
            FocusSelectedTagCommand.NotifyCanExecuteChanged();
        }

        void OnEditValueChanged(CombatMetaDataEditChange change)
        {
            var editor = change.Owner as MetaDataEditorViewModel;
            if (change.Kind == CombatMetaDataEditChangeKind.Preview)
            {
                // Most previews follow their tag until the drag ends. IMPACT_POS, TARGET_POS, FIRE_POS and SPLASH_ATTACK
                // are drawn where their values put them, and cheap to rebuild.
                if (FindPreview(change.Source) is not { FollowsTagLive: true })
                    RecreateMetaDataInformation();
                editor?.RefreshAttributeValues(change.Source, countAsEdit: false);
                return;
            }

            editor?.RefreshAttributeValues(change.Source, countAsEdit: change.Kind != CombatMetaDataEditChangeKind.Cancelled);
            RecreateMetaDataInformation();
            NotifyEditState();
        }

        IReadOnlyList<IMetaDataMarkerPreview> GetMarkers() =>
            _asset?.Data.MetaDataItems.OfType<IMetaDataMarkerPreview>().ToList() ?? [];

        // A marker clicked in the viewport: its tag's tab, the tag selected, and the gizmo on the point clicked.
        void SelectMarker(ParsedMetadataAttribute source, MetaDataMarkerPoint point)
        {
            var owner = FindTag(PersistentMetaEditor, source) != null ? MetaDataDocumentOwner.Persistent : MetaDataDocumentOwner.Animation;
            var editor = EditorOf(owner);
            var tag = FindTag(editor, source);
            if (tag == null)
                return;

            _splashPoint = point == MetaDataMarkerPoint.SplashEnd ? CombatMetaDataPoint.SplashEnd : CombatMetaDataPoint.SplashStart;
            _selectingMarker = true;
            try
            {
                ShowTab(owner);
                if (editor.SelectedTag == tag)
                    UpdateEditTarget(); // the other end of the same splash attack
                else
                    editor.SelectedTag = tag;
            }
            finally
            {
                _selectingMarker = false;
            }
        }

        void FocusMarker(ParsedMetadataAttribute source)
        {
            if (FindPreview(source) is { } preview)
                FocusService.LookAt(preview.FocusPosition);
        }

        void ClearMarkerSelection() => CurrentEditor.SelectedTag = null;

        public void Undo()
        {
            if (!CancelActiveDrag())
                CurrentEditor?.Undo();
        }

        public void Redo()
        {
            if (!CancelActiveDrag())
                CurrentEditor?.Redo();
        }

        public void Copy()
        {
            if (!CancelActiveDrag())
                CurrentEditor?.Copy();
        }

        public void Paste()
        {
            if (!CancelActiveDrag())
                CurrentEditor?.Paste();
        }

        public void Delete()
        {
            if (!CancelActiveDrag())
                CurrentEditor?.Delete();
        }

        // These work on the file's tags, so during a move or turn in the view they only cancel the drag
        bool CancelActiveDrag()
        {
            if (!_editSession.IsGestureActive)
                return false;
            _editSession.CancelGesture();
            return true;
        }

        bool CanFocusSelectedTag() => FindPreview(CurrentEditor?.SelectedAttribute) != null;
        [RelayCommand(CanExecute = nameof(CanFocusSelectedTag))] void FocusSelectedTag() => FocusMarker(CurrentEditor.SelectedAttribute!);

        public override void Close()
        {
            _markerPicker.Disconnect();
            _gizmo.InterruptDrag();
            _editSession.ValueChanged -= OnEditValueChanged;
            _editSession.HistoryChanged -= NotifyEditState;
            GameWorld?.RemoveComponent(_markerPicker);
            GameWorld?.RemoveComponent(_gizmo);
            _eventHub?.UnRegister(this);
            Player.TimelineItemClicked -= OnTimelineItemClicked;
            PersistentMetaEditor.TagsRebuilt -= OnPersistentTagsRebuilt;
            MetaEditor.TagsRebuilt -= OnAnimationTagsRebuilt;
            PersistentMetaEditor.HistoryChanged -= NotifyEditState;
            MetaEditor.HistoryChanged -= NotifyEditState;
            _asset.Data.AnimationChanged -= OnAnimationChanged;
            _asset.FragAndSlotSelection.PropertyChanged -= OnSlotSelectionChanged;
            base.Close();
        }

        // Only a file with changes is written: the persistent META is shared by every animation of the unit, and saving it
        // untouched would put a copy of the vanilla file in the mod pack. A slot with no META file has nothing to save.
        public bool Save()
        {
            var res0 = SaveIfChanged(PersistentMetaEditor);
            var res1 = SaveIfChanged(MetaEditor);
            return res0 && res1;
        }

        public bool CanSaveAs => CurrentEditor.CanSaveAs;

        /// <summary>The open tab's META file; the other one keeps its own.</summary>
        public bool SaveAs() => CurrentEditor.SaveAs();

        static bool SaveIfChanged(MetaDataEditorViewModel editor) =>
            editor.CurrentFile == null || editor.ParsedFile == null || !editor.HasUnsavedChanges || editor.Save();
    }

    public enum MetaDataEditTool
    {
        Select,
        Move,
        Rotate,
    }
}
