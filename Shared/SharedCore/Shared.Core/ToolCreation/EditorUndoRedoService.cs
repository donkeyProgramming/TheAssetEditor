namespace Shared.Core.ToolCreation
{
    /// <summary>Undoes and redoes in the selected tab through its <see cref="IUndoRedoEditor"/>, as the Edit menu does. Each
    /// editor keeps its own history.</summary>
    public class EditorUndoRedoService(IEditorManager editorManager)
    {
        private readonly ILogger _logger = Logging.Create<EditorUndoRedoService>();

        /// <summary>False when there is no tab, or its editor has no undo.</summary>
        public bool CanUndo => editorManager.GetSelectedEditor() is IUndoRedoEditor { CanUndo: true };

        /// <summary>As <see cref="CanUndo"/>, for Redo.</summary>
        public bool CanRedo => editorManager.GetSelectedEditor() is IUndoRedoEditor { CanRedo: true };

        public void Undo()
        {
            if (editorManager.GetSelectedEditor() is not { } editor || editor is not IUndoRedoEditor { CanUndo: true } undoRedoEditor)
                return;

            _logger.Here().Information($"Undoing in editor '{editor.DisplayName}' ({editor.GetType().Name})");
            undoRedoEditor.Undo();
        }

        public void Redo()
        {
            if (editorManager.GetSelectedEditor() is not { } editor || editor is not IUndoRedoEditor { CanRedo: true } undoRedoEditor)
                return;

            _logger.Here().Information($"Redoing in editor '{editor.DisplayName}' ({editor.GetType().Name})");
            undoRedoEditor.Redo();
        }
    }
}
