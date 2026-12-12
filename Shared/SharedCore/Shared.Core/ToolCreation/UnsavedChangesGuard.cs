using Shared.Core.Services;

namespace Shared.Core.ToolCreation
{
    /// <summary>Asks before an editor's unsaved changes are lost. The one place for that question: an editor asks it
    /// before it opens another file, starts a new one or otherwise replaces what it has open. Closing the tab asks by
    /// itself.</summary>
    public class UnsavedChangesGuard(IMessageDialogs dialogs, LocalizationManager localization)
    {
        /// <summary>True when the editor has no unsaved changes, or the user agrees to lose them.</summary>
        public bool MayReplace(IEditorInterface editor) => Ask(editor, "EditorManager.ReplaceUnsavedChanges");

        /// <summary>As <see cref="MayReplace"/>, for closing the editor.</summary>
        public bool MayClose(IEditorInterface editor) => Ask(editor, "EditorManager.UnsavedChanges");

        bool Ask(IEditorInterface editor, string messageKey)
        {
            if (editor is not ISaveableEditor { HasUnsavedChanges: true })
                return true;
            return dialogs.ShowYesNoBox(string.Format(localization.Get(messageKey), editor.DisplayName), localization.Get("EditorManager.UnsavedChangesTitle")) == ShowMessageBoxResult.OK;
        }
    }
}
