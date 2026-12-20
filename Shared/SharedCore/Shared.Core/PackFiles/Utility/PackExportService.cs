using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Serialization;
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
        /// includes are written. Files a folder can't hold are left out (see <see cref="FindPathsFolderCantHold"/>).</summary>
        public PackExportResult Export(IPackFileContainer container, string path, string outputFolder, PackExportFilter? filter = null)
        {
            path = path.Trim('\\');
            var parentLength = path.LastIndexOf('\\') + 1;
            var files = container.GetAllFiles()
                .Where(x => IsUnderPath(x.Key, path) && (filter == null || filter.Includes(x.Key)))
                .ToDictionary(x => x.Key[parentLength..], x => x.Value);

            var leftOut = FindPathsFolderCantHold(outputFolder, files.Keys);
            foreach (var leftOutPath in leftOut)
                files.Remove(leftOutPath);

            Unpack(files, outputFolder);
            return new PackExportResult(files.Count, leftOut);
        }

        /// <summary>The paths of the files a folder can't hold as they are in a pack, which are left out when it is unpacked.
        /// A path with ".." folders in it would be written outside the folder or under another path, a ":" would hide the
        /// file's data inside another file, Windows changes or refuses some names, and a file can't have the name of a
        /// folder beside it, as on disk the folder wins (issue #408).</summary>
        public static List<string> FindPathsFolderCantHold(string folder, IReadOnlyCollection<string> relativePaths)
        {
            var leftOut = relativePaths.Where(x => PathNormalization.IsStoredAsWritten(folder, x.Replace('/', '\\')) == false).ToList();
            var files = relativePaths.Except(leftOut).ToList();

            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                for (var parent = Path.GetDirectoryName(Normalize(file)); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                {
                    if (!folders.Add(parent))
                        break;
                }
            }

            leftOut.AddRange(files.Where(x => folders.Contains(Normalize(x))));
            return leftOut;
        }

        /// <summary>The paths, one a line, the first ten of them when there are more.</summary>
        public static string ListPaths(IReadOnlyList<string> paths)
        {
            const int MaxListed = 10;
            var list = "  " + string.Join("\n  ", paths.Take(MaxListed));
            if (paths.Count > MaxListed)
                list += $"\n  and {paths.Count - MaxListed} more";
            return list;
        }

        private static string Normalize(string relativePath) => relativePath.Replace('/', '\\').Trim('\\');

        /// <summary>Writes the files into <paramref name="folder"/> at their paths, several at once, with no more of them
        /// in memory at a time than saving a pack allows. Leave out the paths <see cref="FindPathsFolderCantHold"/> gives first.</summary>
        public void Unpack(IReadOnlyDictionary<string, PackFile> files, string folder)
        {
            var pendingWrites = new Queue<PendingWrite>();
            long pendingSize = 0;
            var writtenCount = 0;
            try
            {
                foreach (var (relativePath, file) in files)
                {
                    var size = PackFileSerializerWriter.GetUncompressedSize(file.DataSource);
                    while (pendingWrites.Count > 0 && (pendingWrites.Count >= Environment.ProcessorCount || pendingSize + size > PackFileSerializerWriter.MaxPendingSize))
                    {
                        var finishedWrite = pendingWrites.Dequeue();
                        finishedWrite.Write.GetAwaiter().GetResult();
                        pendingSize -= finishedWrite.Size;
                        LogProgress(++writtenCount, files.Count);
                    }

                    var outputPath = Path.Combine(folder, relativePath);
                    var write = Task.Run(() => _fileSystemAccess.FileWriteAllBytesCreatingDirectory(outputPath, file.DataSource.ReadData()));
                    pendingWrites.Enqueue(new PendingWrite(write, size));
                    pendingSize += size;
                }

                while (pendingWrites.Count > 0)
                {
                    pendingWrites.Dequeue().Write.GetAwaiter().GetResult();
                    LogProgress(++writtenCount, files.Count);
                }
            }
            catch
            {
                // Nothing may still be writing into the folder once the caller hears it failed
                WaitForAll(pendingWrites);
                throw;
            }
        }

        private void LogProgress(int writtenCount, int fileCount)
        {
            if (writtenCount % ProgressInterval == 0)
                _logger.Here().Information($"Exported {writtenCount}/{fileCount} files ({writtenCount * 100 / fileCount}%)");
        }

        private static void WaitForAll(IEnumerable<PendingWrite> pendingWrites)
        {
            foreach (var pendingWrite in pendingWrites)
            {
                try
                {
                    pendingWrite.Write.Wait();
                }
                catch (AggregateException)
                {
                    // The first error is the one being thrown
                }
            }
        }

        private static bool IsUnderPath(string filePath, string path) =>
            path.Length == 0
            || filePath.Equals(path, StringComparison.OrdinalIgnoreCase)
            || filePath.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase);

        private record PendingWrite(Task Write, long Size);
    }

    /// <summary>What an export wrote, and the paths left out of it because a folder can't hold them.</summary>
    public record PackExportResult(int ExportedCount, IReadOnlyList<string> LeftOut);
}
