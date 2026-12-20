using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;

namespace Shared.Core.PackFiles
{
    public interface IPackFileService
    {
        bool EnableFileLookUpEvents { get; set; }

        IPackFileContainer? AddContainer(IPackFileContainer container, bool setToMainPackIfFirst = false);
        /// <summary>In a project, a path that leads outside its folder or that Windows can't use throws <see cref="ErrorHandling.InvalidProjectPathException"/>,
        /// as it does for <see cref="CreateFolder"/>, <see cref="MoveFile"/>, <see cref="RenameDirectory"/> and <see cref="RenameFile"/>.</summary>
        void AddFilesToPack(IPackFileContainer container, List<NewPackFileEntry> newFiles);
        void CopyFileFromOtherPackFile(IPackFileContainer source, string path, IPackFileContainer target);
        IPackFileContainer CreateNewPackFileContainer(string name, PackFileCAType type, bool setEditablePack = false);
        void CreateFolder(IPackFileContainer container, string path);
        /// <summary>Whether the pack has a file or a folder at the path. Renaming and moving to such a path throws
        /// <see cref="ErrorHandling.PackPathTakenException"/>; adding a file there replaces the one it has.</summary>
        bool IsPathTaken(IPackFileContainer pf, string path);
        void DeleteFile(IPackFileContainer pf, PackFile file);
        void DeleteFolder(IPackFileContainer pf, string folder);
        PackFile? FindFile(string path, IPackFileContainer? container = null);
        List<IPackFileContainer> GetActiveGamePackFileContainers();
        List<IPackFileContainer> GetAllPackfileContainers();
        List<IPackFileContainer> GetProjects();
        List<IPackFileContainer> GetUnsavedPacks();
        bool IsPackFileLoaded(string packFilePath);
        IPackFileContainer? GetEditablePack();
        // Throws when no loaded pack holds the file, e.g. one that was deleted while an editor had it open
        string GetFullPath(PackFile file, IPackFileContainer? container = null);
        // Null when no loaded pack holds the file
        string? TryGetFullPath(PackFile file);
        IPackFileContainer? GetPackFileContainer(PackFile file);
        PackFileChangeSet RecordChanges(params string[] existingFolders);
        // Throws when the path is taken, unless replaceFile and what is there is a file: that one is then replaced
        void MoveFile(IPackFileContainer pf, PackFile file, string newFolderPath, bool replaceFile = false);
        void RenameDirectory(IPackFileContainer pf, string currentNodeName, string newName);
        void RenameFile(IPackFileContainer pf, PackFile file, string newName);
        void SaveFile(PackFile file, byte[] data);
        // createBackup: a .pack edited directly keeps the version it replaces as <name>.pack1 on its first save
        // after opening or reloading, and throws PackBackupFailedException, with nothing written, if it can't
        void SavePackContainer(IPackFileContainer pf, string path, bool createBackup);
        void SetEditablePack(IPackFileContainer? pf);
        void UnloadPackContainer(IPackFileContainer pf);

        // For packs opened from a .pack file: whether another program has rewritten it since AE loaded or saved it
        bool HasChangedOnDisk(IPackFileContainer pf);
        bool HasUnsavedChanges(IPackFileContainer pf);
        // Changed files are those added, edited, moved or deleted since the last save or build, or since it was opened
        bool IsChanged(IPackFileContainer pf, string filePath);
        List<string> GetChangedPaths(IPackFileContainer pf);
        void ReloadPackContainer(IPackFileContainer pf);
        List<(string FileName, PackFile Pack)> FindAllWithExtention(string extention, IPackFileContainer? container = null);
    }
}
