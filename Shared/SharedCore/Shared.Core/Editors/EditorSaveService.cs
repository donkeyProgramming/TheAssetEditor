namespace Shared.Core.Editors
{
    /// <summary>Saves an editor through its <see cref="ISaveEditor.Save"/>, as the File menu and the tab's context menu
    /// do. The editor asks the user what it has to and shows its own errors.</summary>
    public class EditorSaveService(IEditorManager editorManager)
    {
        private readonly ILogger _logger = Logging.Create<EditorSaveService>();

        /// <summary>The selected tab, or null when there is none.</summary>
        public IEditor? CurrentEditor => editorManager.GetCurrentEditor();

        public bool IsSaveable(IEditor? editor) => editor is ISaveEditor;

        public bool HasUnsavedChanges(IEditor? editor) => editor is ISaveEditor { HasUnsavedChanges: true };

        /// <summary>True when the editor saved; false when it can't be saved, the user cancelled or the save failed.</summary>
        public bool Save(IEditor editor)
        {
            if (editor is not ISaveEditor saveable)
                return false;

            _logger.Here().Information($"Saving editor '{editor.DisplayName}' ({editor.GetType().Name})");
            return saveable.Save();
        }

        /// <summary>As <see cref="Save"/>, for the selected tab. False when there is none.</summary>
        public bool SaveCurrentEditor() => CurrentEditor != null && Save(CurrentEditor);

        public bool CanSaveAs(IEditor? editor) => editor is ISaveAsEditor;

        /// <summary>True when the editor saved; false when it has no Save As, the user cancelled or the save failed.</summary>
        public bool SaveAs(IEditor editor)
        {
            if (editor is not ISaveAsEditor saveAs)
                return false;

            _logger.Here().Information($"Saving editor '{editor.DisplayName}' ({editor.GetType().Name}) as a new file");
            return saveAs.SaveAs();
        }

        /// <summary>As <see cref="SaveAs"/>, for the selected tab. False when there is none.</summary>
        public bool SaveCurrentEditorAs() => CurrentEditor != null && SaveAs(CurrentEditor);

        /// <summary>The open tabs with unsaved changes, in tab order.</summary>
        public List<IEditor> EditorsWithUnsavedChanges => editorManager.GetAllEditors().Where(HasUnsavedChanges).ToList();

        /// <summary>Saves every tab with unsaved changes. One that is cancelled or fails doesn't stop the rest: the
        /// editor shows its own error.</summary>
        public void SaveAllEditors()
        {
            foreach (var editor in EditorsWithUnsavedChanges)
                Save(editor);
        }
    }
}
