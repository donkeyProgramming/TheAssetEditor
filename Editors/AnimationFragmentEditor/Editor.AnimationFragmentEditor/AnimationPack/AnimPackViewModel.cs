using System.ComponentModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Editors.AnimationFragmentEditor.AnimationPack.Commands;
using Editors.AnimationFragmentEditor.AnimationPack.Converters.AnimationBinConverter;
using Editors.AnimationFragmentEditor.AnimationPack.Converters.AnimationBinWh3Converter;
using Editors.AnimationFragmentEditor.AnimationPack.Converters.AnimationFragmentConverter;
using Editors.Shared.Core.Editors.TextEditor;
using GameWorld.Core.Services;
using Shared.ByteParsing;
using Shared.Core.Editors;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.GameFormats.AnimationMeta.Parsing;
using Shared.GameFormats.AnimationPack;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes.Wh3;
using Shared.Ui.Common;

namespace Editors.AnimationFragmentEditor.AnimationPack
{
    public partial class AnimPackViewModel : NotifyPropertyChangedImpl, ISaveAsEditor, IFileEditor, IUndoRedoEditor, ICopyPasteEditor
    {
        private readonly ILogger _logger = Logging.Create<AnimPackViewModel>();
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IPackFileService _pfs;
        private readonly ISkeletonAnimationLookUpHelper _skeletonAnimationLookUpHelper;
        private readonly ApplicationSettingsService _appSettings;
        private readonly IFileSaveService _packFileSaveService;
        private readonly MetaDataFileParser _metaDataFileParser;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        string _displayName = "Animation Pack Editor";
        public string DisplayName { get => _displayName; set => SetAndNotify(ref _displayName, value); }

        PackFile _packFile;
        private bool HasOpenAnimPack => _packFile != null;

        public FilterCollection<IAnimationPackFile> AnimationPackItems { get; set; }

        SimpleTextEditorViewModel _selectedItemViewModel;
        public SimpleTextEditorViewModel SelectedItemViewModel
        {
            get => _selectedItemViewModel;
            set
            {
                if (_selectedItemViewModel != null)
                    _selectedItemViewModel.PropertyChanged -= OnTextEditorPropertyChanged;
                SetAndNotify(ref _selectedItemViewModel, value);
                if (_selectedItemViewModel != null)
                    _selectedItemViewModel.PropertyChanged += OnTextEditorPropertyChanged;
                NotifyPropertyChanged(nameof(HasUnsavedChanges));
            }
        }

        void OnTextEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            var file = AnimationPackItems.SelectedItem;
            if (e.PropertyName != nameof(SimpleTextEditorViewModel.HasUnsavedChanges) || file == null)
                return;

            if (SelectedItemViewModel.HasUnsavedChanges)
                _typedTexts[file] = SelectedItemViewModel.Text;
            else
                _typedTexts.Remove(file);
            UpdateIsChanged(file);
            NotifyPropertyChanged(nameof(HasUnsavedChanges));
        }

        public AnimPackViewModel(IUiCommandFactory uiCommandFactory, 
            IPackFileService pfs, 
            ISkeletonAnimationLookUpHelper skeletonAnimationLookUpHelper, 
            ApplicationSettingsService appSettings, 
            IFileSaveService packFileSaveService,
            MetaDataFileParser metaDataFileParser,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _uiCommandFactory = uiCommandFactory;
            _pfs = pfs;
            _skeletonAnimationLookUpHelper = skeletonAnimationLookUpHelper;
            _appSettings = appSettings;
            _packFileSaveService = packFileSaveService;
            _metaDataFileParser = metaDataFileParser;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;

            AnimationPackItems = new FilterCollection<IAnimationPackFile>(new List<IAnimationPackFile>(), OnItemSelected)
            {
                SearchFilter = (value, rx) => { return rx.Match(value.FileName).Success; }
            };

            _history = new SnapshotEditHistory<FileSelection>(CaptureSnapshot, () => new FileSelection(AnimationPackItems.PossibleValues.ToList(), AnimationPackItems.SelectedItem), ApplySnapshot);
            _history.Changed += () =>
            {
                NotifyPropertyChanged(nameof(CanUndo));
                NotifyPropertyChanged(nameof(CanRedo));
                NotifyPropertyChanged(nameof(HasUnsavedChanges));
            };
            OnItemSelected(null);
        }

        [RelayCommand] private void RenameAction() => _uiCommandFactory.Create<RenameSelectedFileCommand>(x => x.Configure(this)).Execute();
        [RelayCommand] private void RemoveAction() => _uiCommandFactory.Create<RemoveSelectedFileCommand>(x => x.Configure(this)).Execute();
        private bool HasSelectedFile => AnimationPackItems.SelectedItem != null;
        [RelayCommand(CanExecute = nameof(HasSelectedFile))] private void CopyFullPathAction() => Clipboard.SetText(AnimationPackItems.SelectedItem.FileName);
        [RelayCommand(CanExecute = nameof(HasOpenAnimPack))] private void CreateEmptyWarhammer3AnimSetFileAction() => _uiCommandFactory.Create<CreateEmptyWarhammer3AnimSetFileCommand>(x => x.Configure(this)).Execute();
        [RelayCommand] private void ExportAnimationSlotsWh3Action() => _uiCommandFactory.Create<ExportAnimationSlotCommand>().Warhammer3();
        [RelayCommand] private void ExportAnimationSlotsWh2Action() => _uiCommandFactory.Create<ExportAnimationSlotCommand>().Warhammer2();

        private sealed record FileSelection(IReadOnlyList<IAnimationPackFile> Files, IAnimationPackFile? Selected);

        // The whole AnimPack as written bytes before and after each change to it (rename, remove, new set, saving typed
        // text). Undo puts the bytes back into the same file objects, as _typedTexts finds a file's text by them.
        private readonly SnapshotEditHistory<FileSelection> _history;
        private IReadOnlyList<IAnimationPackFile> _lastRecordedFiles = [];
        private Dictionary<string, byte[]> _savedFiles = [];

        // What is typed and not saved yet. A removed file keeps its text here, in case Undo brings the file back.
        private readonly Dictionary<IAnimationPackFile, string> _typedTexts = [];

        // As Ctrl+Z in the text box does, the typing in the selected file goes first
        public bool CanUndo => CanUndoTyping || _history.CanUndo;
        public bool CanRedo => CanRedoTyping || _history.CanRedo;
        private bool CanUndoTyping => SelectedItemViewModel.TextEditor?.CanUndo == true;
        private bool CanRedoTyping => SelectedItemViewModel.TextEditor?.CanRedo == true;

        // The file may have been deleted while it was open
        string PackPath => _pfs.TryGetFullPath(_packFile) ?? _packFile.Name;

        private byte[] CaptureSnapshot() => ToBytes(AnimationPackItems.PossibleValues);

        private byte[] ToBytes(IEnumerable<IAnimationPackFile> files)
        {
            var pack = new AnimationPackFileDatabase(PackPath);
            foreach (var file in files)
                pack.AddFile(file);
            return AnimationPackSerializer.ConvertToBytes(pack);
        }

        private void ApplySnapshot(byte[] bytes, FileSelection selection)
        {
            var snapshots = AnimationPackSerializer.Load(new ByteChunk(bytes), PackPath).Files;
            foreach (var (file, snapshot) in selection.Files.Zip(snapshots))
            {
                file.FileName = snapshot.FileName;
                var content = snapshot.ToByteArray();
                if (!file.ToByteArray().AsSpan().SequenceEqual(content))
                    file.CreateFromBytes(content);
                UpdateIsChanged(file);
            }

            AnimationPackItems.SelectedItem = null;
            AnimationPackItems.UpdatePossibleValues(selection.Files);
            AnimationPackItems.SelectedItem = selection.Files.Contains(selection.Selected) ? selection.Selected : null;
            _lastRecordedFiles = selection.Files;
        }

        private void UpdateIsChanged(IAnimationPackFile file) => file.IsChanged.Value =
            _typedTexts.ContainsKey(file) || !_savedFiles.TryGetValue(file.FileName, out var saved) || !saved.AsSpan().SequenceEqual(file.ToByteArray());

        /// <summary>Records a change already made to the AnimPack's files as one undo step</summary>
        public void PackEdited(IAnimationPackFile? selectedBefore = null)
        {
            _history.RecordChange(new FileSelection(_lastRecordedFiles, selectedBefore ?? AnimationPackItems.SelectedItem));
            _lastRecordedFiles = AnimationPackItems.PossibleValues.ToList();
            NotifyPropertyChanged(nameof(HasUnsavedChanges));
        }

        [RelayCommand]
        public void Undo()
        {
            if (CanUndoTyping)
                SelectedItemViewModel.TextEditor.Undo();
            else
                _history.Undo();
        }

        [RelayCommand]
        public void Redo()
        {
            if (CanRedoTyping)
                SelectedItemViewModel.TextEditor.Redo();
            else
                _history.Redo();
        }

        private bool IsShowingText => SelectedItemViewModel.TextEditor != null && !SelectedItemViewModel.IsReadOnly;
        public bool CanCopy => IsShowingText;
        public bool CanPaste => IsShowingText;

        public void Copy() => SelectedItemViewModel.TextEditor.Copy();

        public void Paste() => SelectedItemViewModel.TextEditor.Paste();

        // Null when the file can't be shown, as saving a blank text would lose what is in it
        string? GetText(ITextConverter converter, IAnimationPackFile file)
        {
            try
            {
                return converter.GetText(file.ToByteArray());
            }
            catch (Exception e)
            {
                _logger.Here().Error(e, $"Unable to show {file.FileName} as text");
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("Dialog.UnableToOpenFile"), e.Message), _localizationManager.Get("Dialog.ErrorTitle"));
                return null;
            }
        }

        ITextConverter? CreateConverter(IAnimationPackFile? file, ErrorList problems) => file switch
        {
            AnimationFragmentFile => new AnimationFragmentFileToXmlConverter(_skeletonAnimationLookUpHelper, _appSettings.CurrentSettings.CurrentGame, problems),
            AnimationBin => new AnimationBinFileToXmlConverter(),
            AnimationBinWh3 => new AnimationBinWh3FileToXmlConverter(_skeletonAnimationLookUpHelper, _metaDataFileParser, CurrentFile, problems),
            _ => null,
        };

        void OnItemSelected(IAnimationPackFile? selectedFile)
        {
            var converter = CreateConverter(selectedFile, new ErrorList());
            var text = converter == null || selectedFile.IsUnknownFile ? null : GetText(converter, selectedFile);

            var textEditor = new SimpleTextEditorViewModel { IsReadOnly = text == null, Text = text ?? "" };
            textEditor.ResetChangeLog();
            if (text != null && _typedTexts.TryGetValue(selectedFile, out var typedText))
                textEditor.Text = typedText;

            SelectedItemViewModel = textEditor;
            SelectedItemViewModel.TextEditor?.ShowLineNumbers(true);
            SelectedItemViewModel.TextEditor?.SetSyntaxHighlighting(text == null ? "XML" : converter.GetSyntaxType());
            CopyFullPathActionCommand.NotifyCanExecuteChanged();
        }

        public void Close() { }
        public bool HasUnsavedChanges => _history.HasUnsavedChanges || FilesWithTypedText.Any();
        private IEnumerable<IAnimationPackFile> FilesWithTypedText => AnimationPackItems.PossibleValues.Where(_typedTexts.ContainsKey);

        public PackFile CurrentFile => _packFile;

        public bool Save() => Save(bytes => _packFileSaveService.SaveOpenFile(_packFile, ".animpack", bytes));

        public bool CanSaveAs => HasOpenAnimPack;

        public bool SaveAs() => Save(bytes => _packFileSaveService.SaveAs(".animpack", bytes));

        bool Save(Func<byte[], PackFile?> save)
        {
            if (!HasOpenAnimPack)
                return false;

            var problems = new ErrorList();
            var convertedFiles = ConvertTypedTexts(problems);
            if (convertedFiles == null)
                return false;

            // The files themselves change only once the AnimPack is written, as the save can still be cancelled
            var result = save(ToBytes(AnimationPackItems.PossibleValues.Select(x => convertedFiles.TryGetValue(x, out var bytes) ? new UnknownAnimFile(x.FileName, bytes) : x)));
            if (result == null)
                return false;

            _packFile = result;
            DisplayName = result.Name;
            foreach (var (file, bytes) in convertedFiles)
            {
                file.CreateFromBytes(bytes);
                _typedTexts.Remove(file);
                if (file == AnimationPackItems.SelectedItem)
                    SelectedItemViewModel.ResetChangeLog();
            }

            PackEdited();
            _history.MarkSaved();
            RememberSavedFiles();
            foreach (var file in AnimationPackItems.PossibleValues)
                file.IsChanged.Value = false;

            ShowProblems(problems);
            return true;
        }

        // The typed files' bytes, or null if one of them has an error, which the user is shown
        private Dictionary<IAnimationPackFile, byte[]>? ConvertTypedTexts(ErrorList problems)
        {
            var convertedFiles = new Dictionary<IAnimationPackFile, byte[]>();
            foreach (var file in FilesWithTypedText)
            {
                var fileProblems = new ErrorList();
                var bytes = CreateConverter(file, fileProblems).ToBytes(_typedTexts[file], file.FileName, _pfs, out var error);
                foreach (var problem in fileProblems.Errors)
                {
                    problem.ItemName = $"{Path.GetFileName(file.FileName)}: {problem.ItemName}";
                    problems.Errors.Add(problem);
                }

                if (bytes == null || error != null)
                {
                    ShowTextError(file, error, problems);
                    return null;
                }
                convertedFiles[file] = bytes;
            }

            return convertedFiles;
        }

        private void ShowTextError(IAnimationPackFile file, ITextConverter.SaveError error, ErrorList problems)
        {
            if (file != AnimationPackItems.SelectedItem)
            {
                // The list can't select a file that its filter hides
                if (!AnimationPackItems.Values.Contains(file))
                    AnimationPackItems.Filter = "";
                AnimationPackItems.SelectedItem = file;
            }

            SelectedItemViewModel.TextEditor?.HightLightText(error.ErrorLineNumber, error.ErrorPosition, error.ErrorLength);
            ShowProblems(problems);
            _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("AnimPackEditor.TextError"), file.FileName, error.Text), _localizationManager.Get("Dialog.ErrorTitle"));
        }

        private void ShowProblems(ErrorList problems)
        {
            if (problems.HasData)
                _standardDialogs.ShowErrorViewDialog("Errors", problems, false);
        }

        public void LoadFile(PackFile file)
        {
            // Throws before anything changes if it can't be read, so a save can't write the open AnimPack over it
            var animPack = AnimationPackSerializer.Load(file.DataSource.ReadDataAsChunk(), _pfs.GetFullPath(file));
            var itemNames = animPack.Files.ToList();

            _typedTexts.Clear();
            AnimationPackItems.SelectedItem = null;
            _packFile = file;
            AnimationPackItems.UpdatePossibleValues(itemNames);
            DisplayName = file.Name;
            RememberSavedFiles();
            _lastRecordedFiles = itemNames;
            _history.InitializeFromCurrent();
            CreateEmptyWarhammer3AnimSetFileActionCommand.NotifyCanExecuteChanged();
        }

        // What each file was when loaded or saved, so files that undo puts back show as unchanged
        void RememberSavedFiles()
        {
            _savedFiles = [];
            foreach (var file in AnimationPackItems.PossibleValues)
                _savedFiles[file.FileName] = file.ToByteArray();
        }
    }
}
