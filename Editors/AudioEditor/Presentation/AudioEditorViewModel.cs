using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.Audio.AudioEditor.Commands.Dialogs;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.AudioEditor.Events;
using Editors.Audio.AudioEditor.Events.AudioProjectEditor.Enablement;
using Editors.Audio.AudioEditor.Events.AudioProjectExplorer;
using Editors.Audio.AudioEditor.Events.AudioProjectViewer.Table;
using Editors.Audio.AudioEditor.Presentation.AudioFilesExplorer;
using Editors.Audio.AudioEditor.Presentation.AudioProjectEditor;
using Editors.Audio.AudioEditor.Presentation.AudioProjectExplorer;
using Editors.Audio.AudioEditor.Presentation.AudioProjectViewer;
using Editors.Audio.AudioEditor.Presentation.Settings;
using Editors.Audio.AudioProjectCompiler;
using Editors.Audio.Shared.AudioProject.Models;
using Editors.Audio.WaveformVisualiser.Presentation;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Editors.Audio.AudioEditor.Presentation
{
    public partial class AudioEditorViewModel : ObservableObject, IFileEditor, INewFileEditor, ISaveAsEditor, IUndoRedoEditor, ICopyPasteEditor, IDeleteEditor
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IEventHub _eventHub;
        private readonly IAudioEditorStateService _audioEditorStateService;
        private readonly IAudioEditorFileService _audioEditorFileService;
        private readonly IAudioProjectCompilerService _audioProjectCompilerService;
        private readonly IAudioEditorIntegrityService _audioEditorIntegrityService;
        private readonly IShortcutService _shortcutService;
        private readonly IPackFileService _packFileService;
        private readonly IFileSaveService _fileSaveService;
        private readonly EditorSaveService _editorSaveService;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        [ObservableProperty] private string _displayName = "Audio Editor";
        [ObservableProperty] private bool _isAudioProjectLoaded = false;
        [ObservableProperty] private bool _isSettingsBorderVisible = false;

        // The project as it was last loaded or saved. Edits are spread over many commands and windows, so instead of
        // flagging each one, the project is compared with this.
        private string _savedAudioProjectJson;

        public AudioEditorViewModel(
            IUiCommandFactory uiCommandFactory,
            IEventHub eventHub,
            IAudioEditorStateService audioEditorStateService,
            IAudioEditorFileService audioEditorFileService,
            IAudioProjectCompilerService audioProjectCompilerService,
            IAudioEditorIntegrityService audioEditorIntegrityService,
            IShortcutService shortcutService,
            IPackFileService packFileService,
            IFileSaveService fileSaveService,
            EditorSaveService editorSaveService,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager,
            AudioProjectExplorerViewModel audioProjectExplorerViewModel,
            AudioFilesExplorerViewModel audioFilesExplorerViewModel,
            AudioProjectEditorViewModel audioProjectEditorViewModel,
            AudioProjectViewerViewModel audioProjectViewerViewModel,
            SettingsViewModel settingsViewModel,
            WaveformVisualiserViewModel waveformVisualiserViewModel)
        {
            _uiCommandFactory = uiCommandFactory;
            _eventHub = eventHub;
            _audioEditorStateService = audioEditorStateService;
            _audioEditorFileService = audioEditorFileService;
            _audioProjectCompilerService = audioProjectCompilerService;
            _audioEditorIntegrityService = audioEditorIntegrityService;
            _shortcutService = shortcutService;
            _packFileService = packFileService;
            _fileSaveService = fileSaveService;
            _editorSaveService = editorSaveService;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;

            AudioProjectExplorerViewModel = audioProjectExplorerViewModel;
            AudioFilesExplorerViewModel = audioFilesExplorerViewModel;
            AudioProjectEditorViewModel = audioProjectEditorViewModel;
            AudioProjectViewerViewModel = audioProjectViewerViewModel;
            SettingsViewModel = settingsViewModel;
            WaveformVisualiserViewModel = waveformVisualiserViewModel;

            _eventHub.Register<AudioProjectLoadedEvent>(this, OnAudioProjectLoaded);
            _eventHub.Register<AudioProjectExplorerNodeSelectedEvent>(this, OnAudioProjectExplorerNodeSelected);

            // Adding, editing or removing rows is what changes a project; refresh the tab's unsaved marker after each.
            _eventHub.Register<ViewerTableRowAddRequestedEvent>(this, _ => MaybeEdited());
            _eventHub.Register<ViewerTableRowRemoveRequestedEvent>(this, _ => MaybeEdited());
            _eventHub.Register<EditorAddRowButtonEnablementUpdateRequestedEvent>(this, _ => MaybeEdited());

            _history = new SnapshotEditHistory<string>(CaptureSnapshot, () => AudioProjectExplorerViewModel.SelectedNode?.Name, ApplySnapshot);
            _history.Changed += () =>
            {
                OnPropertyChanged(nameof(CanUndo));
                OnPropertyChanged(nameof(CanRedo));
            };
        }

        public AudioProjectExplorerViewModel AudioProjectExplorerViewModel { get; }
        public AudioFilesExplorerViewModel AudioFilesExplorerViewModel { get; }
        public AudioProjectEditorViewModel AudioProjectEditorViewModel { get; }
        public AudioProjectViewerViewModel AudioProjectViewerViewModel { get; }
        public SettingsViewModel SettingsViewModel { get; }
        public WaveformVisualiserViewModel WaveformVisualiserViewModel { get; }

        public bool HasUnsavedChanges
        {
            get
            {
                var audioProject = _audioEditorStateService.AudioProject;
                return audioProject != null && AudioEditorFileService.ToJson(audioProject) != _savedAudioProjectJson;
            }
        }

        private void OnAudioProjectLoaded(AudioProjectLoadedEvent e)
        {
            IsAudioProjectLoaded = true;
            if (_applyingSnapshot)
                return;
            MarkSaved();
            _history.InitializeFromCurrent();
            FollowProjectFile(_packFileService.FindFile(_audioEditorStateService.AudioProjectFilePath));
        }

        /// <summary>The open project's .aproj. Kept, and not only its path, as it can be renamed or moved while it is open.</summary>
        public PackFile CurrentFile { get; private set; }

        private void FollowProjectFile(PackFile file)
        {
            CurrentFile = file;
            DisplayName = file.Name;
            _eventHub.PublishGlobalEvent(new EditorFilesOpenedEvent(this));
        }

        public void LoadFile(PackFile file)
        {
            _audioEditorFileService.Load(file);
            FollowProjectFile(file);
        }

        // Once the project is saved under another path. The SoundBanks are named after the project, as when it is loaded.
        private void SetProjectPath(string path)
        {
            if (path == _audioEditorStateService.AudioProjectFilePath)
                return;

            _audioEditorStateService.StoreAudioProjectFilePath(path);
            _audioEditorStateService.StoreAudioProjectFileName(Path.GetFileName(path));
            _audioEditorIntegrityService.EnsureCorrectSoundBankNames(_audioEditorStateService.AudioProject, Path.GetFileNameWithoutExtension(path));
            ShowProject(AudioProjectExplorerViewModel.SelectedNode?.Name);
        }

        // The project as it is saved (clean JSON) before and after each edit, with the selected explorer node's name.
        // Undo builds the full working project from it the way loading does, and the panels reset as on a load.
        private SnapshotEditHistory<string> _history;
        private bool _applyingSnapshot;
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;

        // Without the project's name in its SoundBanks, so saving it under another name isn't an edit
        private byte[] CaptureSnapshot()
        {
            var cleanAudioProject = _audioEditorStateService.AudioProject.Clean();
            _audioEditorIntegrityService.EnsureCorrectSoundBankNames(cleanAudioProject, "snapshot");
            return Encoding.UTF8.GetBytes(AudioEditorFileService.ToJson(cleanAudioProject));
        }

        private void ApplySnapshot(byte[] bytes, string selectedNodeName)
        {
            var name = Path.GetFileNameWithoutExtension(_audioEditorStateService.AudioProjectFileName);
            var cleanAudioProject = JsonSerializer.Deserialize<AudioProjectFile>(Encoding.UTF8.GetString(bytes));
            _audioEditorIntegrityService.EnsureCorrectSoundBankNames(cleanAudioProject, name);
            _audioEditorStateService.StoreAudioProject(AudioEditorFileService.CreateWorkingProject(cleanAudioProject, name));
            ShowProject(selectedNodeName);
        }

        // Rebuilds the panels without starting a new history
        private void ShowProject(string selectedNodeName)
        {
            _applyingSnapshot = true;
            try
            {
                _eventHub.Publish(new AudioProjectLoadedEvent());
            }
            finally
            {
                _applyingSnapshot = false;
            }

            if (selectedNodeName != null && FindNode(AudioProjectExplorerViewModel.AudioProjectTree, selectedNodeName) is { } node)
                AudioProjectExplorerViewModel.SelectedNode = node;
            OnPropertyChanged(nameof(HasUnsavedChanges));
        }

        private static AudioProjectTreeNode FindNode(IEnumerable<AudioProjectTreeNode> nodes, string name)
        {
            if (nodes == null)
                return null;
            foreach (var node in nodes)
            {
                if (node.Name == name)
                    return node;
                if (FindNode(node.Children, name) is { } found)
                    return found;
            }
            return null;
        }

        /// <summary>Records an edit as one undo step if the project changed. Called after the panels' edit events and,
        /// through EditWatcher, after anything in the view that can have edited a value.</summary>
        public void MaybeEdited()
        {
            if (_audioEditorStateService.AudioProject != null && _history.HasDocument)
                _history.RecordChange();
            OnPropertyChanged(nameof(HasUnsavedChanges));
        }

        public void Undo()
        {
            MaybeEdited();
            _history.Undo();
        }

        public void Redo()
        {
            MaybeEdited();
            _history.Redo();
        }

        public bool CanCopy => AudioProjectViewerViewModel.IsCopyEnabled;
        public bool CanPaste => AudioProjectViewerViewModel.IsPasteEnabled;
        public bool CanDelete => AudioProjectViewerViewModel.IsRemoveRowEnabled;

        public void Copy() => AudioProjectViewerViewModel.CopyRows();
        public void Paste() => AudioProjectViewerViewModel.PasteRows();
        public void Delete() => AudioProjectViewerViewModel.RemoveRow();

        private void MarkSaved()
        {
            _savedAudioProjectJson = AudioEditorFileService.ToJson(_audioEditorStateService.AudioProject);
            OnPropertyChanged(nameof(HasUnsavedChanges));
        }

        private void OnAudioProjectExplorerNodeSelected(AudioProjectExplorerNodeSelectedEvent e)
        {
            if (e.TreeNode.IsActionEvent() || e.TreeNode.IsDialogueEvent() || e.TreeNode.IsStateGroup())
                IsSettingsBorderVisible = true;
            else
                IsSettingsBorderVisible = false;
        }

        public bool NewFile() => _uiCommandFactory.Create<OpenNewAudioProjectWindowCommand>().Execute();

        // Where the project's file is now. Asks when it was deleted.
        public bool Save()
        {
            var path = CurrentFile == null ? null : _packFileService.TryGetFullPath(CurrentFile);
            return path == null ? SaveAs() : Save(path);
        }

        public bool CanSaveAs => _audioEditorStateService.AudioProject != null;

        public bool SaveAs()
        {
            if (_audioEditorStateService.AudioProject == null)
                return false;

            var path = _fileSaveService.AskForSavePath(".aproj");
            return path != null && Save(path);
        }

        private bool Save(string path)
        {
            var fileName = Path.GetFileName(path);
            if (fileName.Contains(' '))
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("AudioEditor.SpaceInProjectName"), fileName), _localizationManager.Get("Dialog.ErrorTitle"));
                return false;
            }

            MaybeEdited();
            SetProjectPath(path);
            FollowProjectFile(_audioEditorFileService.Save(_audioEditorStateService.AudioProject, path));
            MarkSaved();
            return true;
        }

        // For the editor's own commands that save. As File > Save does, which asks before replacing the active pack or project's own copy.
        private bool SaveFirst()
        {
            if (_editorSaveService.HasActiveProjectOrPack)
                return _editorSaveService.Save(this);

            _standardDialogs.ShowDialogBox(_localizationManager.Get("Dialog.NoActivePackOrProject"), _localizationManager.Get("Dialog.ErrorTitle"));
            return false;
        }

        [RelayCommand] public void CompileAudioProject()
        {
            if (!SaveFirst())
                return;

            var cleanAudioProject = _audioEditorStateService.AudioProject.Clean();
            var fileName = _audioEditorStateService.AudioProjectFileName;
            var filePath = _audioEditorStateService.AudioProjectFilePath;
            _audioProjectCompilerService.Compile(cleanAudioProject, fileName, filePath);
        }

        [RelayCommand] public void OpenDialogueEventMerger() => _uiCommandFactory.Create<OpenDialogueEventMergerWindowCommand>().Execute();

        [RelayCommand] public void OpenAudioProjectMerger() => _uiCommandFactory.Create<OpenAudioProjectMergerWindowCommand>().Execute();

        [RelayCommand] public void OpenAudioProjectConverter() => _uiCommandFactory.Create<OpenAudioProjectConverterWindowCommand>().Execute();

        [RelayCommand] public void RefreshSourceIds()
        {
            _audioEditorIntegrityService.RefreshSourceIds(_audioEditorStateService.AudioProject);
            MaybeEdited();
            SaveFirst();
        }

        public void OnPreviewKeyDown(KeyEventArgs e, bool isTextInputFocussed, bool isSettingsAudioFilesListViewFocussed)
        {
            // A text field keeps its own Ctrl+Z
            if (!isTextInputFocussed && (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z))
            {
                Undo();
                e.Handled = true;
                return;
            }
            if (!isTextInputFocussed && ((Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y) || (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z)))
            {
                Redo();
                e.Handled = true;
                return;
            }

            _shortcutService.HandleShortcut(e, isTextInputFocussed, isSettingsAudioFilesListViewFocussed);
        }

        public void Close()
        {
            CurrentFile = null;
            _audioEditorStateService.Reset();
        }
    }
}
