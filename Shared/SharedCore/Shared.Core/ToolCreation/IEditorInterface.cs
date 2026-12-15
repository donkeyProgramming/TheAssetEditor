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

    /// <summary>An editor that can have unsaved changes and save them. AE asks before closing or reloading it while it has
    /// any, and saves it through <see cref="EditorSaveService"/> from the File menu and the tab's context menu.</summary>
    public interface ISaveableEditor
    {
        bool HasUnsavedChanges { get; set; }

        /// <summary>Saves as the editor's own Save does, asking the user what it has to and showing its own errors. True
        /// when it saved, false when the user cancelled or the save failed.</summary>
        bool Save();
    }

    /// <summary>A saveable editor that can also save to a path the user picks in the active pack or project, and then
    /// works on that file, as Save As does in other programs. AE calls it from the File menu and the tab's context
    /// menu.</summary>
    public interface ISaveAsEditor : ISaveableEditor
    {
        /// <summary>Saves as the editor's own Save As does, asking where and showing its own errors. True when it saved,
        /// false when the user cancelled or the save failed.</summary>
        bool SaveAs();
    }

    /// <summary>An editor with its own undo history. AE undoes and redoes through <see cref="EditorUndoRedoService"/> from
    /// the Edit menu.</summary>
    public interface IUndoRedoEditor
    {
        bool CanUndo { get; }
        bool CanRedo { get; }

        /// <summary>Undoes as the editor's own Undo does, including what it does first, such as keeping typed text or asking
        /// before dropping it. Does nothing when there is nothing to undo.</summary>
        void Undo();

        /// <summary>As <see cref="Undo"/>, for Redo.</summary>
        void Redo();
    }

    /// <summary>An editor with files from the packs open. AE closes it with their pack, after asking, and gives it their
    /// new version when they are changed by something else. Implement <see cref="IFileEditor"/> for an editor of one file,
    /// and <see cref="IMultiFileEditor"/> for one that has several open, or whose file is only a part of what it shows.</summary>
    public interface IHasOpenFiles
    {
        IEnumerable<PackFile> OpenFiles { get; }
    }

    /// <summary>An editor that opens files itself, as the Super View does with its two META files. It stays open when one
    /// of them is deleted. Publish <see cref="EditorFilesOpenedEvent"/> after opening one.</summary>
    public interface IMultiFileEditor : IHasOpenFiles
    {
        /// <summary>Shows the new version of a file it has open, dropping any edits to the old one; AE has asked about
        /// those. newFile is the same object when the file was changed on disk, and another one when a file was added
        /// over it. Throws, keeping what it shows, when the file can't be loaded.</summary>
        void ReloadFile(PackFile file, PackFile newFile);
    }

    /// <summary>Global. The editor opened other files than it had when it was created, so AE can follow them.</summary>
    public record EditorFilesOpenedEvent(IEditorInterface Editor);

    public interface IFileEditor : IHasOpenFiles
    {
        PackFile CurrentFile { get; }
        IEnumerable<PackFile> IHasOpenFiles.OpenFiles => CurrentFile == null ? [] : [CurrentFile];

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
