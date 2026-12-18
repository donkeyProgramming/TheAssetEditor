namespace Shared.Core.Editors
{
    /// <summary>Starts new files in the editors that can make them (<see cref="INewFileEditor"/>), as File > New File
    /// does.</summary>
    public class EditorNewFileService(IEditorManager editorManager, IEditorDatabase editorDatabase)
    {
        private readonly ILogger _logger = Logging.Create<EditorNewFileService>();

        public List<EditorInfo> Editors => editorDatabase.GetEditorInfos().Where(x => typeof(INewFileEditor).IsAssignableFrom(x.ViewModel)).ToList();

        /// <summary>Opens the editor in a new tab with a new file, so no open file is replaced. When the user cancels, the
        /// tab closes again and the one they were on is selected.</summary>
        public void NewFile(EditorId editorId)
        {
            var previousEditor = editorManager.GetCurrentEditor();
            var editor = (INewFileEditor)editorManager.Create(editorId);

            _logger.Here().Information($"Starting a new file in {editor.GetType().Name}");
            var isCreated = false;
            try
            {
                isCreated = editor.NewFile();
            }
            finally
            {
                if (!isCreated)
                {
                    editorManager.CloseEditor(editor);
                    if (previousEditor != null)
                        editorManager.SetEditorAsCurrent(previousEditor);
                }
            }
        }
    }
}
