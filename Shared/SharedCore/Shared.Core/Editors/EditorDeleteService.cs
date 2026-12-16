namespace Shared.Core.Editors
{
    public class EditorDeleteService(EditFocus focus)
    {
        private readonly ILogger _logger = Logging.Create<EditorDeleteService>();

        public bool CanDelete => focus.FocusedEditor is IDeleteEditor { CanDelete: true };

        public void Delete()
        {
            if (focus.FocusedEditor is not IDeleteEditor { CanDelete: true } editor)
                return;

            _logger.Here().Information($"Deleting in editor \"{editor.DisplayName}\" ({editor.GetType().Name})");
            editor.Delete();
        }
    }
}
