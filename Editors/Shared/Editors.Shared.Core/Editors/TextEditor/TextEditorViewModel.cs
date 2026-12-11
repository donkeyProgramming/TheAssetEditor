using System.Windows;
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
        public ICommand SaveCommand { get; set; }
        public ICommand OpenCommand { get; }

        string _displayName = "Text Editor";
        public string DisplayName { get => _displayName; set => SetAndNotify(ref _displayName, value); }

        // The text files the Text Editor opens; an editor for one kind of file (.anim, .bone_inv_trans_mats) opens that kind
        static readonly List<string> TextExtensions = [".xml", ".json", ".txt", ".csv", ".wsmodel", ".xml.material", ".anm.meta.xml", ".bmd.xml", ".bnk.xml", ".aproj", ".twui.xml"];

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

        ITextEditor _textEditor;
        TextConverter _converter;

        public TextEditorViewModel(IFileSaveService packFileSaveService, IPackFileService pf, TextConverter converter, IStandardDialogs dialogs, IPackFileDialogs packFileDialogs)
        {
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
            if (HasUnsavedChanges && _dialogs.ShowYesNoBox($"{DisplayName} has typing that is not saved. Open another file and lose it?", "Unsaved changes") != ShowMessageBoxResult.OK)
                return;
            var extensions = _converter is DefaultTextConverter || _packFile == null ? TextExtensions : [System.IO.Path.GetExtension(_packFile.Name)];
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
            _savedText = _converter.GetText(data);
            Text = _savedText;
        }

        public bool Save()
        {
            if (MainFile == null)
                return false; // nothing opened yet
            var path = _pf.GetFullPath(MainFile);

            var bytes = _converter.ToBytes(Text, path, _pf, out var error);
            if (bytes == null || error != null)
            {
                _textEditor.HightLightText(error.ErrorLineNumber, error.ErrorPosition, error.ErrorLength);

                if (_converter.CanSaveOnError())
                {
                    if (MessageBox.Show(error.Text + "\n\nThis means that the file might not work!\nSave anyway?", "Error", MessageBoxButton.YesNo) == MessageBoxResult.No)
                        return false;
                }
                else
                {
                    MessageBox.Show(error.Text, "Error");
                    return false;
                }
            }

            var res = _packFileSaveService.Save(path, bytes, false);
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
