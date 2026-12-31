using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.Audio.Shared.Explorer;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Editors.Audio.Shared.Storage;
using Editors.Audio.Shared.Wwise.HircExploration;
using Editors.Audio.WaveformVisualiser.Presentation;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Shared.Core.Editors;
using Shared.Core.Settings;
using Shared.GameFormats.Wwise.Enums;
using Shared.GameFormats.Wwise.Hirc;
using Shared.GameFormats.Wwise.Hirc.V112;
using Shared.GameFormats.Wwise.Wem.V132;
using Shared.Ui.Common;

namespace Editors.Audio.AudioExplorer
{
    public partial class AudioLanguage(Wh3Language language, bool isChecked = false) : ObservableObject
    {
        public Wh3Language Language { get; } = language;
        [ObservableProperty] private bool _isChecked = isChecked;
    }

    public partial class AudioExplorerViewModel : ObservableObject, IEditor, IShowsAudioEvent
    {
        private readonly ILogger _logger = Logging.Create<AudioExplorerViewModel>();
        private readonly IAudioRepository _audioRepository;

        [ObservableProperty] private ExplorerListSelectionFilter _explorerFilter;
        [ObservableProperty] private ObservableCollection<HircTreeNode> _treeList = [];
        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(ExportSelectedAsWavCommand))]
        [NotifyCanExecuteChangedFor(nameof(ExportSelectedAsWemCommand))]
        private HircTreeNode _selectedNode;
        [ObservableProperty] private string _selectedNodeText = string.Empty; 
        [ObservableProperty] private string _wwiseObjectLabel;
        [ObservableProperty] private ObservableCollection<AudioLanguage> _languages = [];
        [ObservableProperty] private ObservableCollection<Wh3Language> _selectedLanguages = [];
        [ObservableProperty] private bool _searchByActionEvent = false;
        [ObservableProperty] private bool _searchByDialogueEvent = true;
        [ObservableProperty] private bool _searchByHircId = false;
        [ObservableProperty] private bool _searchByVOActor = false;

        public WaveformVisualiserViewModel WaveformVisualiserViewModel { get; }

        public string DisplayName { get; set; } = "Audio Explorer";

        public AudioExplorerViewModel(ApplicationSettingsService applicationSettingsService, IAudioRepository audioRepository, WaveformVisualiserViewModel waveformVisualiserViewModel)
        {
            _audioRepository = audioRepository;
            WaveformVisualiserViewModel = waveformVisualiserViewModel;

            // Remove SFX as we don't allow for filtering it out in the AudioRepository so we don't need to display it
            var languages = Enum.GetValues<Wh3Language>()
                .Where(language => language != Wh3Language.Sfx)
                .ToArray();
            var gameLanguage = Wh3LanguageInformation.GetGameLanguage(applicationSettingsService);
            Languages = new ObservableCollection<AudioLanguage>(
                languages.Select(language => new AudioLanguage(language, language == gameLanguage))
            );

            Languages.CollectionChanged += OnLanguagesCollectionChanged;
            foreach (var language in Languages)
                language.PropertyChanged += OnAudioLanguageChanged;

            SetSelectedLanguages();
            LoadSelectedLanguages();

            ExplorerFilter = new ExplorerListSelectionFilter(_audioRepository, SearchByActionEvent, SearchByDialogueEvent, SearchByHircId, SearchByVOActor);
            ExplorerFilter.ExplorerList.SelectedItemChanged += OnEventSelected;

            WwiseObjectLabel = "Wwise Object Data";
        }

        partial void OnSearchByActionEventChanged(bool value)
        {
            Reset();

            if (SearchByActionEvent)
            {
                SearchByDialogueEvent = false;
                SearchByHircId = false;
                SearchByVOActor = false;
            }

            RefreshList();
        }

        partial void OnSearchByDialogueEventChanged(bool value)
        {
            Reset();

            if (SearchByDialogueEvent)
            {
                SearchByActionEvent = false;
                SearchByHircId = false;
                SearchByVOActor = false;
            }

            RefreshList();
        }

        partial void OnSearchByHircIdChanged(bool value)
        {
            Reset();

            if (SearchByHircId)
            {
                SearchByActionEvent = false;
                SearchByDialogueEvent = false;
                SearchByVOActor = false;
            }

            RefreshList();
        }

        partial void OnSearchByVOActorChanged(bool value)
        {
            Reset();

            if (SearchByVOActor)
            {
                SearchByActionEvent = false;
                SearchByDialogueEvent = false;
                SearchByHircId = false;
            }

            RefreshList();
        }

        partial void OnSelectedNodeChanged(HircTreeNode value) => OnNodeSelected(value);

        private void OnNodeSelected(HircTreeNode selectedNode)
        {
            SelectedNodeText = string.Empty;

            if (selectedNode == null || selectedNode.Hirc == null)
                return;

            var nodeName = selectedNode.DisplayName;
            if (nodeName.Contains("_"))
                nodeName = WpfHelpers.DuplicateUnderscores(nodeName);
            WwiseObjectLabel = $"Wwise Object Data - {nodeName}";

            var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() }, WriteIndented = true };
            var hircAsString = JsonSerializer.Serialize((object)selectedNode.Hirc, options);
            SelectedNodeText = hircAsString;

            if (selectedNode.Hirc.HircType == AkBkHircType.Sound)
            {
                var parentStructures = SoundParentStructureParser.Compute(selectedNode.Hirc, _audioRepository);

                SelectedNodeText += "\n\nParent structure:\n";
                foreach (var parentStruct in parentStructures)
                {
                    SelectedNodeText += "\t" + parentStruct.Description + "\n";
                    foreach (var graphItem in parentStruct.GraphItems)
                        SelectedNodeText += "\t\t" + graphItem.Description + "\n";

                    SelectedNodeText += "\n";
                }
            }

            var missingWemId = GetMissingWemId(selectedNode);
            if (missingWemId != null)
                SelectedNodeText = $"WEM not found: {missingWemId}.wem is not in the loaded game files or packs.\n\n" + SelectedNodeText;

            _ = LoadWaveformForNodeAsync(selectedNode);
        }

        private async Task<bool> LoadWaveformForNodeAsync(HircTreeNode node)
        {
            var source = CreateWemWaveformSource(node);
            if (source == null)
                return false;

            await WaveformVisualiserViewModel.LoadFromWemSourceAsync(source, node.DisplayName);
            return true;
        }

        /// <summary>True when the node is a sound or music track, i.e. something that can be played.</summary>
        public static bool IsPlayableNode(HircTreeNode node) => node?.Hirc is ICAkSound || node?.Hirc is ICAkMusicTrack;

        public async Task PlayNodeAsync(HircTreeNode node)
        {
            if (!IsPlayableNode(node))
                return;

            var missingWemId = GetMissingWemId(node);
            if (missingWemId != null)
            {
                _logger.Here().Warning($"Audio Explorer: cannot play '{node.DisplayName}', {missingWemId}.wem was not found in the loaded game files or packs");
                return;
            }

            if (await LoadWaveformForNodeAsync(node))
                WaveformVisualiserViewModel.PlayCommand.Execute(null);
        }

        private bool CanExportSelected() => IsPlayableNode(SelectedNode);

        [RelayCommand(CanExecute = nameof(CanExportSelected))]
        private void ExportSelectedAsWav() => ExportSelected(".wav", "WAV audio (*.wav)|*.wav", (wemBytes, path) => File.WriteAllBytes(path, ConvertWemToWav(wemBytes)));

        /// <summary>Decodes a Vorbis WEM to a 16-bit PCM WAV.</summary>
        public static byte[] ConvertWemToWav(byte[] wemBytes)
        {
            var oggBytes = WemConverter.ToOgg(wemBytes).WriteData();
            using var oggStream = new MemoryStream(oggBytes, writable: false);
            using var reader = new VorbisWaveReader(oggStream);
            using var wavStream = new MemoryStream();
            WaveFileWriter.WriteWavFileToStream(wavStream, new SampleToWaveProvider16(reader));
            return wavStream.ToArray();
        }

        [RelayCommand(CanExecute = nameof(CanExportSelected))]
        private void ExportSelectedAsWem() => ExportSelected(".wem", "Wwise audio (*.wem)|*.wem", (wemBytes, path) => File.WriteAllBytes(path, wemBytes));

        private void ExportSelected(string extension, string filter, Action<byte[], string> write)
        {
            var node = SelectedNode;
            var source = CreateWemWaveformSource(node);
            if (source == null)
            {
                var missingWemId = GetMissingWemId(node);
                _logger.Here().Warning(missingWemId != null
                    ? $"Audio Explorer: cannot export '{node?.DisplayName}', {missingWemId}.wem was not found in the loaded game files or packs"
                    : $"Audio Explorer: no audio found to export for '{node?.DisplayName}'");
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = GetWemSourceId(node)?.ToString() ?? "sound",
                DefaultExt = extension,
                Filter = filter,
            };
            if (dialog.ShowDialog() != true)
                return;

            try
            {
                write(source.LoadBytes(), dialog.FileName);
                _logger.Here().Information($"Audio Explorer: exported '{node.DisplayName}' to '{dialog.FileName}'");
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Audio Explorer: failed to export '{node.DisplayName}' to '{dialog.FileName}': {e.Message}");
            }
        }

        private static uint? GetWemSourceId(HircTreeNode node)
        {
            if (node?.Hirc is ICAkSound sound)
                return sound.GetSourceId();
            if (node?.Hirc is ICAkMusicTrack musicTrack)
                return musicTrack.GetChildren().FirstOrDefault();
            return null;
        }

        /// <summary>The streamed WEM id the node refers to when that WEM cannot be found, otherwise null.</summary>
        private uint? GetMissingWemId(HircTreeNode node)
        {
            uint? sourceId = null;
            if (node?.Hirc is ICAkSound sound && sound.GetStreamType() != AKBKSourceType.Data_BNK)
                sourceId = sound.GetSourceId();
            else if (node?.Hirc is ICAkMusicTrack musicTrack)
                sourceId = musicTrack.GetChildren().FirstOrDefault();

            if (sourceId == null || sourceId == 0)
                return null;

            return _audioRepository.FindWem(sourceId.Value.ToString()) == null ? sourceId : null;
        }

        public void PreloadWaveformsForNodes(IReadOnlyCollection<HircTreeNode> nodes)
        {
            var sources = nodes
                .Select(CreateWemWaveformSource)
                .Where(source => source != null)
                .ToArray();

            if (sources.Length != 0)
                WaveformVisualiserViewModel.PreloadWemWaveforms(sources);
        }

        private WemWaveformSource CreateWemWaveformSource(HircTreeNode node)
        {
            if (node?.Hirc is ICAkSound sound)
            {
                // From at least V136 and newer, AkMediaInformation no longer stores a FileOffset. To get the wem data you would search the DidxChunk
                // for the SourceId. While some Warhammer 3 AkBankSourceData are AKBKSourceType.Data_BNK and therefore should appear in the DidxChunk,
                // no Warhammer 3 wems are in there and instead all wems are stored in Packs so they're actually AKBKSourceType.Streaming.
                // This could be explained by Wwiser's Enum for AKBKSourceType in V136 mapping incorrectly, or V136 not supporting data bnks but who knows?
                // So, as there are no data wems in Warhammer 3, functionality to find wem data in V136 is not implemented as they can only be streamed.
                if (sound.GetStreamType() == AKBKSourceType.Data_BNK && sound is CAkSound_V112 soundV112)
                {
                    var mediaInformation = soundV112.AkBankSourceData.AkMediaInformation;
                    return new WemWaveformSource(
                        $"data-wem:{mediaInformation.FileId}:{mediaInformation.FileOffset}:{mediaInformation.InMemoryMediaSize}",
                        () => _audioRepository.FindDataWem(mediaInformation.FileId, (int)mediaInformation.FileOffset, (int)mediaInformation.InMemoryMediaSize));
                }

                var sourceId = sound.GetSourceId();
                var wemFile = _audioRepository.FindWem(sourceId.ToString());
                if (wemFile == null)
                    return null;

                return new WemWaveformSource($"wem:{sourceId}:{wemFile.Name}", wemFile.DataSource.ReadData);
            }

            if (node?.Hirc is ICAkMusicTrack musicTrack)
            {
                var sourceId = musicTrack.GetChildren().FirstOrDefault();
                var wemFile = _audioRepository.FindWem(sourceId.ToString());
                if (wemFile == null)
                    return null;

                return new WemWaveformSource($"wem:{sourceId}:{wemFile.Name}", wemFile.DataSource.ReadData);
            }

            return null;
        }

        private void OnLanguagesCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (AudioLanguage item in e.NewItems)
                    item.PropertyChanged += OnAudioLanguageChanged;
            }

            if (e.OldItems != null)
            {
                foreach (AudioLanguage item in e.OldItems)
                    item.PropertyChanged -= OnAudioLanguageChanged;
            }

            SetSelectedLanguages();
        }

        private void OnAudioLanguageChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AudioLanguage.IsChecked))
                SetSelectedLanguages();
        }

        private void RefreshList() => ExplorerFilter.Refresh(SearchByActionEvent, SearchByDialogueEvent, SearchByHircId, SearchByVOActor);

        private void SetSelectedLanguages()
        {
            SelectedLanguages = new ObservableCollection<Wh3Language>(Languages
                .Where(audioLanguage => audioLanguage.IsChecked)
                .Select(audioLanguage => audioLanguage.Language));
        }

        [RelayCommand] public void LoadAudioRepositoryForSelectedLanguages()
        {
            LoadSelectedLanguages();
            Reset();
            RefreshList();
        }

        private void LoadSelectedLanguages()
        {
            var languages = SelectedLanguages.Select(Wh3LanguageInformation.GetLanguageAsString).ToList();
            _audioRepository.Load(languages);
        }

        private void OnEventSelected(ExplorerListItem newValue)
        {
            if (newValue == null)
                return;

            // Compares the objects as an event has the same ID in every language
            if (newValue.HircItem != null && newValue.HircItem == SelectedNode?.Hirc)
                return;

            if (SearchByVOActor)
            {
                var hircTreeChildrenParser = new HircTreeChildrenParser(_audioRepository, lazyLoadChildren: true);

                SelectedNode = null;
                TreeList.Clear();

                var dialogueEvents = _audioRepository.GetHircs(AkBkHircType.Dialogue_Event);
                foreach (var dialogueEvent in dialogueEvents)
                {
                    var dialogueEventRootNode = hircTreeChildrenParser.BuildHierarchy(dialogueEvent);
                    if (FilterTreeByVOActor(dialogueEventRootNode, newValue.DisplayName))
                    {
                        // Every loaded language has the event, so its bank says which one it is from
                        dialogueEventRootNode.DisplayName += $" ({ExplorerListSelectionFilter.GetBnkName(dialogueEvent.BnkFilePath)})";
                        TreeList.Add(dialogueEventRootNode);
                    }
                }

                return;
            }
            else
            {
                var hircTreeChildrenParser = new HircTreeChildrenParser(_audioRepository, lazyLoadChildren: true);

                SelectedNode = null;
                TreeList.Clear();

                var rootNode = hircTreeChildrenParser.BuildHierarchy(newValue.HircItem);
                rootNode.IsExpanded = true;

                TreeList.Add(rootNode);
            }
        }

        public static void AutoExpandNode(HircTreeNode selectedNode)
        {
            if (IsVoActorStateNode(selectedNode))
                ExpandFirstStatePathAndAudioSubtree(selectedNode);
            else if (HasSingleRouteToFirstAutoExpansionTarget(selectedNode))
                ExpandAllDescendantPaths(selectedNode);
            else
                selectedNode.IsExpanded = true;
        }

        private static void ExpandFirstStatePathAndAudioSubtree(HircTreeNode selectedNode)
        {
            var visitedNodes = new HashSet<HircTreeNode>();
            var currentNode = selectedNode;

            while (currentNode != null && visitedNodes.Add(currentNode))
            {
                currentNode.IsExpanded = true;

                var firstStateChild = currentNode.Children?.FirstOrDefault(IsStatePathNode);
                if (firstStateChild == null)
                {
                    ExpandAllDescendantPaths(currentNode);
                    return;
                }

                currentNode = firstStateChild;
            }
        }

        private static void ExpandAllDescendantPaths(HircTreeNode selectedNode)
        {
            var visitedNodes = new HashSet<HircTreeNode>();
            var nodesToExpand = new Stack<HircTreeNode>();
            nodesToExpand.Push(selectedNode);

            while (nodesToExpand.Count != 0)
            {
                var currentNode = nodesToExpand.Pop();
                if (currentNode == null || !visitedNodes.Add(currentNode))
                    continue;

                currentNode.IsExpanded = true;

                if (currentNode.Children == null)
                    continue;

                for (var childIndex = currentNode.Children.Count - 1; childIndex >= 0; childIndex--)
                    nodesToExpand.Push(currentNode.Children[childIndex]);
            }
        }

        private static bool HasSingleRouteToFirstAutoExpansionTarget(HircTreeNode selectedNode)
        {
            var visitedNodes = new HashSet<HircTreeNode>();
            var nodesToVisit = new Stack<HircTreeNode>();
            var targetCount = 0;
            nodesToVisit.Push(selectedNode);

            while (nodesToVisit.Count != 0)
            {
                var currentNode = nodesToVisit.Pop();
                if (currentNode == null || !visitedNodes.Add(currentNode))
                    continue;

                if (IsAutoExpansionTarget(currentNode))
                {
                    targetCount++;
                    if (targetCount > 1)
                        return false;

                    continue;
                }

                currentNode.ResolveChildren();
                if (currentNode.Children == null)
                    continue;

                for (var childIndex = currentNode.Children.Count - 1; childIndex >= 0; childIndex--)
                    nodesToVisit.Push(currentNode.Children[childIndex]);
            }

            return targetCount == 1;
        }

        private static bool IsAutoExpansionTarget(HircTreeNode node)
        {
            var hircType = node.Hirc?.HircType;
            return hircType == AkBkHircType.Sound ||
                   hircType == AkBkHircType.RandomSequenceContainer ||
                   hircType == AkBkHircType.SwitchContainer ||
                   hircType == AkBkHircType.Music_Random_Sequence ||
                   hircType == AkBkHircType.Music_Switch;
        }

        private static bool IsVoActorStateNode(HircTreeNode node) =>
            IsStatePathNode(node) &&
            node.DisplayName.StartsWith("State [VO_Actor]", StringComparison.OrdinalIgnoreCase);

        private static bool IsStatePathNode(HircTreeNode node) =>
            node.IsMetaNode &&
            node.DisplayName.StartsWith("State [", StringComparison.OrdinalIgnoreCase);

        private static bool FilterTreeByVOActor(HircTreeNode currentNode, string voActor)
        {
            var currentNodeMatches = currentNode.DisplayName.Contains(voActor, StringComparison.OrdinalIgnoreCase);
            if (currentNodeMatches)
                return true;

            if (currentNode.Children == null || currentNode.Children.Count == 0)
                return false;

            var anyMatches = false;
            for (var i = currentNode.Children.Count - 1; i >= 0; i--)
            {
                var childNode = currentNode.Children[i];

                var isMatch = FilterTreeByVOActor(childNode, voActor);
                if (!isMatch)
                    currentNode.Children.RemoveAt(i);
                else
                    anyMatches = true;
            }

            return anyMatches;
        }

        public void ShowEvent(string eventName)
        {
            SearchByActionEvent = true; // resets and reloads the filtered list for Wwise Events
            ExplorerFilter.ExplorerList.Filter = Regex.Escape(eventName);

            var match = ExplorerFilter.ExplorerList.Values.FirstOrDefault();
            if (match != null)
                ExplorerFilter.ExplorerList.SelectedItem = match;
        }

        private void Reset()
        {
            ExplorerFilter.ExplorerList.SelectedItemChanged -= OnEventSelected;
            ExplorerFilter.ExplorerList.SelectedItem = null;
            ExplorerFilter.ExplorerList.Filter = string.Empty;
            ExplorerFilter.ExplorerList.SelectedItemChanged += OnEventSelected;
            ExplorerFilter.ExplorerList.UpdatePossibleValues([]);

            SelectedNode = null;
            SelectedNodeText = string.Empty;
            TreeList.Clear();
        }

        public void Close()
        {
            ExplorerFilter.ExplorerList.SelectedItemChanged -= OnEventSelected;

            Languages.CollectionChanged -= OnLanguagesCollectionChanged;
            foreach (var item in Languages)
                item.PropertyChanged -= OnAudioLanguageChanged;
        }
    }
}
