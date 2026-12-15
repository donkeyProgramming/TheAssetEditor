using Shared.Core.PackFiles.Models;

namespace Shared.Core.Editors
{
    /// <summary>An editor that can take a file into what it already has open, as Kitbash adds a reference mesh. IPC
    /// sends files to an open editor through it, without referencing that editor's project.</summary>
    public interface IAcceptsImportedFile : IEditor
    {
        bool CanImport(PackFile file);
        void Import(PackFile file);
    }
}
