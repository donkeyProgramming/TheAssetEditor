using System.Windows;
using Shared.Core.PackFiles.Models;

namespace Shared.Core.Editors
{
    public interface IEditorManager
    {
        IEditor CreateFromFile(PackFile file, EditorId? preferredEditor = null);
        IEditor Create(EditorId editor, Action<IEditor>? onInitializeCallback = null);

        /// <summary>The editor in a window of its own, to show as a modal dialog. It isn't in <see cref="GetAllEditors"/>,
        /// which lists the tabs, but it is reloaded and closed with its file like they are, and closing the window asks
        /// about unsaved changes and destroys it. Null when no editor opens the file or the user picks none.</summary>
        Window? CreateWindow(PackFile packFile, EditorId? preferredEditor = null);

        IList<IEditor> GetAllEditors();

        /// <summary>The selected tab's editor, or null when there is none.</summary>
        IEditor? GetCurrentEditor();

        void SetEditorAsCurrent(IEditor editor);
        void AttachCloseLease(IEditor editor, IDisposable lease);

        public void CloseEditor(IEditor editor);

        /// <summary>True when any open editor, in a tab or a window of its own, has unsaved changes.</summary>
        public bool HasUnsavedChanges();

        public void CloseOtherEditors(IEditor editor);
        public void CloseAllEditors(IEditor editor);
        public void CloseEditorsToLeft(IEditor editor);
        public void CloseEditorsToRight(IEditor editor);
        public bool Drop(IEditor node, IEditor? targetNode = default, bool insertAfterTargetNode = default);
    }
}
