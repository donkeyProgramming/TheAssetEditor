using System.ComponentModel;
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
    public partial class AnimPackViewModel : NotifyPropertyChangedImpl, ISaveEditor, IFileEditor, IUndoRedoEditor
    {
        private readonly ILogger _logger = Logging.Create<AnimPackViewModel>();
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IPackFileService _pfs;
        private readonly ISkeletonAnimationLookUpHelper _skeletonAnimationLookUpHelper;
        private ITextConverter? _activeConverter;
        private readonly ApplicationSettingsService _appSettings;
        private readonly IFileSaveService _packFileSaveService;
        private readonly MetaDataFileParser _metaDataFileParser;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly IStandardDialogs _standardDialogs;
        private readonly UnsavedChangesGuard _unsavedChanges;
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
            if (e.PropertyName == nameof(SimpleTextEditorViewModel.HasUnsavedChanges))
                NotifyPropertyChanged(nameof(HasUnsavedChanges));
        }

        public AnimPackViewModel(IUiCommandFactory uiCommandFactory, 
            IPackFileService pfs, 
            ISkeletonAnimationLookUpHelper skeletonAnimationLookUpHelper, 
            ApplicationSettingsService appSettings, 
            IFileSaveService packFileSaveService,
            MetaDataFileParser metaDataFileParser,
            IPackFileDialogs packFileDialogs,
            IStandardDialogs standardDialogs,
            UnsavedChangesGuard unsavedChanges,
            LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _unsavedChanges = unsavedChanges;
            _localizationManager = localizationManager;
            _packFileDialogs = packFileDialogs;
            _uiCommandFactory = uiCommandFactory;
            _pfs = pfs;
            _skeletonAnimationLookUpHelper = skeletonAnimationLookUpHelper;
            _appSettings = appSettings;
            _packFileSaveService = packFileSaveService;
            _metaDataFileParser = metaDataFileParser;
            AnimationPackItems = new FilterCollection<IAnimationPackFile>(new List<IAnimationPackFile>(), OnItemSelected, BeforeItemSelected)
            {
                SearchFilter = (value, rx) => { return rx.Match(value.FileName).Success; }
            };

            _history = new SnapshotEditHistory<int>(CaptureSnapshot, () => AnimationPackItems.SelectedItem == null ? -1 : AnimationPackItems.PossibleValues.IndexOf(AnimationPackItems.SelectedItem), ApplySnapshot);
            _history.Changed += () =>
            {
                NotifyPropertyChanged(nameof(CanUndo));
                NotifyPropertyChanged(nameof(CanRedo));
                NotifyPropertyChanged(nameof(HasUnsavedChanges));
            };
        }

        [RelayCommand] private void RenameAction() => _uiCommandFactory.Create<RenameSelectedFileCommand>(x => x.Configure(this)).Execute();
        [RelayCommand] private void RemoveAction() => _uiCommandFactory.Create<RemoveSelectedFileCommand>(x => x.Configure(this)).Execute();
        [RelayCommand] private void CopyFullPathAction() => Clipboard.SetText(AnimationPackItems.SelectedItem.FileName);
        [RelayCommand(CanExecute = nameof(HasOpenAnimPack))] private void CreateEmptyWarhammer3AnimSetFileAction() => _uiCommandFactory.Create<CreateEmptyWarhammer3AnimSetFileCommand>(x => x.Configure(this)).Execute();
        [RelayCommand] private void ExportAnimationSlotsWh3Action() => _uiCommandFactory.Create<ExportAnimationSlotCommand>().Warhammer3();
        [RelayCommand] private void ExportAnimationSlotsWh2Action() => _uiCommandFactory.Create<ExportAnimationSlotCommand>().Warhammer2();

        [RelayCommand] private void SaveAction() => Save();

        // An .animpack picked from the loaded packs, the way a tab opened from the Editors menu gets one
        [RelayCommand]
        private void OpenAction()
        {
            if (!_unsavedChanges.MayReplace(this))
                return;
            var result = _packFileDialogs.DisplayBrowseDialog([".animpack"]);
            if (result.Result && result.File != null)
                LoadFile(result.File);
        }

        // The whole AnimPack as written bytes before and after each change to it (applying a file's text, rename,
        // remove, new set); the selection is the selected file's index. Text typed in the selected file has the text
        // editor's own undo until it is applied.
        readonly SnapshotEditHistory<int> _history;
        Dictionary<string, byte[]> _savedFiles = [];
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;

        // The file may have been deleted while it was open
        string PackPath => _pfs.TryGetFullPath(_packFile) ?? _packFile.Name;

        AnimationPackFileDatabase BuildPack()
        {
            var pack = new AnimationPackFileDatabase(PackPath);
            foreach (var file in AnimationPackItems.PossibleValues)
                pack.AddFile(file);
            return pack;
        }

        byte[] CaptureSnapshot() => AnimationPackSerializer.ConvertToBytes(BuildPack());

        void ApplySnapshot(byte[] bytes, int selectedIndex)
        {
            SelectedItemViewModel?.ResetChangeLog();
            var animPack = AnimationPackSerializer.Load(new ByteChunk(bytes), PackPath);
            var files = animPack.Files.ToList();
            foreach (var file in files)
                file.IsChanged.Value = !_savedFiles.TryGetValue(file.FileName, out var saved) || !saved.AsSpan().SequenceEqual(file.ToByteArray());
            AnimationPackItems.UpdatePossibleValues(files);
            AnimationPackItems.SelectedItem = selectedIndex >= 0 && selectedIndex < files.Count ? files[selectedIndex] : null;
        }

        /// <summary>Records a change already made to the AnimPack's files as one undo step</summary>
        public void PackEdited(int? selectedIndexBefore = null)
        {
            if (selectedIndexBefore is int index)
                _history.RecordChange(index);
            else
                _history.RecordChange();
            NotifyPropertyChanged(nameof(HasUnsavedChanges));
        }

        bool ConfirmDropTypedText() =>
            SelectedItemViewModel == null || !SelectedItemViewModel.HasUnsavedChanges ||
            _standardDialogs.ShowYesNoBox(_localizationManager.Get("AnimPackEditor.LoseTypedText"), _localizationManager.Get("EditorManager.UnsavedChangesTitle")) == ShowMessageBoxResult.OK;

        [RelayCommand]
        public void Undo()
        {
            if (_history.CanUndo && ConfirmDropTypedText())
                _history.Undo();
        }

        [RelayCommand]
        public void Redo()
        {
            if (_history.CanRedo && ConfirmDropTypedText())
                _history.Redo();
        }

        bool BeforeItemSelected(IAnimationPackFile item) => ConfirmDropTypedText();

        string GetText(ITextConverter converter, IAnimationPackFile file)
        {
            try
            {
                return converter.GetText(file.ToByteArray());
            }
            catch (Exception e)
            {
                _logger.Here().Error(e, $"Unable to show {file.FileName} as text");
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("Dialog.UnableToOpenFile"), e.Message), _localizationManager.Get("Dialog.ErrorTitle"));
                return "";
            }
        }

        void OnItemSelected(IAnimationPackFile seletedFile)
        {
            _activeConverter = null;
            if (seletedFile is AnimationFragmentFile typedFragment)
                _activeConverter = new AnimationFragmentFileToXmlConverter(_skeletonAnimationLookUpHelper, _appSettings.CurrentSettings.CurrentGame);
            else if (seletedFile is AnimationBin typedBin)
                _activeConverter = new AnimationBinFileToXmlConverter();
            else if (seletedFile is AnimationBinWh3 wh3Bin)
                _activeConverter = new AnimationBinWh3FileToXmlConverter(_skeletonAnimationLookUpHelper, _metaDataFileParser, CurrentFile);

            if (seletedFile == null || _activeConverter == null || seletedFile.IsUnknownFile)
            {
                SelectedItemViewModel = new SimpleTextEditorViewModel();
                SelectedItemViewModel.SaveCommand = null;
                SelectedItemViewModel.TextEditor?.ShowLineNumbers(true);
                SelectedItemViewModel.TextEditor?.SetSyntaxHighlighting("XML");
                SelectedItemViewModel.Text = "";
                SelectedItemViewModel.ResetChangeLog();
            }
            else
            {
                SelectedItemViewModel = new SimpleTextEditorViewModel();
                SelectedItemViewModel.SaveCommand = new RelayCommand(() => SaveActiveFile());
                SelectedItemViewModel.TextEditor?.ShowLineNumbers(true);
                SelectedItemViewModel.TextEditor?.SetSyntaxHighlighting(_activeConverter.GetSyntaxType());
                SelectedItemViewModel.Text = GetText(_activeConverter, seletedFile);
                SelectedItemViewModel.ResetChangeLog();
            }

        }
        public void Close() { }
        // Text typed in the selected file but not yet applied counts too, so closing or reloading asks first
        public bool HasUnsavedChanges => _history.HasUnsavedChanges || SelectedItemViewModel?.HasUnsavedChanges == true;

        public PackFile CurrentFile => _packFile;

 
        public bool SaveActiveFile()
        {
            if (_packFile == null)
            {
                _standardDialogs.ShowDialogBox(_localizationManager.Get("AnimPackEditor.NoFileOpen"), _localizationManager.Get("Dialog.ErrorTitle"));
                return false;
            }
      
            var fileName = AnimationPackItems.SelectedItem.FileName;
            var bytes = _activeConverter.ToBytes(SelectedItemViewModel.Text, fileName, _pfs, out var error);

            if (bytes == null || error != null)
            {
                SelectedItemViewModel.TextEditor.HightLightText(error.ErrorLineNumber, error.ErrorPosition, error.ErrorLength);
                _standardDialogs.ShowDialogBox(error.Text, _localizationManager.Get("Dialog.ErrorTitle"));
                return false;
            }

            var seletedFile = AnimationPackItems.SelectedItem;
            seletedFile.CreateFromBytes(bytes);
            seletedFile.IsChanged.Value = true;

            SelectedItemViewModel.ResetChangeLog();
            PackEdited();

            return true;
        }


        public bool Save()
        {
            if (_packFile == null)
            {
                _standardDialogs.ShowDialogBox(_localizationManager.Get("AnimPackEditor.NoFileOpen"), _localizationManager.Get("Dialog.ErrorTitle"));
                return false;
            }

            if (SelectedItemViewModel != null && SelectedItemViewModel.HasUnsavedChanges)
            {
                if (_standardDialogs.ShowYesNoBox(_localizationManager.Get("AnimPackEditor.SaveWithoutTypedText"), _localizationManager.Get("EditorManager.UnsavedChangesTitle")) != ShowMessageBoxResult.OK)
                    return false;
            }

            var newAnimPack = BuildPack();

            var result = _packFileSaveService.SaveOpenFile(_packFile, ".animpack", AnimationPackSerializer.ConvertToBytes(newAnimPack));
            if (result == null)
                return false;

            _packFile = result;
            DisplayName = PackPath;
            _history.MarkSaved();
            RememberSavedFiles();
            foreach (var file in AnimationPackItems.PossibleValues)
                file.IsChanged.Value = false;

            return true;
        }


        public void LoadFile(PackFile file)
        {
            // Throws before anything changes if it can't be read, so a save can't write the open AnimPack over it
            var animPack = AnimationPackSerializer.Load(file.DataSource.ReadDataAsChunk(), _pfs.GetFullPath(file));
            var itemNames = animPack.Files.ToList();

            SelectedItemViewModel?.ResetChangeLog();
            AnimationPackItems.SelectedItem = null;
            _packFile = file;
            AnimationPackItems.UpdatePossibleValues(itemNames);
            DisplayName = animPack.FileName;
            RememberSavedFiles();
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
