using Shared.Core.PackFiles.Models;

namespace Shared.Core.Editors
{
    /// <summary>An editor that opens files itself, as the Super View does with its two META files. It stays open when one
    /// of them is deleted. Publish <see cref="EditorFilesOpenedEvent"/> after opening one.</summary>
    public interface IMultiFileEditor : IHasOpenFiles
    {
        /// <summary>Shows the new version of a file it has open, dropping any edits to the old one; AE has asked about
        /// those. newFile is the same object when the file was changed on disk, and another one when a file was added
        /// over it. Throws, keeping what it shows, when the file can't be loaded.</summary>
        void ReloadFile(PackFile file, PackFile newFile);
    }
}
