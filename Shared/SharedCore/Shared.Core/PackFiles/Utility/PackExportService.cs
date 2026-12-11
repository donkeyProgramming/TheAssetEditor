using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.Utility
{
    /// <summary>Writes files of a pack to a folder on disk</summary>
    public class PackExportService
    {
        private readonly IFileSystemAccess _fileSystemAccess;

        public PackExportService(IFileSystemAccess fileSystemAccess)
        {
            _fileSystemAccess = fileSystemAccess;
        }

        /// <summary>Exports a file, a folder with all in it, or with an empty path the whole pack. The file or folder keeps
        /// its own name in the output folder, but not the folders above it. Returns the number of files written.</summary>
        public int Export(IPackFileContainer container, string path, string outputFolder)
        {
            path = path.Trim('\\');
            var parentLength = path.LastIndexOf('\\') + 1;
            var count = 0;
            foreach (var (filePath, file) in container.GetAllFiles())
            {
                var isIncluded = path.Length == 0
                    || filePath.Equals(path, StringComparison.OrdinalIgnoreCase)
                    || filePath.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase);
                if (!isIncluded)
                    continue;

                var outputPath = Path.Combine(outputFolder, filePath[parentLength..]);
                _fileSystemAccess.DirectoryCreateDirectory(Path.GetDirectoryName(outputPath)!);
                _fileSystemAccess.FileWriteAllBytes(outputPath, file.DataSource.ReadData());
                count++;
            }
            return count;
        }
    }
}
