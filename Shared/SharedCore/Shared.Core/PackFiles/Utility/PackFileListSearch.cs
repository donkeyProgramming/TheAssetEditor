using Shared.Core.PackFiles.Models;

namespace Shared.Core.PackFiles.Utility
{
    /// <summary>The searches of the containers that hold their files in a dictionary of pack paths.</summary>
    static class PackFileListSearch
    {
        public static List<(string FileName, PackFile Pack)> FindAllWithExtention(Dictionary<string, PackFile> files, string extention)
        {
            extention = extention.ToLower();
            return files.Where(x => Path.GetExtension(x.Key) == extention).Select(x => (x.Key, x.Value)).ToList();
        }

        /// <summary>An extension matches anywhere in the file name. The results come in the order a saved pack has them.</summary>
        public static List<(string Path, PackFile File)> SearchFiles(Dictionary<string, PackFile> files, string? textFilter, IReadOnlyList<string>? extensions)
        {
            return files
                .Where(x => extensions == null || extensions.Count == 0 || extensions.Any(e => x.Value.Name.Contains(e, StringComparison.OrdinalIgnoreCase)))
                .Where(x => string.IsNullOrWhiteSpace(textFilter) || x.Value.Name.Contains(textFilter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Key, PackFileSortHelper.PathComparer)
                .Select(x => (x.Key, x.Value))
                .ToList();
        }
    }
}
