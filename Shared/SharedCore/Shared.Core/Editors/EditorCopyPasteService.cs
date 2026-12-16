namespace Shared.Core.Editors
{
    public class EditorCopyPasteService(IEditorManager editorManager)
    {
        private readonly ILogger _logger = Logging.Create<EditorCopyPasteService>();

        public bool CanCopy => editorManager.GetCurrentEditor() is ICopyPasteEditor { CanCopy: true };

        public bool CanPaste => editorManager.GetCurrentEditor() is ICopyPasteEditor { CanPaste: true };

        public void Copy()
        {
            if (editorManager.GetCurrentEditor() is not ICopyPasteEditor { CanCopy: true } editor)
                return;

            _logger.Here().Information($"Copying from editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Copy();
        }

        public void Paste()
        {
            if (editorManager.GetCurrentEditor() is not ICopyPasteEditor { CanPaste: true } editor)
                return;

            _logger.Here().Information($"Pasting into editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Paste();
        }
    }
}
