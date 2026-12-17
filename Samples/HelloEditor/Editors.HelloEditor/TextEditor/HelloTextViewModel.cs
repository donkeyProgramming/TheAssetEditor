using System.Text;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Editors;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Editors.HelloEditor.TextEditor
{
    /// <summary>An editor for .hello files, which are UTF-8 text. One instance per tab: the view model is scoped, and
    /// each tab gets its own scope.</summary>
    public partial class HelloTextViewModel : ObservableObject, IFileEditor, INewFileEditor, ISaveAsEditor,
        IUndoRedoEditor, ICopyPasteEditor, IDeleteEditor, IEditMenuEditor
    {
        readonly IFileSaveService _saveService;
        readonly EditorSaveService _editorSaveService;
        readonly IStandardDialogs _dialogs;
        readonly HelloSettings _settings;
        readonly LocalizationManager _localization;
        string _savedText = string.Empty;
        // Null until the tab's view is made
        TextBox? _textBox;

        // The tab's title
        [ObservableProperty] string _displayName;
        [ObservableProperty] string _text = string.Empty;
        // The tab, closing it, and a reload after another program changed the file read this
        [ObservableProperty] bool _hasUnsavedChanges;

        // Null until a file is loaded, though IFileEditor doesn't mark it nullable
        public PackFile CurrentFile { get; private set; } = null!;
        public int WordCount => Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        public ICommand SaveCommand { get; }

        // Edit menu items that only this editor has. AE shows them below Delete
        public IReadOnlyList<EditMenuItem> EditMenuItems { get; }

        public HelloTextViewModel(IFileSaveService saveService, EditorSaveService editorSaveService, IStandardDialogs dialogs, HelloSettings settings, LocalizationManager localization)
        {
            _saveService = saveService;
            _editorSaveService = editorSaveService;
            _dialogs = dialogs;
            _settings = settings;
            _localization = localization;
            _displayName = localization.Get(EditorNames.LanguageKey(HelloPlugin.HelloTextEditor));
            SaveCommand = new RelayCommand(SaveAsMenuDoes);
            EditMenuItems = [new("MenuBar.Edit.Hello.InsertGreeting", new RelayCommand(InsertGreeting, () => _textBox != null))];
        }

        partial void OnTextChanged(string value)
        {
            HasUnsavedChanges = value != _savedText;
            OnPropertyChanged(nameof(WordCount));
        }

        // Called when the user opens a .hello file, and to reload it after another program changed it
        public void LoadFile(PackFile file)
        {
            // Read first: a file that can't be read must not become the one the open text is saved to
            _savedText = Encoding.UTF8.GetString(file.DataSource.ReadData());
            CurrentFile = file;
            DisplayName = file.Name;
            Text = _savedText;
        }

        // File > New File > Hello, which AE adds for an INewFileEditor. It opens this tab first. Save then asks where
        // the file goes.
        public bool NewFile()
        {
            Text = "Hello!";
            return true;
        }

        // Ctrl+S in the tab. As File > Save does, which asks before replacing the editable pack's own copy of a
        // file opened from another pack.
        void SaveAsMenuDoes()
        {
            if (_editorSaveService.HasActiveProjectOrPack)
                _editorSaveService.Save(this);
            else
                _dialogs.ShowDialogBox(_localization.Get("Dialog.NoEditablePack"), _localization.Get("Dialog.ErrorTitle"));
        }

        // The File menu's Save and Save All, which AE runs through ISaveEditor, so the tab needs no Save button of its own.
        // Saves into the editable pack. SaveOpenFile asks where to save when the tab has no file yet, as one opened from the
        // Editors menu, or when its file was deleted.
        public bool Save() => Store(_saveService.SaveOpenFile(CurrentFile, ".hello", Encoding.UTF8.GetBytes(Text)));

        public bool CanSaveAs => CurrentFile != null || HasUnsavedChanges;

        // The File menu's Save As, which AE offers for an ISaveAsEditor. The tab then works on the new file.
        public bool SaveAs() => Store(_saveService.SaveAs(".hello", Encoding.UTF8.GetBytes(Text)));

        // Null when the user cancelled or the save failed
        bool Store(PackFile? saved)
        {
            if (saved == null)
                return false;

            CurrentFile = saved;
            DisplayName = saved.Name;
            _savedText = Text;
            HasUnsavedChanges = false;
            return true;
        }

        // The Edit menu's items, which AE runs through the interfaces this class implements and greys out while the Can
        // properties are false. The text box already does all of these, so the view hands it over. Setting Text clears its
        // undo history, so Undo never goes back to before a file was opened.
        public void SetTextBox(TextBox textBox) => _textBox = textBox;

        public bool CanUndo => _textBox?.CanUndo == true;
        public bool CanRedo => _textBox?.CanRedo == true;
        public bool CanCopy => HasSelection;
        public bool CanPaste => _textBox != null;
        public bool CanDelete => HasSelection;
        bool HasSelection => _textBox?.SelectionLength > 0;

        public void Undo() => _textBox?.Undo();
        public void Redo() => _textBox?.Redo();
        public void Copy() => _textBox?.Copy();
        public void Paste() => _textBox?.Paste();

        public void Delete() => ReplaceSelection(string.Empty);

        // Goes where the cursor is, over any selected text
        void InsertGreeting() => ReplaceSelection(_settings.Greeting);

        // Through the text box and not Text, so that it can be undone
        void ReplaceSelection(string text)
        {
            if (_textBox == null)
                return;

            _textBox.SelectedText = text;
            _textBox.Select(_textBox.SelectionStart + _textBox.SelectionLength, 0);
        }

        public void Close() { }
    }
}
