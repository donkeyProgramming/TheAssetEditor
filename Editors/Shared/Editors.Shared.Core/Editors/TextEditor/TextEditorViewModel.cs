using System.Windows.Input;
using Editors.Shared.Core.Editors.TextEditor;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.ToolCreation;

namespace Editors.Shared.Core.Editors.TextEditor
{
    public interface ITextEditorViewModel
    {
        void SetEditor(ITextEditor theEditor);
    }

    public class TextEditorViewModel<TextConverter> : NotifyPropertyChangedImpl, ITextEditorViewModel, IEditorInterface, IFileEditor, ISaveableEditor
        where TextConverter : ITextConverter
    {
        private readonly ILogger _logger = Logging.Create<TextEditorViewModel<TextConverter>>();

        public ICommand SaveCommand { get; set; }
        public ICommand OpenCommand { get; }

        string _displayName = "Text Editor";
        public string DisplayName { get => _displayName; set => SetAndNotify(ref _displayName, value); }

        string _text;
        public string Text
        {
            get => _text;
            set
            {
                SetAndNotify(ref _text, value);
                HasUnsavedChanges = _text != _savedText;
            }
        }

        // The text as last loaded or saved, so the tab, closing it, and a reload after another program changed the
        // file know whether there is typing that would be lost
        string _savedText;
        bool _hasUnsavedChanges;
        public bool HasUnsavedChanges { get => _hasUnsavedChanges; set => SetAndNotify(ref _hasUnsavedChanges, value); }

        PackFile _packFile;
        private readonly IFileSaveService _packFileSaveService;
        private readonly IPackFileService _pf;
        private readonly LocalizationManager _localizationManager;

        ITextEditor _textEditor;
        TextConverter _converter;

        public TextEditorViewModel(IFileSaveService packFileSaveService, IPackFileService pf, TextConverter converter, IStandardDialogs dialogs, IPackFileDialogs packFileDialogs, LocalizationManager localizationManager)
        {
            _localizationManager = localizationManager;
            _converter = converter;

            _packFileSaveService = packFileSaveService;
            _pf = pf;
            _dialogs = dialogs;
            _packFileDialogs = packFileDialogs;
            SaveCommand = new RelayCommand(() => Save());
            OpenCommand = new RelayCommand(Open);
        }

        readonly IStandardDialogs _dialogs;
        readonly IPackFileDialogs _packFileDialogs;

        // A file picked from the loaded packs, the way a tab opened from the Tools menu gets one
        void Open()
        {
            if (HasUnsavedChanges && _dialogs.ShowYesNoBox(string.Format(_localizationManager.Get("TextEditor.OpenAndLoseText"), DisplayName), _localizationManager.Get("EditorManager.UnsavedChangesTitle")) != ShowMessageBoxResult.OK)
                return;
            var extensions = _converter is DefaultTextConverter || _packFile == null ? DefaultTextConverter.Extensions.ToList() : [System.IO.Path.GetExtension(_packFile.Name)];
            var result = _packFileDialogs.DisplayBrowseDialog(extensions);
            if (result.Result && result.File != null)
            {
                LoadFile(result.File);
                _textEditor?.ClearUndoStack();
            }
        }

        public void SetEditor(ITextEditor theEditor)
        {
            _textEditor = theEditor;
            _textEditor.ClearUndoStack();
            _textEditor.ShowLineNumbers(_converter.ShouldShowLineNumbers());
            _textEditor.SetSyntaxHighlighting(_converter.GetSyntaxType());
        }

        public PackFile MainFile
        {
            get => _packFile;
            set
            {
                _packFile = value;
                SetCurrentPackFile(_packFile);
            }
        }

        public void LoadFile(PackFile file)
        {
            _packFile = file;
            SetCurrentPackFile(_packFile);
        }
        public PackFile CurrentFile => _packFile;


        void SetCurrentPackFile(PackFile packedFile)
        {
            var file = packedFile;
            DisplayName = file.Name;

            var data = file.DataSource.ReadData();
            try
            {
                _savedText = _converter.GetText(data);
            }
            catch (Exception e)
            {
                _logger.Here().Error(e, $"Unable to show {file.Name} as text");
                _dialogs.ShowDialogBox(string.Format(_localizationManager.Get("Dialog.UnableToOpenFile"), e.Message), _localizationManager.Get("Dialog.ErrorTitle"));
                _savedText = "";
            }
            Text = _savedText;
        }

        public bool Save()
        {
            if (MainFile == null)
                return false; // nothing opened yet
            var path = _pf.TryGetFullPath(MainFile) ?? MainFile.Name;

            var bytes = _converter.ToBytes(Text, path, _pf, out var error);
            if (bytes == null || error != null)
            {
                _textEditor.HightLightText(error.ErrorLineNumber, error.ErrorPosition, error.ErrorLength);

                if (_converter.CanSaveOnError())
                {
                    if (_dialogs.ShowYesNoBox(string.Format(_localizationManager.Get("TextEditor.SaveWithError"), error.Text), _localizationManager.Get("Dialog.ErrorTitle")) != ShowMessageBoxResult.OK)
                        return false;
                }
                else
                {
                    _dialogs.ShowDialogBox(error.Text, _localizationManager.Get("Dialog.ErrorTitle"));
                    return false;
                }
            }

            var res = _packFileSaveService.SaveOpenFile(MainFile, System.IO.Path.GetExtension(MainFile.Name), bytes);
            if (res != null)
                MainFile = res;
            return res != null;
        }

        public void Close()
        {
        }
    }


    public class SimpleTextEditorViewModel : NotifyPropertyChangedImpl, ITextEditorViewModel
    {
        ICommand _saveCommand;
        public ICommand SaveCommand { get => _saveCommand; set => SetAndNotify(ref _saveCommand, value); }

        string _text;
        public string Text
        {
            get => _text;
            set
            {
                SetAndNotify(ref _text, value);
                _textChanged = true;
            }
        }

        bool _textChanged = false;
        public ITextEditor TextEditor { get; private set; }

        public SimpleTextEditorViewModel()
        {
            SaveCommand = new RelayCommand(() => Save());
        }

        public bool Save() { return true; }

        public void SetEditor(ITextEditor theEditor)
        {
            TextEditor = theEditor;
            TextEditor.ClearUndoStack();
        }

        public bool HasUnsavedChanges()
        {
            return _textChanged;
        }

        public void ResetChangeLog()
        {
            _textChanged = false;
            TextEditor?.ClearUndoStack();
        }
    }
}
