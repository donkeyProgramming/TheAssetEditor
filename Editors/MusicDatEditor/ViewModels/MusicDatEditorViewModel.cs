using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.Audio.Shared.Explorer;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Shared.GameFormats.MusicDat;

namespace Editors.MusicDatEditor.ViewModels
{
    /// <summary>Viewer for campaign_music.dat / battle_music.dat - the compiled music script.
    ///
    /// Two levels, matching the file's own structure: a function list (the call graph) on the
    /// left, and the decompiled instruction stream of the selected function on the right, with
    /// symbol-table reference panels to look up what a raw operand index means.
    ///
    /// Read-only throughout. The scripts are never edited by hand: the Music Project Editor
    /// rebuilds both from the game's own copies with every culture its project holds, so any
    /// edit made to them directly would be lost on the next build.</summary>
    public partial class MusicDatEditorViewModel : ObservableObject, IEditorInterface, IFileEditor
    {
        const string RestrictedToFolder = @"audio\scripts";

        readonly ILogger _logger = Logging.Create<MusicDatEditorViewModel>();
        readonly IPackFileService _packFileService;
        readonly IStandardDialogs _dialogs;
        readonly IPackFileDialogs _packFileDialogs;
        readonly IEditorManager _editorManager;
        readonly IEditorDatabase _editorDatabase;

        MusicDatFile? _file;
        IReadOnlyDictionary<int, string> _functionNamesByOffset = new Dictionary<int, string>();

        [ObservableProperty] string _displayName = "Music Script Viewer";
        [ObservableProperty] string _statusText = "";
        [ObservableProperty] string _pseudocode = "";

        public PackFile CurrentFile { get; private set; } = null!;

        public ObservableCollection<FunctionListItemViewModel> Functions { get; } = [];
        public ObservableCollection<InstructionRowViewModel> Instructions { get; } = [];

        public ObservableCollection<SymbolListItemViewModel> Triggers { get; } = [];
        public ObservableCollection<SymbolListItemViewModel> Variables { get; } = [];
        public ObservableCollection<SymbolListItemViewModel> StringVariables { get; } = [];
        public ObservableCollection<SymbolListItemViewModel> StringConstants { get; } = [];
        public ObservableCollection<SymbolListItemViewModel> Intrinsics { get; } = [];

        FunctionListItemViewModel? _selectedFunction;
        public FunctionListItemViewModel? SelectedFunction
        {
            get => _selectedFunction;
            set
            {
                if (SetProperty(ref _selectedFunction, value))
                {
                    RebuildInstructionRows();
                    RebuildPseudocode();
                }
            }
        }

        public ICommand OpenCommand { get; }
        public ICommand FindInAudioExplorerCommand { get; }

        public MusicDatEditorViewModel(IPackFileService packFileService, IStandardDialogs dialogs, IPackFileDialogs packFileDialogs, IEditorManager editorManager, IEditorDatabase editorDatabase)
        {
            _packFileService = packFileService;
            _dialogs = dialogs;
            _packFileDialogs = packFileDialogs;
            _editorManager = editorManager;
            _editorDatabase = editorDatabase;
            OpenCommand = new RelayCommand(Open);
            FindInAudioExplorerCommand = new RelayCommand<SymbolListItemViewModel>(FindInAudioExplorer, _ => IsAudioExplorerLoaded);
        }

        /// <summary>Lets a modder switch (or, from an empty tab, choose) which music script
        /// this viewer is looking at. The browser only lists .dat files in the one folder either
        /// script lives in - the sound bank .dats in audio\wwise share the extension, and the
        /// browser's own extension match would otherwise show .data files too.</summary>
        void Open()
        {
            var result = _packFileDialogs.DisplayBrowseDialog([".dat"], IsMusicScript);
            if (!result.Result)
                return;

            try
            {
                LoadFile(result.File);
            }
            catch (Exception e)
            {
                _logger.Error(e, "Failed to load music script {Name}", result.File.Name);
                _dialogs.ShowExceptionWindow(e, $"Failed to load '{result.File.Name}' as a music script.");
            }
        }

        static bool IsMusicScript(string path) =>
            IsInRestrictedFolder(path) && string.Equals(Path.GetExtension(path), ".dat", StringComparison.OrdinalIgnoreCase);

        static bool IsInRestrictedFolder(string path) =>
            path.Replace('/', '\\').StartsWith(RestrictedToFolder + "\\", StringComparison.OrdinalIgnoreCase);

        /// <summary>Opens a fresh Audio Explorer tab pre-filtered to this event name and selects
        /// the first match, if any - delegates entirely to Audio Explorer's own search/load so this
        /// editor doesn't need its own copy of the (potentially large) Wwise data. It goes through the request
        /// contract in Editors.Audio, so this plugin doesn't depend on the Audio Explorer plugin.</summary>
        void FindInAudioExplorer(SymbolListItemViewModel? item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Value))
                return;

            var eventName = item.Value;
            _editorManager.Create(AudioExplorerRequests.AudioExplorerEditor, editor => (editor as IShowsAudioEvent)?.ShowEvent(eventName));
        }

        // Audio Explorer is a separate plugin that can be turned off; its editor is only registered while it's loaded
        bool IsAudioExplorerLoaded => _editorDatabase.GetEditorInfos().Any(x => x.Id == AudioExplorerRequests.AudioExplorerEditor);

        public void LoadFile(PackFile file)
        {
            CurrentFile = file;
            DisplayName = file.Name;
            _file = MusicDatParser.Parse(file.DataSource.ReadData());
            RebuildAll();
        }

        /// <summary>Re-derives everything shown from <see cref="_file"/>, keeping the selected
        /// function by name, so switching between the two scripts keeps your place where it can.</summary>
        void RebuildAll()
        {
            if (_file == null)
                return;

            var previouslySelected = SelectedFunction?.Name;
            var functions = MusicDatDisassembler.Disassemble(_file).OrderBy(f => f.Start).ToList();
            _functionNamesByOffset = functions.ToDictionary(f => f.Start, f => f.Name);

            Functions.Clear();
            foreach (var f in functions)
                Functions.Add(new FunctionListItemViewModel(f));

            RebuildSymbolLists();

            var badCount = functions.Count(f => !f.DecodedExactly);
            StatusText = $"{Functions.Count} functions, {_file.Instructions.Count} instructions" +
                         (badCount > 0 ? $"  ({badCount} FAILED TO DECODE)" : "");

            SelectedFunction = Functions.FirstOrDefault(f => f.Name == previouslySelected) ?? Functions.FirstOrDefault();
        }

        void RebuildSymbolLists()
        {
            Triggers.Clear();
            Variables.Clear();
            StringVariables.Clear();
            StringConstants.Clear();
            Intrinsics.Clear();
            if (_file == null)
                return;

            for (var i = 0; i < _file.Triggers.Count; i++)
                Triggers.Add(new SymbolListItemViewModel(i, _file.Triggers[i].Name, _file.Triggers[i].InitialValue.ToString()));
            for (var i = 0; i < _file.Variables.Count; i++)
                Variables.Add(new SymbolListItemViewModel(i, _file.Variables[i].Name, _file.Variables[i].InitialValue.ToString("0.######")));
            for (var i = 0; i < _file.StringVariables.Count; i++)
                StringVariables.Add(new SymbolListItemViewModel(i, _file.StringVariables[i].Name, _file.StringVariables[i].InitialValue));
            for (var i = 0; i < _file.StringConstants.Count; i++)
                StringConstants.Add(new SymbolListItemViewModel(i, $"[{i}]", _file.StringConstants[i]));
            for (var i = 0; i < _file.Intrinsics.Count; i++)
                Intrinsics.Add(new SymbolListItemViewModel(i, _file.Intrinsics[i].Name, $"{_file.Intrinsics[i].ParameterCount} args"));
        }

        void RebuildInstructionRows()
        {
            Instructions.Clear();
            if (_file == null || SelectedFunction == null)
                return;

            foreach (var ins in SelectedFunction.Function.Instructions)
                Instructions.Add(new InstructionRowViewModel(ins, _file, _functionNamesByOffset));
        }

        void RebuildPseudocode()
        {
            if (_file == null || SelectedFunction == null)
            {
                Pseudocode = "";
                return;
            }
            Pseudocode = MusicDatDecompiler.ToText(_file, SelectedFunction.Function);
        }

        public void Close()
        {
        }
    }
}
