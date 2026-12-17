using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Editors;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Editors.Shared.Core.Editors.TextEditor
{
    public interface ITextEditorViewModel
    {
        void SetEditor(ITextEditor theEditor);
    }

    public class TextEditorViewModel<TextConverter> : TextViewerViewModel<TextConverter>, ISaveAsEditor, IUndoRedoEditor
        where TextConverter : ITextConverter
    {
        private readonly IFileSaveService _packFileSaveService;
        private readonly IPackFileService _packFileService;
        private readonly IStandardDialogs _dialogs;
        private readonly LocalizationManager _localizationManager;

        // The text as last loaded or saved, so the tab, closing it, and a reload after another program changed the
        // file know whether there is typing that would be lost
        string _savedText;
        bool _hasUnsavedChanges;
        public bool HasUnsavedChanges { get => _hasUnsavedChanges; private set => SetAndNotify(ref _hasUnsavedChanges, value); }

        // The history is the text box's own, as Ctrl+Z in it uses
        public bool CanUndo => TextEditor != null && TextEditor.CanUndo;
        public bool CanRedo => TextEditor != null && TextEditor.CanRedo;

        // A tab opened from the Editors menu has no file to save typing to
        protected override bool IsReadOnly => CurrentFile == null;

        public TextEditorViewModel(TextConverter converter, IFileSaveService packFileSaveService, IPackFileService packFileService, IStandardDialogs dialogs, LocalizationManager localizationManager)
            : base(converter)
        {
            _packFileSaveService = packFileSaveService;
            _packFileService = packFileService;
            _dialogs = dialogs;
            _localizationManager = localizationManager;

            DisplayName = "Text Editor";
        }

        public void Undo() => TextEditor?.Undo();

        public void Redo() => TextEditor?.Redo();

        protected override void OnTextChanged() => HasUnsavedChanges = Text != _savedText;

        public override void LoadFile(PackFile file)
        {
            base.LoadFile(file);
            _savedText = Text;
            HasUnsavedChanges = false;
        }

        public bool Save() => Save((extension, bytes) => _packFileSaveService.SaveOpenFile(CurrentFile, extension, bytes));

        public bool CanSaveAs => CurrentFile != null;

        public bool SaveAs() => Save(_packFileSaveService.SaveAs);

        bool Save(Func<string, byte[], PackFile> save)
        {
            if (CurrentFile == null)
                return false; // nothing opened yet
            var path = _packFileService.TryGetFullPath(CurrentFile) ?? CurrentFile.Name;

            var bytes = Converter.ToBytes(Text, path, _packFileService, out var error);
            if (bytes == null || error != null)
            {
                TextEditor?.HightLightText(error.ErrorLineNumber, error.ErrorPosition, error.ErrorLength);

                if (Converter.CanSaveOnError())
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

            var file = save(GetExtension(CurrentFile.Name), bytes);
            if (file != null)
                LoadFile(file);
            return file != null;
        }

        // All of it, for the files with a longer one, such as .xml.material
        static string GetExtension(string fileName) =>
            DefaultTextConverter.Extensions.Where(x => fileName.EndsWith(x, StringComparison.OrdinalIgnoreCase)).MaxBy(x => x.Length) ?? Path.GetExtension(fileName);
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
                HasUnsavedChanges = _text != _savedText;
            }
        }

        // The text at the last ResetChangeLog
        string _savedText;
        bool _hasUnsavedChanges;
        public bool HasUnsavedChanges { get => _hasUnsavedChanges; private set => SetAndNotify(ref _hasUnsavedChanges, value); }

        public ITextEditor TextEditor { get; private set; }

        public bool IsReadOnly { get; init; }

        public SimpleTextEditorViewModel()
        {
            SaveCommand = new RelayCommand(() => Save());
        }

        public bool Save() { return true; }

        public void SetEditor(ITextEditor theEditor)
        {
            TextEditor = theEditor;
            TextEditor.SetReadOnly(IsReadOnly);
            TextEditor.ClearUndoStack();
        }

        public void ResetChangeLog()
        {
            _savedText = _text;
            HasUnsavedChanges = false;
            TextEditor?.ClearUndoStack();
        }
    }
}
