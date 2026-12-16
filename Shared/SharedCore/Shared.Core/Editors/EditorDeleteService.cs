namespace Shared.Core.Editors
{
    public class EditorDeleteService(IEditorManager editorManager)
    {
        private readonly ILogger _logger = Logging.Create<EditorDeleteService>();

        public bool CanDelete => editorManager.GetCurrentEditor() is IDeleteEditor { CanDelete: true };

        public void Delete()
        {
            if (editorManager.GetCurrentEditor() is not IDeleteEditor { CanDelete: true } editor)
                return;

            _logger.Here().Information($"Deleting in editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Delete();
        }
    }
}
