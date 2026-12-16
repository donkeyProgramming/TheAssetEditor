namespace Shared.Core.Editors
{
    public class EditorUndoRedoService(EditFocus focus)
    {
        private readonly ILogger _logger = Logging.Create<EditorUndoRedoService>();

        private IUndoRedoEditor? CurrentEditor => focus.FocusedEditor as IUndoRedoEditor;

        public bool CanUndo => CurrentEditor?.CanUndo == true;
        public bool CanRedo => CurrentEditor?.CanRedo == true;

        public string? UndoDescription => CurrentEditor?.UndoDescription;
        public string? RedoDescription => CurrentEditor?.RedoDescription;

        public void Undo()
        {
            var editor = CurrentEditor;
            if (editor == null || !editor.CanUndo)
                return;

            _logger.Here().Information($"Undoing in editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Undo();
        }

        public void Redo()
        {
            var editor = CurrentEditor;
            if (editor == null || !editor.CanRedo)
                return;

            _logger.Here().Information($"Redoing in editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Redo();
        }
    }
}
