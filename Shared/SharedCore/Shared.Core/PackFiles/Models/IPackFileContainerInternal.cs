using Shared.Core.Games;

namespace Shared.Core.PackFiles.Models
{
    internal interface IPackFileContainerInternal : IPackFileContainer
    {
        List<(string FileName, PackFile Pack)> FindAllWithExtention(string extention);
    }

    // A container whose files can be changed. The cached game packs aren't; one that is can still be open read-only.
    internal interface IWritablePackFileContainer : IPackFileContainerInternal
    {
        void AddOrUpdateFile(string path, PackFile file);
        List<PackFile> AddFiles(List<NewPackFileEntry> newFiles);
        RemovedItem? DeleteFile(PackFile file);
        RemovedItem DeleteFolder(string folder);
        // False once it is gone from the Recycle Bin
        bool CanRestore(RemovedItem item);
        void Restore(RemovedItem item);
        // For a project, this includes files and folders on disk that AE doesn't show
        bool HasFileOrFolder(string path);
        // Whether the folder has files on disk that aren't in the project: excluded, too large to load, or not noticed yet
        bool HasUntrackedFiles(string folder);
        // Whether another program has the file, or any file in the folder, open
        bool HasFilesInUse(string path);
        // replace: a file already at the new path is replaced in the same step
        void MoveFile(PackFile file, string newFolderPath, bool replace = false);
        string RenameDirectory(string currentNodeName, string newName);
        void RenameFile(PackFile file, string newName);
        void SaveFileData(PackFile file, byte[] data);
        bool IsChanged(string filePath);
        List<string> GetChangedPaths();
        // createBackup keeps a copy of the file being replaced: a .pack edited directly keeps it as
        // <name>.pack1 on its first save after opening or reloading; a project keeps numbered copies in Backup\
        void SaveToDisk(string path, bool createBackup, GameInformation gameInformation);
    }
}
