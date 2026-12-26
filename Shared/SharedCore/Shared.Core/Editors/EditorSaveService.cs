using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Shared.Core.Editors
{
    /// <summary>Saves an editor through its <see cref="ISaveEditor.Save"/>, as the File menu and the tab's context menu
    /// do. The editor asks the user what it has to and shows its own errors.</summary>
    public class EditorSaveService(
        IEditorManager editorManager,
        IPackFileService packFileService,
        IGlobalEventHub eventHub,
        IMessageDialogs messageDialogs,
        LocalizationManager localizationManager)
    {
        private readonly ILogger _logger = Logging.Create<EditorSaveService>();

        public IEditor? CurrentEditor => editorManager.GetCurrentEditor();

        public bool HasActiveProjectOrPack => packFileService.GetActiveContainer() != null;

        public bool IsSaveable(IEditor? editor) => editor is ISaveEditor;

        public bool HasSaveAs(IEditor? editor) => editor is ISaveAsEditor;

        public bool HasUnsavedChanges(IEditor? editor) => editor is ISaveEditor { HasUnsavedChanges: true };

        public bool CanSave(IEditor? editor) => HasActiveProjectOrPack && HasUnsavedChanges(editor);

        public bool CanSaveAs(IEditor? editor) => HasActiveProjectOrPack && editor is ISaveAsEditor { CanSaveAs: true };

        public bool Save(IEditor editor)
        {
            if (editor is not ISaveEditor saveable || !HasActiveProjectOrPack || !MayOverwriteProjectsCopy(editor))
                return false;

            _logger.Here().Information($"Saving editor '{editor.DisplayName}' ({editor.GetType().Name})");
            return SaveAndReport(editor, saveable.Save);
        }

        public bool SaveCurrentEditor() => CurrentEditor != null && Save(CurrentEditor);

        public bool SaveAs(IEditor editor)
        {
            if (editor is not ISaveAsEditor saveAs || !CanSaveAs(editor))
                return false;

            _logger.Here().Information($"Saving editor '{editor.DisplayName}' ({editor.GetType().Name}) as a new file");
            return SaveAndReport(editor, saveAs.SaveAs);
        }

        private bool MayOverwriteProjectsCopy(IEditor editor) => editor is not IHasOpenFiles hasFiles || hasFiles.FilesToSave.All(MayOverwriteProjectsCopy);

        private bool MayOverwriteProjectsCopy(PackFile file)
        {
            var openedFrom = packFileService.GetPackFileContainer(file);
            var saveTo = packFileService.GetActiveContainer();
            if (openedFrom == null || saveTo == null || openedFrom == saveTo)
                return true;

            var path = packFileService.GetFullPath(file);
            if (packFileService.FindFile(path, saveTo) == null)
                return true;

            var message = string.Format(localizationManager.Get("EditorSaveService.OverwriteFile"), path, openedFrom.Name, saveTo.Name);
            return messageDialogs.ShowYesNoBox(message, localizationManager.Get("EditorSaveService.OverwriteFileTitle")) == ShowMessageBoxResult.OK;
        }

        // Reported once the save is done: a save can write several files, and the ones after the first would be missed
        private bool SaveAndReport(IEditor editor, Func<bool> save)
        {
            var overwrittenFiles = new List<PackFile>();
            eventHub.Register<PackFileSavedEvent>(this, x => overwrittenFiles.Add(x.File));
            bool saved;
            try
            {
                saved = save();
            }
            finally
            {
                eventHub.UnRegister(this);
            }

            if (overwrittenFiles.Count != 0)
                eventHub.PublishGlobalEvent(new EditorSavedEvent(editor, overwrittenFiles));
            return saved;
        }

        public bool SaveCurrentEditorAs() => CurrentEditor != null && SaveAs(CurrentEditor);

        public List<IEditor> EditorsWithUnsavedChanges => editorManager.GetAllEditors().Where(HasUnsavedChanges).ToList();

        public bool CanSaveAllEditors => HasActiveProjectOrPack && EditorsWithUnsavedChanges.Count > 0;

        public void SaveAllEditors()
        {
            foreach (var editor in EditorsWithUnsavedChanges)
            {
                // Saving one can reload another that has the same file open
                if (EditorsWithUnsavedChanges.Contains(editor))
                    Save(editor);
            }
        }
    }
}
