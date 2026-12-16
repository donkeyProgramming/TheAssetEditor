using Shared.Core.PackFiles;

namespace Shared.Core.Editors
{
    /// <summary>Saves an editor through its <see cref="ISaveEditor.Save"/>, as the File menu and the tab's context menu
    /// do. The editor asks the user what it has to and shows its own errors.</summary>
    public class EditorSaveService(IEditorManager editorManager, IPackFileService packFileService)
    {
        private readonly ILogger _logger = Logging.Create<EditorSaveService>();

        public IEditor? CurrentEditor => editorManager.GetCurrentEditor();

        public bool HasActiveProjectOrPack => packFileService.GetEditablePack() != null;

        public bool IsSaveable(IEditor? editor) => editor is ISaveEditor;

        public bool HasSaveAs(IEditor? editor) => editor is ISaveAsEditor;

        public bool HasUnsavedChanges(IEditor? editor) => editor is ISaveEditor { HasUnsavedChanges: true };

        public bool CanSave(IEditor? editor) => HasActiveProjectOrPack && HasUnsavedChanges(editor);

        public bool CanSaveAs(IEditor? editor) => HasActiveProjectOrPack && editor is ISaveAsEditor { CanSaveAs: true };

        public bool Save(IEditor editor)
        {
            if (editor is not ISaveEditor saveable || !HasActiveProjectOrPack)
                return false;

            _logger.Here().Information($"Saving editor '{editor.DisplayName}' ({editor.GetType().Name})");
            return saveable.Save();
        }

        public bool SaveCurrentEditor() => CurrentEditor != null && Save(CurrentEditor);

        public bool SaveAs(IEditor editor)
        {
            if (editor is not ISaveAsEditor saveAs || !CanSaveAs(editor))
                return false;

            _logger.Here().Information($"Saving editor '{editor.DisplayName}' ({editor.GetType().Name}) as a new file");
            return saveAs.SaveAs();
        }

        public bool SaveCurrentEditorAs() => CurrentEditor != null && SaveAs(CurrentEditor);

        public List<IEditor> EditorsWithUnsavedChanges => editorManager.GetAllEditors().Where(HasUnsavedChanges).ToList();

        public bool CanSaveAllEditors => HasActiveProjectOrPack && EditorsWithUnsavedChanges.Count > 0;

        public void SaveAllEditors()
        {
            foreach (var editor in EditorsWithUnsavedChanges)
                Save(editor);
        }
    }
}
