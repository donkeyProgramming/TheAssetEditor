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
using Editors.Audio.WaveformVisualiser.Presentation;
using Editors.Audio.Shared.AudioProject.Compiler;
using Shared.Core.Events;
using Shared.Core.ToolCreation;

namespace Editors.Audio.AudioEditor.Presentation
{
    public partial class AudioEditorViewModel : ObservableObject, IEditorInterface, ISaveableEditor
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IEventHub _eventHub;
        private readonly IAudioEditorStateService _audioEditorStateService;
        private readonly IAudioEditorFileService _audioEditorFileService;
        private readonly IAudioProjectCompilerService _audioProjectCompilerService;
        private readonly IAudioEditorIntegrityService _audioEditorIntegrityService;
        private readonly IShortcutService _shortcutService;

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

            AudioProjectExplorerViewModel = audioProjectExplorerViewModel;
            AudioFilesExplorerViewModel = audioFilesExplorerViewModel;
            AudioProjectEditorViewModel = audioProjectEditorViewModel;
            AudioProjectViewerViewModel = audioProjectViewerViewModel;
            SettingsViewModel = settingsViewModel;
            WaveformVisualiserViewModel = waveformVisualiserViewModel;

            _eventHub.Register<AudioProjectLoadedEvent>(this, OnAudioProjectLoaded);
            _eventHub.Register<AudioProjectExplorerNodeSelectedEvent>(this, OnAudioProjectExplorerNodeSelected);

            // Adding, editing or removing rows is what changes a project; refresh the tab's unsaved marker after each.
            _eventHub.Register<ViewerTableRowAddRequestedEvent>(this, _ => OnPropertyChanged(nameof(HasUnsavedChanges)));
            _eventHub.Register<ViewerTableRowRemoveRequestedEvent>(this, _ => OnPropertyChanged(nameof(HasUnsavedChanges)));
            _eventHub.Register<EditorAddRowButtonEnablementUpdateRequestedEvent>(this, _ => OnPropertyChanged(nameof(HasUnsavedChanges)));
        }

        public AudioProjectExplorerViewModel AudioProjectExplorerViewModel { get; }
        public AudioFilesExplorerViewModel AudioFilesExplorerViewModel { get; }
        public AudioProjectEditorViewModel AudioProjectEditorViewModel { get; }
        public AudioProjectViewerViewModel AudioProjectViewerViewModel { get; }
        public SettingsViewModel SettingsViewModel { get; }
        public WaveformVisualiserViewModel WaveformVisualiserViewModel { get; }

        public string DisplayName { get; set; } = "Audio Editor";

        public bool HasUnsavedChanges
        {
            get
            {
                var audioProject = _audioEditorStateService.AudioProject;
                return audioProject != null && AudioEditorFileService.ToJson(audioProject) != _savedAudioProjectJson;
            }
            set { }
        }

        private void OnAudioProjectLoaded(AudioProjectLoadedEvent e)
        {
            IsAudioProjectLoaded = true;
            MarkSaved();
        }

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

        [RelayCommand] public void NewAudioProject() => _uiCommandFactory.Create<OpenNewAudioProjectWindowCommand>().Execute();

        [RelayCommand] public void SaveAudioProject() => Save();

        public bool Save()
        {
            var fileName = _audioEditorStateService.AudioProjectFileName;
            var filePath = _audioEditorStateService.AudioProjectFilePath;
            if (!_audioEditorFileService.Save(_audioEditorStateService.AudioProject, fileName, filePath))
                return false;

            MarkSaved();
            return true;
        }

        [RelayCommand] public void LoadAudioProject() => _audioEditorFileService.LoadFromDialog();

        [RelayCommand] public void CompileAudioProject()
        {
            SaveAudioProject();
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
            SaveAudioProject();
        }

        public void OnPreviewKeyDown(KeyEventArgs e, bool isTextInputFocussed, bool isSettingsAudioFilesListViewFocussed)
        {
            _shortcutService.HandleShortcut(e, isTextInputFocussed, isSettingsAudioFilesListViewFocussed);
        }

        public void Close() => _audioEditorStateService.Reset();
    }
}
