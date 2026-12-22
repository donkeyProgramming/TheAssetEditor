using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.Audio.AudioEditor.Commands.AudioFilesExplorer;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.Shared.Events;
using Editors.Audio.AudioEditor.Events.AudioProjectExplorer;
using Editors.Audio.WaveformVisualiser.Events;
using Editors.Audio.AudioEditor.Presentation.Shared.Models;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.Ui.Common;
using Shared.Core.PackFiles.Events;

namespace Editors.Audio.AudioEditor.Presentation.AudioFilesExplorer
{
    public partial class AudioFilesExplorerViewModel : ObservableObject
    {
        private readonly IEventHub _eventHub;
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IPackFileService _packFileService;
        private readonly IAudioEditorStateService _audioEditorStateService;
        private readonly IAudioFilesTreeBuilderService _audioFilesTreeBuilder;
        private readonly IAudioFilesTreeSearchFilterService _audioFilesTreeFilter;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        // Where Import .wav files puts the files in the editable pack.
        public const string ImportedWavFolder = @"audio\wavs";

        [ObservableProperty] private string _audioFilesExplorerLabel;
        [ObservableProperty] private bool _isSetAudioFilesButtonEnabled = false;
        [ObservableProperty] private bool _isAddAudioFilesButtonEnabled = false;
        [ObservableProperty] private bool _isPlayAudioButtonEnabled = false;
        [ObservableProperty] private bool _isImportWavFilesButtonEnabled = false;
        [ObservableProperty] private string _filterQuery;
        [ObservableProperty] private ObservableCollection<AudioFilesTreeNode> _audioFilesTree;
        [ObservableProperty] private ObservableCollection<AudioFilesTreeNode> _selectedTreeNodes = [];
        private CancellationTokenSource _filterQueryDebounceCancellationTokenSource;

        public AudioFilesExplorerViewModel(
            IEventHub eventHub,
            IUiCommandFactory uiCommandFactory,
            IPackFileService packFileService,
            IAudioEditorStateService audioEditorStateService,
            IAudioFilesTreeBuilderService audioFilesTreeBuilder,
            IAudioFilesTreeSearchFilterService audioFilesTreeFilter,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _localizationManager = localizationManager;
            _eventHub = eventHub;
            _uiCommandFactory = uiCommandFactory;
            _packFileService = packFileService;
            _audioEditorStateService = audioEditorStateService;
            _audioFilesTreeBuilder = audioFilesTreeBuilder;
            _audioFilesTreeFilter = audioFilesTreeFilter;
            _standardDialogs = standardDialogs;

            SelectedTreeNodes.CollectionChanged += OnSelectedTreeNodesChanged;

            _eventHub.Register<AudioProjectExplorerNodeSelectedEvent>(this, OnAudioProjectExplorerNodeSelected);
            _eventHub.Register<AudioFilesChangedEvent>(this, OnAudioFilesChanged);
            _eventHub.Register<PackFileContainerSetAsMainEditableEvent>(this, x => OnPackFileContainerSetAsMainEditable(x.Container));
            _eventHub.Register<PackFileContainerFilesAddedEvent>(this, x => OnPackFilesChanged(x.Container));
            _eventHub.Register<PackFileContainerFilesRemovedEvent>(this, x => OnPackFilesChanged(x.Container));
            _eventHub.Register<PackFileContainerFolderRemovedEvent>(this, x => OnPackFilesChanged(x.Container));
            _eventHub.Register<PackFileContainerFilesUpdatedEvent>(this, x => OnPackFilesChanged(x.Container));
            _eventHub.Register<PackFileContainerFolderRenamedEvent>(this, x => OnPackFilesChanged(x.Container));
            _eventHub.Register<PackFileContainerReloadedEvent>(this, x => OnPackFilesChanged(x.Container));

            AudioFilesExplorerLabel = $"Audio Files Explorer";

            var editablePack = _packFileService.GetEditablePack();
            if (editablePack == null)
                return;

            IsImportWavFilesButtonEnabled = true;
            AudioFilesExplorerLabel = $"Audio Files Explorer - {WpfHelpers.DuplicateUnderscores(editablePack.Name)}";

            AudioFilesTree = _audioFilesTreeBuilder.BuildTree(_packFileService, editablePack);
            SetupIsExpandedHandlers(AudioFilesTree);

            CacheRootWaveformVisualisations();
        }

        private void SetupIsExpandedHandlers(ObservableCollection<AudioFilesTreeNode> nodes)
        {
            foreach (var node in nodes)
            {
                node.NodeIsExpandedChanged -= OnNodeIsExpandedChanged;
                node.NodeIsExpandedChanged += OnNodeIsExpandedChanged;

                if (node.Children is { Count: > 0 })
                    SetupIsExpandedHandlers(node.Children);
            }
        }

        private void CacheRootWaveformVisualisations()
        {
            var wavFilePaths = new List<string>();
            foreach (var node in AudioFilesTree)
            {
                if (node.Parent == null && node.Type == AudioFilesTreeNodeType.WavFile)
                    wavFilePaths.Add(node.FilePath);
            }

            if (wavFilePaths.Count > 0)
                _eventHub.Publish(new CacheWaveformRequestedEvent(wavFilePaths));
        }

        private void OnNodeIsExpandedChanged(object sender, bool isExpanded)
        {
            var node = sender as AudioFilesTreeNode;
            if (node.Children != null)
            {
                var wavFilePaths = new List<string>();
                foreach (var child in node.Children)
                {
                    if (child.Type == AudioFilesTreeNodeType.WavFile)
                        wavFilePaths.Add(child.FilePath);
                }

                if (wavFilePaths.Count == 0)
                    return;

                if (isExpanded)
                    _eventHub.Publish(new CacheWaveformRequestedEvent(wavFilePaths));
                else
                    _eventHub.Publish(new DecacheWaveformRequestedEvent(wavFilePaths)); 
            }
        }

        private void OnAudioProjectExplorerNodeSelected(AudioProjectExplorerNodeSelectedEvent e)
        {
            IsSetAudioFilesButtonEnabled = false;
            IsAddAudioFilesButtonEnabled = false;
        }

        private void OnAudioFilesChanged(AudioFilesChangedEvent e) => SetButtonEnablement();

        private void OnPackFileContainerSetAsMainEditable(IPackFileContainer packFileContainer)
        {
            if (packFileContainer == null)
            {
                IsImportWavFilesButtonEnabled = false;
                AudioFilesExplorerLabel = "Audio Files Explorer";
                SelectedTreeNodes.Clear();
                AudioFilesTree = [];
                return;
            }

            IsImportWavFilesButtonEnabled = true;
            AudioFilesExplorerLabel = $"Audio Files Explorer - {WpfHelpers.DuplicateUnderscores(packFileContainer.Name)}";
            RefreshAudioFilesTree(packFileContainer);
        }

        // Only the editable pack is shown; another pack changing must not replace its tree
        private void OnPackFilesChanged(IPackFileContainer packFileContainer)
        {
            if (packFileContainer == _packFileService.GetEditablePack())
                RefreshAudioFilesTree(packFileContainer);
        }

        private void RefreshAudioFilesTree(IPackFileContainer packFileContainer)
        {
            AudioFilesTree = _audioFilesTreeBuilder.BuildTree(_packFileService, packFileContainer);
            SetupIsExpandedHandlers(AudioFilesTree);
            CacheRootWaveformVisualisations();
        }

        private void OnSelectedTreeNodesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            var selectedWavNodes = GetSelectedWavNodes();

            if (selectedWavNodes != null && selectedWavNodes.Count == 1)
            {
                var wavFilePaths = new List<string> { selectedWavNodes[0].FilePath };
                _eventHub.Publish(new AudioFilesExplorerNodeSelectedEvent(wavFilePaths));
            }

            SetButtonEnablement();
        }

        private List<AudioFilesTreeNode> GetSelectedWavNodes()
        {
            if (SelectedTreeNodes == null || SelectedTreeNodes.Count == 0)
                return [];

            var result = new List<AudioFilesTreeNode>();
            foreach (var node in SelectedTreeNodes)
                if (node.Type == AudioFilesTreeNodeType.WavFile)
                    result.Add(node);
            return result;
        }

        private void SetButtonEnablement()
        {
            var selectedWavNodes = GetSelectedWavNodes();
            IsPlayAudioButtonEnabled = selectedWavNodes.Count == 1;

            var selectedAudioProjectExplorerNode = _audioEditorStateService.SelectedAudioProjectExplorerNode;
            if (selectedAudioProjectExplorerNode == null)
                return;

            if (selectedWavNodes.Count > 0)
            {
                if (selectedAudioProjectExplorerNode.IsActionEvent()
                    || selectedAudioProjectExplorerNode.IsDialogueEvent())
                {
                    IsSetAudioFilesButtonEnabled = true;
                    IsAddAudioFilesButtonEnabled = _audioEditorStateService.AudioFiles.Count > 0;
                    return;
                }
            }

            IsSetAudioFilesButtonEnabled = false;
            IsAddAudioFilesButtonEnabled = false;
        }

        partial void OnFilterQueryChanged(string value) => DebounceFilterAudioFilesTreeForFilterQuery();

        private void DebounceFilterAudioFilesTreeForFilterQuery()
        {
            _filterQueryDebounceCancellationTokenSource?.Cancel();
            _filterQueryDebounceCancellationTokenSource?.Dispose();

            _filterQueryDebounceCancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = _filterQueryDebounceCancellationTokenSource.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(250, cancellationToken);

                    var application = Application.Current;
                    if (application is not null && application.Dispatcher is not null)
                        application.Dispatcher.Invoke(() => _audioFilesTreeFilter.FilterTree(AudioFilesTree, FilterQuery));
                    else
                        _audioFilesTreeFilter.FilterTree(AudioFilesTree, FilterQuery);
                }
                catch (OperationCanceledException) { }
            }, cancellationToken);
        }

        [RelayCommand] public void CollapseOrExpandTree()
        {
            if (AudioFilesTree == null || AudioFilesTree.Count == 0)
                return;

            var isVisibleAndExpanded = AudioFilesTree.Any(node => node.IsVisible && node.IsExpanded);
            foreach (var rootNode in AudioFilesTree)
                ToggleNodeExpansion(rootNode, !isVisibleAndExpanded);
        }

        private static void ToggleNodeExpansion(AudioFilesTreeNode node, bool shouldExpand)
        {
            if (node.IsVisible)
                node.IsExpanded = shouldExpand;

            foreach (var child in node.Children)
                ToggleNodeExpansion(child, shouldExpand);
        }

        [RelayCommand] public void SetAudioFiles()
        {
            var selectedWavs = GetSelectedWavNodes();
            if (selectedWavs.Count == 0)
                return;

            _uiCommandFactory.Create<SetAudioFilesCommand>(x => x.Configure(selectedWavs, false)).Execute();
        }

        [RelayCommand] public void AddToAudioFiles()
        {
            var selectedWavs = GetSelectedWavNodes();
            if (selectedWavs.Count == 0)
                return;

            _uiCommandFactory.Create<SetAudioFilesCommand>(x => x.Configure(selectedWavs, true)).Execute();
        }

        // Copies .wav files from disk into the editable pack, which is the only pack this explorer lists.
        [RelayCommand] public void ImportWavFiles()
        {
            var editablePack = _packFileService.GetEditablePack();
            if (editablePack == null)
                return;

            var result = _standardDialogs.ShowSystemOpenFileDialog(true, "Wav files (*.wav)|*.wav");
            if (!result.Result || result.FilePaths.Count == 0)
                return;

            // Adding a file replaces one of the same name, so ask before replacing an earlier import
            var filePaths = result.FilePaths.ToList();
            var existing = filePaths
                .Where(path => _packFileService.FindFile(Path.Combine(ImportedWavFolder, Path.GetFileName(path)), editablePack) != null)
                .ToList();
            if (existing.Count > 0)
            {
                var message = string.Format(_localizationManager.Get("AudioFilesExplorer.ImportWavFiles.ReplaceExisting"), string.Join("\n", existing.Select(Path.GetFileName)));
                if (_standardDialogs.ShowYesNoBox(message, _localizationManager.Get("AudioFilesExplorer.ImportWavFiles")) != ShowMessageBoxResult.OK)
                    filePaths = filePaths.Except(existing).ToList();
            }

            if (filePaths.Count == 0)
                return;

            var files = filePaths
                .Select(path => new NewPackFileEntry(ImportedWavFolder, new PackFile(Path.GetFileName(path), new MemorySource(File.ReadAllBytes(path)))))
                .ToList();
            _packFileService.AddFilesToPack(editablePack, files);
        }

        [RelayCommand] public void PlayWav()
        {
            var selectedWavNodes = GetSelectedWavNodes();
            if (selectedWavNodes == null || selectedWavNodes.Count != 1)
                return;

            var wavFilePaths = new List<string> { selectedWavNodes[0].FilePath };
            _eventHub.Publish(new PlayAudioRequestedEvent(wavFilePaths));
        }

        [RelayCommand] public void ClearText() => FilterQuery = string.Empty;
    }
}
