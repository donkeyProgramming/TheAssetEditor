using System.Windows;
using Shared.Core.PackFiles.Models;

namespace Shared.Core.ToolCreation
{
    public interface IEditorInterface
    {
        string DisplayName { get; set; }

        /// <summary>Called when the tab or window closes, while the editor's DI scope is still alive, so it can use
        /// its scoped services. The scope is disposed straight after, which disposes the editor too if it is
        /// <see cref="IDisposable"/>: put cleanup of what the editor owns in Dispose, and use Close for what needs
        /// the scope or for unhooking from longer-lived objects.</summary>
        void Close();
    }

    /// <summary>An editor that can have unsaved changes. AE asks before closing or reloading it while it has any; saving
    /// is up to the editor itself.</summary>
    public interface ISaveableEditor
    {
        bool HasUnsavedChanges { get; set; }
    }

    public interface IFileEditor
    {
        PackFile CurrentFile { get; }

        /// <summary>Throws when the file can't be loaded. The editor manager then destroys the editor and passes the
        /// error on, and a reload after another program changed the file keeps the editor that was open. An editor that
        /// shows the error itself gets an empty tab, and a reload replaces a working editor with it.</summary>
        public void LoadFile(PackFile file);
    }

    /// <summary>An editor that can take a file into what it already has open, as Kitbash adds a reference mesh. IPC
    /// sends files to an open editor through it, without referencing that editor's project.</summary>
    public interface IAcceptsImportedFile
    {
        bool CanImport(PackFile file);
        void Import(PackFile file);
    }

    public interface IEditorManager
    {
        IEditorInterface CreateFromFile(PackFile file, EditorId? preferredEditor = null);
        IEditorInterface Create(EditorId editor, Action<IEditorInterface>? onInitializeCallback = null);

        /// <summary>The editor in a window of its own, to show as a modal dialog. It isn't in <see cref="GetAllEditors"/>,
        /// which lists the tabs, but it is reloaded and closed with its file like they are, and closing the window asks
        /// about unsaved changes and destroys it. Null when no editor opens the file or the user picks none.</summary>
        Window? CreateWindow(PackFile packFile, EditorId? preferredEditor = null);

        IList<IEditorInterface> GetAllEditors();
        int GetCurrentEditor();
        void SetEditorAsCurrent(IEditorInterface editor);

        public void CloseTool(IEditorInterface tool);

        /// <summary>True when any open editor, in a tab or a window of its own, has unsaved changes.</summary>
        public bool HasUnsavedChanges();

        public void CloseOtherTools(IEditorInterface tool);
        public void CloseAllTools(IEditorInterface tool);
        public void CloseToolsToLeft(IEditorInterface tool);
        public void CloseToolsToRight(IEditorInterface tool);
        public bool Drop(IEditorInterface node, IEditorInterface? targetNode = default, bool insertAfterTargetNode = default); 
    }
}
