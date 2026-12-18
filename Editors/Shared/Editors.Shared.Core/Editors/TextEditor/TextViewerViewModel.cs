using Shared.Core.Editors;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Models;

namespace Editors.Shared.Core.Editors.TextEditor
{
    /// <summary>Shows a file as text that can't be edited.</summary>
    public class TextViewerViewModel<TextConverter> : NotifyPropertyChangedImpl, ITextEditorViewModel, IFileEditor, ICopyPasteEditor
        where TextConverter : IReadOnlyTextConverter
    {
        protected TextConverter Converter { get; }
        protected ITextEditor TextEditor { get; private set; }

        string _displayName = "Text Viewer";
        public string DisplayName { get => _displayName; set => SetAndNotify(ref _displayName, value); }

        string _text;
        public string Text
        {
            get => _text;
            set
            {
                SetAndNotify(ref _text, value);
                OnTextChanged();
            }
        }

        public PackFile CurrentFile { get; private set; }

        protected virtual bool IsReadOnly => true;

        public bool CanCopy => TextEditor != null && CurrentFile != null;
        public bool CanPaste => TextEditor != null && !IsReadOnly;

        public TextViewerViewModel(TextConverter converter)
        {
            Converter = converter;
        }

        protected virtual void OnTextChanged() { }

        public void Copy() => TextEditor?.Copy();

        public void Paste() => TextEditor?.Paste();

        public void SetEditor(ITextEditor theEditor)
        {
            TextEditor = theEditor;
            TextEditor.SetReadOnly(IsReadOnly);
            TextEditor.ClearUndoStack();
            TextEditor.ShowLineNumbers(Converter.ShouldShowLineNumbers());
            TextEditor.SetSyntaxHighlighting(Converter.GetSyntaxType());
        }

        public virtual void LoadFile(PackFile file)
        {
            // Read first: a file that can't be read must not become the one the open text is saved to
            var text = Converter.GetText(file.DataSource.ReadData());
            CurrentFile = file;
            DisplayName = file.Name;
            Text = text;
            TextEditor?.SetReadOnly(IsReadOnly);
        }

        public void Close()
        {
        }
    }
}
