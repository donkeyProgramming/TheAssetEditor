using System.Windows;
using Shared.Core.PackFiles.Models;

namespace Shared.Core.ToolCreation
{
    public interface IEditorInterface
    {
        string DisplayName { get; set; }
        
        void Close();
    }

    public interface ISaveableEditor
    {
        bool Save();
        bool HasUnsavedChanges { get; set; }
    }

    public interface IFileEditor
    {
        PackFile CurrentFile { get; }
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
        Window CreateWindow(PackFile packFile, EditorId? preferredEditor = null);

        IList<IEditorInterface> GetAllEditors();
        int GetCurrentEditor();
        void SetEditorAsCurrent(IEditorInterface editor);

        public void CloseTool(IEditorInterface tool);
        public bool ShouldBlockCloseCommand(IEditorInterface editor, bool hasUnsavedFiles);

        public void CloseOtherTools(IEditorInterface tool);
        public void CloseAllTools(IEditorInterface tool);
        public void CloseToolsToLeft(IEditorInterface tool);
        public void CloseToolsToRight(IEditorInterface tool);
        public bool Drop(IEditorInterface node, IEditorInterface? targetNode = default, bool insertAfterTargetNode = default); 
    }
}
