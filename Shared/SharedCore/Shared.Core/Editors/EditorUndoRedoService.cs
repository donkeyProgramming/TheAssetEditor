using Shared.Core.PackFiles.History;

namespace Shared.Core.Editors
{
    public class EditorUndoRedoService(EditFocus focus, FileExplorerHistory fileExplorerHistory)
    {
        private readonly ILogger _logger = Logging.Create<EditorUndoRedoService>();

        private bool IsInFileExplorer => focus.Area == EditArea.FileExplorer;
        private IUndoRedoEditor? CurrentEditor => focus.FocusedEditor as IUndoRedoEditor;

        public bool CanUndo => IsInFileExplorer ? fileExplorerHistory.CanUndo : CurrentEditor?.CanUndo == true;
        public bool CanRedo => IsInFileExplorer ? fileExplorerHistory.CanRedo : CurrentEditor?.CanRedo == true;

        public string? UndoDescription => IsInFileExplorer ? fileExplorerHistory.UndoDescription : CurrentEditor?.UndoDescription;
        public string? RedoDescription => IsInFileExplorer ? fileExplorerHistory.RedoDescription : CurrentEditor?.RedoDescription;

        public void Undo()
        {
            if (IsInFileExplorer)
            {
                fileExplorerHistory.Undo();
                return;
            }

            var editor = CurrentEditor;
            if (editor == null || !editor.CanUndo)
                return;

            _logger.Here().Information($"Undoing in editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Undo();
        }

        public void Redo()
        {
            if (IsInFileExplorer)
            {
                fileExplorerHistory.Redo();
                return;
            }

            var editor = CurrentEditor;
            if (editor == null || !editor.CanRedo)
                return;

            _logger.Here().Information($"Redoing in editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Redo();
        }
    }
}
