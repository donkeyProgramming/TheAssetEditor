namespace Shared.Core.PackFiles.Utility
{
    public interface IFileSystemWatcher : IDisposable
    {
        string Path { get; set; }
        bool IncludeSubdirectories { get; set; }
        bool EnableRaisingEvents { get; set; }

        event FileSystemEventHandler? Created;
        event FileSystemEventHandler? Deleted;
        event RenamedEventHandler? Renamed;
        event FileSystemEventHandler? Changed;
        /// <summary>Changes were missed, so what is on disk has to be looked at again.</summary>
        event ErrorEventHandler? Error;
    }

    public class FileSystemWatcherWrapper : IFileSystemWatcher
    {
        private readonly FileSystemWatcher _watcher;

        public FileSystemWatcherWrapper()
        {
            _watcher = new FileSystemWatcher();
            _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
            // Writes report several events each, and a git command in the project also reports everything under .git.
            // The default 8 KB buffer drops events when it overflows; 64 KB is the most Windows allows for network drives.
            _watcher.InternalBufferSize = 64 * 1024;
            _watcher.Created += (s, e) => Created?.Invoke(s, e);
            _watcher.Deleted += (s, e) => Deleted?.Invoke(s, e);
            _watcher.Renamed += (s, e) => Renamed?.Invoke(s, e);
            _watcher.Changed += (s, e) => Changed?.Invoke(s, e);
            _watcher.Error += (s, e) => Error?.Invoke(s, e);
        }

        public string Path { get => _watcher.Path; set => _watcher.Path = value; }
        public bool IncludeSubdirectories { get => _watcher.IncludeSubdirectories; set => _watcher.IncludeSubdirectories = value; }
        public bool EnableRaisingEvents { get => _watcher.EnableRaisingEvents; set => _watcher.EnableRaisingEvents = value; }

        public event FileSystemEventHandler? Created;
        public event FileSystemEventHandler? Deleted;
        public event RenamedEventHandler? Renamed;
        public event FileSystemEventHandler? Changed;
        public event ErrorEventHandler? Error;

        public void Dispose() => _watcher.Dispose();
    }
}
