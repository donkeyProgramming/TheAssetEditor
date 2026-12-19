using System.Diagnostics;

namespace Shared.Core.Services
{
    public interface IFileSystemAccess
    {
        string? PathGetDirectoryName(string path);
        string PathGetFileName(string path);

        void FileWriteAllBytes(string path, byte[] bytes);
        // Creates missing folders and does not log, for writing many files in a row
        void FileWriteAllBytesCreatingDirectory(string path, byte[] bytes);
        byte[] FileReadAllBytes(string path);
        bool FileExists(string path);
        // Whether another program has it open, as Windows can then refuse to move or delete it
        bool IsFileInUse(string path);

        RecycledItem MoveToRecycleBin(string path);
        void RestoreFromRecycleBin(RecycledItem item);
        // For good, not to the Recycle Bin
        void FileDelete(string path);
        // Throws when there is already a file there
        void FileMove(string sourceFileName, string destFileName);
        // Replaces a file already there. Fails without touching it if the move can't be made.
        void FileMoveReplacing(string sourceFileName, string destFileName);

        bool DirectoryExists(string path);
        void DirectoryCreateDirectory(string path);
        void DirectoryMove(string sourceDirName, string destDirName);
        string[] DirectoryGetFiles(string path, string searchPattern, SearchOption searchOption);
        DirectoryInfo CreateDirectoryInfo(string path);

        Process? ProcessStart(string fileName, string arguments);
        Process? ProcessStart(ProcessStartInfo startInfo);
    }
}
