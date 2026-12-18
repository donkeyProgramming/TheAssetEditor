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
        /// its own name in the output folder, but not the folders above it. Returns the number of files written. Writes
        /// nothing if any of the files would end up outside the output folder.</summary>
        public int Export(IPackFileContainer container, string path, string outputFolder)
        {
            path = path.Trim('\\');
            var parentLength = path.LastIndexOf('\\') + 1;
            var files = container.GetAllFiles()
                .Where(x => path.Length == 0
                    || x.Key.Equals(path, StringComparison.OrdinalIgnoreCase)
                    || x.Key.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase))
                .Select(x => (RelativePath: x.Key[parentLength..], File: x.Value))
                .ToList();

            var outside = files.Find(x => PathNormalization.IsInsideFolder(outputFolder, x.RelativePath) == false);
            if (outside.File != null)
                throw new InvalidDataException($"Nothing was exported, because '{outside.RelativePath}' in '{container.Name}' would be written outside '{outputFolder}'.");

            foreach (var (relativePath, file) in files)
            {
                var outputPath = Path.Combine(outputFolder, relativePath);
                _fileSystemAccess.DirectoryCreateDirectory(Path.GetDirectoryName(outputPath)!);
                _fileSystemAccess.FileWriteAllBytes(outputPath, file.DataSource.ReadData());
            }
            return files.Count;
        }
    }
}
