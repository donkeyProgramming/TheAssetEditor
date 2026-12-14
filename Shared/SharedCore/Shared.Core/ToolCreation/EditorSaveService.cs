namespace Shared.Core.ToolCreation
{
    /// <summary>Saves an editor through its <see cref="ISaveableEditor.Save"/>, as the File menu and the tab's context menu
    /// do. The editor asks the user what it has to and shows its own errors.</summary>
    public class EditorSaveService(IEditorManager editorManager)
    {
        private readonly ILogger _logger = Logging.Create<EditorSaveService>();

        /// <summary>The selected tab, or null when there is none.</summary>
        public IEditorInterface? CurrentEditor
        {
            get
            {
                var editors = editorManager.GetAllEditors();
                var index = editorManager.GetCurrentEditor();
                return index >= 0 && index < editors.Count ? editors[index] : null;
            }
        }

        public bool IsSaveable(IEditorInterface? editor) => editor is ISaveableEditor;

        public bool HasUnsavedChanges(IEditorInterface? editor) => editor is ISaveableEditor { HasUnsavedChanges: true };

        /// <summary>True when the editor saved; false when it can't be saved, the user cancelled or the save failed.</summary>
        public bool Save(IEditorInterface editor)
        {
            if (editor is not ISaveableEditor saveable)
                return false;

            _logger.Here().Information($"Saving editor '{editor.DisplayName}' ({editor.GetType().Name})");
            return saveable.Save();
        }

        /// <summary>As <see cref="Save"/>, for the selected tab. False when there is none.</summary>
        public bool SaveCurrentEditor() => CurrentEditor is { } editor && Save(editor);

        public bool CanSaveAs(IEditorInterface? editor) => editor is ISaveAsEditor;

        /// <summary>True when the editor saved; false when it has no Save As, the user cancelled or the save failed.</summary>
        public bool SaveAs(IEditorInterface editor)
        {
            if (editor is not ISaveAsEditor saveAs)
                return false;

            _logger.Here().Information($"Saving editor '{editor.DisplayName}' ({editor.GetType().Name}) as a new file");
            return saveAs.SaveAs();
        }

        /// <summary>As <see cref="SaveAs"/>, for the selected tab. False when there is none.</summary>
        public bool SaveCurrentEditorAs() => CurrentEditor is { } editor && SaveAs(editor);

        /// <summary>The open tabs with unsaved changes, in tab order.</summary>
        public List<IEditorInterface> EditorsWithUnsavedChanges => editorManager.GetAllEditors().Where(HasUnsavedChanges).ToList();

        /// <summary>Saves every tab with unsaved changes. One that is cancelled or fails doesn't stop the rest: the
        /// editor shows its own error.</summary>
        public void SaveAllEditors()
        {
            foreach (var editor in EditorsWithUnsavedChanges)
                Save(editor);
        }
    }
}
