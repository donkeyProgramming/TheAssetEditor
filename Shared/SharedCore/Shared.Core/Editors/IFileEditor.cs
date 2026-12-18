using Shared.Core.PackFiles.Models;

namespace Shared.Core.Editors
{
    public interface IFileEditor : IHasOpenFiles
    {
        PackFile CurrentFile { get; }
        IEnumerable<PackFile> IHasOpenFiles.OpenFiles => CurrentFile == null ? [] : [CurrentFile];

        /// <summary>Throws when the file can't be loaded. The editor manager then destroys the editor and passes the
        /// error on, and a reload after another program changed the file keeps the editor that was open. An editor that
        /// shows the error itself gets an empty tab, and a reload replaces a working editor with it.</summary>
        public void LoadFile(PackFile file);
    }
}
