using Shared.Core.PackFiles.Models.FileSources;

namespace Shared.Core.PackFiles.Models.Containers
{
    internal class SavedFiles(Dictionary<string, PackFile> savedFiles)
    {
        private readonly Dictionary<string, IDataSource> _sources = savedFiles.ToDictionary(x => x.Key, x => x.Value.DataSource);

        // file is null when there is no file at the path any more
        public bool IsChanged(string path, PackFile? file) => _sources.TryGetValue(path, out var saved) ? file == null || !IsSameVersion(saved, file.DataSource) : file != null;

        public List<string> GetChangedPaths(Dictionary<string, PackFile> files)
        {
            var changedPaths = files.Where(x => IsChanged(x.Key, x.Value)).Select(x => x.Key).ToList();
            changedPaths.AddRange(_sources.Keys.Where(x => !files.ContainsKey(x)));
            return changedPaths;
        }

        // A project's file gets a new source each time it is moved, so its size and write time are compared
        private static bool IsSameVersion(IDataSource saved, IDataSource current) =>
            saved == current || (saved is FileSystemSource savedFile && current is FileSystemSource currentFile && currentFile.IsSameVersionAs(savedFile));
    }
}
