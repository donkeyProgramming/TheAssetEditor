using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.Utility
{
    /// <summary>Writes files of a pack to a folder on disk</summary>
    public class PackExportService
    {
        // A progress line is logged every time this many files have been written
        private const int ProgressInterval = 10;

        private readonly ILogger _logger = Logging.Create<PackExportService>();
        private readonly IFileSystemAccess _fileSystemAccess;

        public PackExportService(IFileSystemAccess fileSystemAccess)
        {
            _fileSystemAccess = fileSystemAccess;
        }

        /// <summary>The root folders and file formats of the files that <see cref="Export"/> would write for this path</summary>
        public PackExportAnalysis Analyse(IPackFileContainer container, string path)
        {
            path = path.Trim('\\');
            return PackExportAnalysis.Analyse(container.GetAllFiles().Keys.Where(x => IsUnderPath(x, path)));
        }

        /// <summary>Exports a file, a folder with all in it, or with an empty path the whole pack. The file or folder keeps
        /// its own name in the output folder, but not the folders above it. When a filter is given, only the files it
        /// includes are written. Returns the number of files written.</summary>
        public int Export(IPackFileContainer container, string path, string outputFolder, PackExportFilter? filter = null)
        {
            path = path.Trim('\\');
            var parentLength = path.LastIndexOf('\\') + 1;
            var files = container.GetAllFiles()
                .Where(x => IsUnderPath(x.Key, path) && (filter == null || filter.Includes(x.Key)))
                .ToList();

            var count = 0;
            foreach (var (filePath, file) in files)
            {
                var outputPath = Path.Combine(outputFolder, filePath[parentLength..]);
                _fileSystemAccess.FileWriteAllBytesCreatingDirectory(outputPath, file.DataSource.ReadData());
                count++;

                if (count % ProgressInterval == 0)
                    _logger.Here().Information($"Exported {count}/{files.Count} files ({count * 100 / files.Count}%)");
            }
            return files.Count;
        }

        private static bool IsUnderPath(string filePath, string path) =>
            path.Length == 0
            || filePath.Equals(path, StringComparison.OrdinalIgnoreCase)
            || filePath.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase);
    }
}
