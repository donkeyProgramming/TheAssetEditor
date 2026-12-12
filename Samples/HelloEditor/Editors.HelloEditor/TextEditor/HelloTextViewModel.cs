using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace Editors.HelloEditor.TextEditor
{
    /// <summary>An editor for .hello files, which are UTF-8 text. One instance per tab: the view model is scoped, and
    /// each tab gets its own scope.</summary>
    public partial class HelloTextViewModel : ObservableObject, IEditorInterface, IFileEditor, ISaveableEditor
    {
        readonly IFileSaveService _saveService;
        string _savedText = string.Empty;

        // The tab's title
        [ObservableProperty] string _displayName;
        [ObservableProperty] string _text = string.Empty;
        // The tab, closing it, and a reload after another program changed the file read this
        [ObservableProperty] bool _hasUnsavedChanges;

        // Null until a file is loaded, though IFileEditor doesn't mark it nullable
        public PackFile CurrentFile { get; private set; } = null!;
        public int WordCount => Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        public ICommand SaveCommand { get; }

        public HelloTextViewModel(IFileSaveService saveService, LocalizationManager localization)
        {
            _saveService = saveService;
            _displayName = localization.Get(EditorNames.LanguageKey(HelloPlugin.HelloTextEditor));
            SaveCommand = new RelayCommand(() => Save());
        }

        partial void OnTextChanged(string value)
        {
            HasUnsavedChanges = value != _savedText;
            OnPropertyChanged(nameof(WordCount));
        }

        // Called when the user opens a .hello file, and to reload it after another program changed it
        public void LoadFile(PackFile file)
        {
            CurrentFile = file;
            DisplayName = file.Name;
            _savedText = Encoding.UTF8.GetString(file.DataSource.ReadData());
            Text = _savedText;
        }

        // Saves into the editable pack. SaveOpenFile asks where to save when the tab has no file yet, as one opened from
        // the Tools menu, or when its file was deleted.
        public bool Save()
        {
            var saved = _saveService.SaveOpenFile(CurrentFile, ".hello", Encoding.UTF8.GetBytes(Text));
            if (saved == null)
                return false;

            CurrentFile = saved;
            DisplayName = saved.Name;
            _savedText = Text;
            HasUnsavedChanges = false;
            return true;
        }

        public void Close() { }
    }
}
