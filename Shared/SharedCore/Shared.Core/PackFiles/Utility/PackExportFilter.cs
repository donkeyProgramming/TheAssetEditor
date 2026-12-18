namespace Shared.Core.PackFiles.Utility
{
    public record PackExportGroup(string Name, int FileCount);

    /// <summary>Root folders and file formats found in a set of pack file paths, and how many files each combination holds.</summary>
    public class PackExportAnalysis
    {
        public const string NoExtension = "(none)";
        // Files directly in the pack root have no folder; they are grouped under this empty name
        public const string PackRootFolder = "";

        // A double extension (like .variantmesh.xml) is only kept when at least this many files use it. One-off
        // names like 'file.temp.wav' are then exported and listed as plain .wav.
        private const int MinFilesForDoubleExtension = 3;
        private const int MaxDoubleExtensionPartLength = 24;

        private readonly HashSet<string> _doubleExtensions;
        private readonly Dictionary<(string Folder, string Extension), int> _counts;

        public IReadOnlyList<PackExportGroup> RootFolders { get; }
        public IReadOnlyList<PackExportGroup> Extensions { get; }
        public int TotalFileCount { get; }

        private PackExportAnalysis(HashSet<string> doubleExtensions, Dictionary<(string Folder, string Extension), int> counts)
        {
            _doubleExtensions = doubleExtensions;
            _counts = counts;
            TotalFileCount = counts.Values.Sum();
            RootFolders = counts.GroupBy(x => x.Key.Folder, StringComparer.OrdinalIgnoreCase)
                .Select(x => new PackExportGroup(x.Key, x.Sum(y => y.Value)))
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Extensions = counts.GroupBy(x => x.Key.Extension, StringComparer.OrdinalIgnoreCase)
                .Select(x => new PackExportGroup(x.Key, x.Sum(y => y.Value)))
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static PackExportAnalysis Analyse(IEnumerable<string> filePaths)
        {
            var paths = filePaths as IReadOnlyCollection<string> ?? filePaths.ToList();

            var candidateCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in paths)
            {
                var (_, doubleExtension) = SplitExtension(GetFileName(path));
                if (doubleExtension != null)
                    candidateCounts[doubleExtension] = candidateCounts.GetValueOrDefault(doubleExtension) + 1;
            }

            var doubleExtensions = candidateCounts
                .Where(x => x.Value >= MinFilesForDoubleExtension)
                .Select(x => x.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var counts = new Dictionary<(string Folder, string Extension), int>();
            foreach (var path in paths)
            {
                var key = (GetRootFolder(path).ToLowerInvariant(), GetExtension(path, doubleExtensions));
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }

            return new PackExportAnalysis(doubleExtensions, counts);
        }

        public string GetExtension(string filePath) => GetExtension(filePath, _doubleExtensions);

        public static string GetRootFolder(string filePath)
        {
            var separator = filePath.IndexOf('\\');
            return separator < 0 ? PackRootFolder : filePath[..separator];
        }

        /// <summary>Number of files that have both a selected root folder and a selected extension</summary>
        public int CountFiles(ISet<string> rootFolders, ISet<string> extensions)
        {
            var total = 0;
            foreach (var ((folder, extension), count) in _counts)
            {
                if (rootFolders.Contains(folder) && extensions.Contains(extension))
                    total += count;
            }
            return total;
        }

        private static string GetExtension(string filePath, HashSet<string> doubleExtensions)
        {
            var (extension, doubleExtension) = SplitExtension(GetFileName(filePath));
            if (doubleExtension != null && doubleExtensions.Contains(doubleExtension))
                return doubleExtension;
            return extension;
        }

        private static string GetFileName(string filePath) => filePath[(filePath.LastIndexOf('\\') + 1)..];

        // The plain extension ('.wav') and, when the part before it only has letters and there is a name in front
        // of it, the double extension ('.variantmesh.xml'). Parts with digits ('129239s') are never an extension.
        private static (string Extension, string? DoubleExtension) SplitExtension(string fileName)
        {
            fileName = fileName.ToLowerInvariant();
            var lastDot = fileName.LastIndexOf('.');
            if (lastDot < 0)
                return (NoExtension, null);

            var extension = fileName[lastDot..];
            if (lastDot == 0)
                return (extension, null);

            var previousDot = fileName.LastIndexOf('.', lastDot - 1);
            if (previousDot <= 0)
                return (extension, null);

            var middle = fileName.AsSpan(previousDot + 1, lastDot - previousDot - 1);
            if (middle.Length == 0 || middle.Length > MaxDoubleExtensionPartLength)
                return (extension, null);

            foreach (var c in middle)
            {
                if (c < 'a' || c > 'z')
                    return (extension, null);
            }

            return (extension, fileName[previousDot..]);
        }
    }

    /// <summary>The root folders and file formats a user chose to export</summary>
    public class PackExportFilter(PackExportAnalysis analysis, IEnumerable<string> rootFolders, IEnumerable<string> extensions)
    {
        private readonly HashSet<string> _rootFolders = new(rootFolders, StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _extensions = new(extensions, StringComparer.OrdinalIgnoreCase);

        public bool Includes(string filePath) =>
            _rootFolders.Contains(PackExportAnalysis.GetRootFolder(filePath)) && _extensions.Contains(analysis.GetExtension(filePath));
    }
}
