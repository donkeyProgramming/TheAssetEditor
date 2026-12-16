namespace Shared.Core.Editors
{
    public class EditorCopyPasteService(EditFocus focus)
    {
        private readonly ILogger _logger = Logging.Create<EditorCopyPasteService>();

        public bool CanCopy => focus.FocusedEditor is ICopyPasteEditor { CanCopy: true };

        public bool CanPaste => focus.FocusedEditor is ICopyPasteEditor { CanPaste: true };

        public void Copy()
        {
            if (focus.FocusedEditor is not ICopyPasteEditor { CanCopy: true } editor)
                return;

            _logger.Here().Information($"Copying from editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Copy();
        }

        public void Paste()
        {
            if (focus.FocusedEditor is not ICopyPasteEditor { CanPaste: true } editor)
                return;

            _logger.Here().Information($"Pasting into editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Paste();
        }
    }
}
