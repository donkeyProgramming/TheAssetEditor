using Shared.Core.Games;
using Shared.Core.Misc;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.Models.Containers
{
    public class SystemFolderContainer : IWritablePackFileContainer, IDisposable
    {
        private static readonly ILogger _logger = Logging.Create<SystemFolderContainer>();

        private readonly IFileSystemAccess _fileSystemAccess;
        private readonly AssetEditorProjectFileService _projectFileService;
        private readonly IFileSystemWatcher? _watcher;
        private readonly SynchronizationContext? _syncContext;
        private readonly Dictionary<string, PackFile> _fileList = new();
        private readonly List<string> _filesTooLargeToLoad = new();
        private readonly List<FileSystemEventArgs> _pendingEvents = new();
        private Timer? _debounceTimer;
        private bool _rescanNeeded; // guarded by _pendingEvents
        // The pack this project was last written to, and its temp file. One inside the project folder is AE's own write, not
        // a change to the project.
        private readonly HashSet<string> _outputPaths = new(StringComparer.OrdinalIgnoreCase);
        private SavedFiles _builtFiles;
        private bool _disposed = false;

        public string Name { get; set; }
        public bool IsReadOnly { get; set; } = false;
        public bool IsCaPackFile { get; set; } = false;
        /// <summary>The folder the project's files are in.</summary>
        public string FolderPath { get; }
        public virtual string? SystemFilePath => FolderPath;
        /// <summary>The file the project was opened with. It isn't one of the project's files, unlike any other project file in the folder.</summary>
        public string ProjectFilePath { get; private set; }
        public AssetEditorProjectFile ProjectFile { get; }
        public PackFileSettings PackFileSettings => ProjectFile;
        public virtual PackFileContainerType ContainerType => PackFileContainerType.SystemFolder;
        /// <summary>Files in the folder, relative to it, that were left out when it was opened because AE can't read
        /// files that large. They are not in the tree and not packed.</summary>
        public IReadOnlyList<string> FilesTooLargeToLoad => _filesTooLargeToLoad;
        internal event EventHandler<SystemFolderContainerFilesChangedEventArgs>? FilesAddedExternally;
        internal event EventHandler<SystemFolderContainerFilesRemovedEventArgs>? FilesRemovedExternally;
        // Files still in the project whose content another program changed (written into, or replaced by delete/rename)
        internal event EventHandler<SystemFolderContainerFilesChangedEventArgs>? FilesChangedExternally;
        // The project file was renamed, which gives the project its new name
        internal event EventHandler? Renamed;

        /// <param name="projectFilePath">Made with the default settings when there is none. The project is the folder it is in.</param>
        /// <param name="syncContext">Where changes by other programs are reported, so on the UI thread for a container the UI
        /// shows. Null reports them on a timer thread.</param>
        public SystemFolderContainer(string projectFilePath, Game game, IFileSystemAccess fileSystemAccess, IFileSystemWatcher? watcher = null, SynchronizationContext? syncContext = null)
        {
            var gameInformation = GameInformationDatabase.GetGameById(game);
            var folderPath = Path.GetDirectoryName(projectFilePath);
            if (string.IsNullOrWhiteSpace(folderPath))
                throw new ArgumentException("The project file has to be in a folder.", nameof(projectFilePath));
            // Given a folder, the folder around it would become the project
            if (AssetEditorProjectFile.HasProjectFileName(Path.GetFileName(projectFilePath)) == false)
                throw new ArgumentException($"'{projectFilePath}' isn't a project file.", nameof(projectFilePath));
            if (AssetEditorProjectFile.IsOld(projectFilePath))
                throw new InvalidOperationException($"'{projectFilePath}' has to be updated to the new project file format before the project can be opened.");
            if (!fileSystemAccess.DirectoryExists(folderPath))
                throw new DirectoryNotFoundException($"Directory not found: {folderPath}");

            _fileSystemAccess = fileSystemAccess;
            _projectFileService = new AssetEditorProjectFileService(fileSystemAccess);
            _watcher = watcher;
            _syncContext = syncContext;
            FolderPath = folderPath;

            ProjectFilePath = projectFilePath;
            ProjectFile = LoadOrCreateProjectFile();
            if (ProjectFile.Game != Game.Unknown)
                GameInformationDatabase.ValidateGame(gameInformation, ProjectFile.Game);
            ProjectFile.Game = game;
            SaveProjectFile();

            Name = Path.GetFileNameWithoutExtension(ProjectFilePath);

            ScanFolder();
            _builtFiles = new SavedFiles(_fileList);
            StartWatching();
        }

        private void ScanFolder()
        {
            var files = _fileSystemAccess.DirectoryGetFiles(FolderPath, "*.*", SearchOption.AllDirectories);
            foreach (var absolutePath in files)
            {
                var relativePath = Path.GetRelativePath(FolderPath, absolutePath);
                var normalizedPath = PathNormalization.NormalizeFileName(relativePath);
                if (IsOwnProjectFile(normalizedPath) || ProjectFile.IsExcludedFromProject(normalizedPath))
                    continue;

                try
                {
                    var fileName = Path.GetFileName(absolutePath);
                    var packFile = new PackFile(fileName, new FileSystemSource(absolutePath));
                    _fileList[normalizedPath] = packFile;
                }
                catch (FileTooLargeException ex)
                {
                    _logger.Here().Warning($"Left a file out of the project: {ex.Message}");
                    _filesTooLargeToLoad.Add(relativePath);
                }
            }
        }

        private AssetEditorProjectFile LoadOrCreateProjectFile()
        {
            if (!_fileSystemAccess.FileExists(ProjectFilePath))
                return new AssetEditorProjectFile { OutputPath = GetDefaultOutputPackPath(FolderPath), EnablePackFileCorruptionDetection = true };

            try
            {
                return _projectFileService.Load(ProjectFilePath);
            }
            catch (Exception ex) when (ex is not NewerProjectFileException)
            {
                throw new InvalidOperationException($"Unable to load project settings from '{ProjectFilePath}'. The file has been preserved.", ex);
            }
        }

        /// <summary>The file the project was opened with. Any other project file in the folder is one of its files.</summary>
        public bool IsOwnProjectFile(string relativePath) =>
            PathNormalization.NormalizeFileName(relativePath) == PathNormalization.NormalizeFileName(Path.GetFileName(ProjectFilePath));

        public void SaveSettings()
        {
            FollowRenamedProjectFile();
            SaveProjectFile();
        }

        private void SaveProjectFile()
        {
            try
            {
                _projectFileService.Save(ProjectFilePath, ProjectFile);
            }
            catch (Exception ex)
            {
                _logger.Here().Warning("Failed to save system-folder project settings to {FilePath}. Error: {ErrorMessage}", ProjectFilePath, ex.Message);
            }
        }

        // The user can rename the file, and git can switch it, while the project is open. One that is already among the
        // project's files is another project's, so its settings aren't written over.
        private void FollowRenamedProjectFile()
        {
            if (_fileSystemAccess.FileExists(ProjectFilePath))
                return;

            var projectFiles = _projectFileService.Find(FolderPath)
                .Where(x => AssetEditorProjectFile.IsOld(x) == false && ContainsFile(Path.GetFileName(x)) == false)
                .ToList();
            if (projectFiles.Count != 1)
                return;

            ProjectFilePath = projectFiles[0];
            Name = Path.GetFileNameWithoutExtension(ProjectFilePath);
            Renamed?.Invoke(this, EventArgs.Empty);
        }

        // --- IPackFileContainer read operations ---

        public int GetFileCount() => _fileList.Count;

        public PackFile? FindFile(string path)
        {
            var normalizedPath = PathNormalization.NormalizeFileName(path);
            return _fileList.TryGetValue(normalizedPath, out var value) ? value : null;
        }

        public bool ContainsFile(string path)
        {
            var normalizedPath = PathNormalization.NormalizeFileName(path);
            return _fileList.ContainsKey(normalizedPath);
        }

        public string? GetFullPath(PackFile file)
        {
            var pathByReference = _fileList.FirstOrDefault(x => ReferenceEquals(x.Value, file)).Key;
            return string.IsNullOrWhiteSpace(pathByReference) ? null : pathByReference;
        }

        public Dictionary<string, PackFile> GetAllFiles() => _fileList;

        public SortedDictionary<string, List<string>> GetAllFilesByFolder()
        {
            return PackFileSortHelper.BuildSortedFilesByFolder(_fileList.Keys);
        }

        public List<(string FileName, PackFile Pack)> FindAllWithExtention(string extention) => PackFileListSearch.FindAllWithExtention(_fileList, extention);

        public List<(string Path, PackFile File)> SearchFiles(string? textFilter, IReadOnlyList<string>? extensions) => PackFileListSearch.SearchFiles(_fileList, textFilter, extensions);

        // --- IWritablePackFileContainer write operations ---

        public void AddOrUpdateFile(string path, PackFile file)
        {
            if (string.IsNullOrWhiteSpace(file.Name))
                throw new Exception("PackFile name can not be empty");

            var normalizedPath = PathNormalization.NormalizeFileName(path);
            var absolutePath = GetPathToWrite(normalizedPath);
            var directory = Path.GetDirectoryName(absolutePath);
            if (!string.IsNullOrEmpty(directory) && !_fileSystemAccess.DirectoryExists(directory))
                _fileSystemAccess.DirectoryCreateDirectory(directory);

            var data = file.DataSource.ReadData();
            _fileSystemAccess.FileWriteAllBytes(absolutePath, data);

            // The caller's own PackFile goes in the list, as in a .pack, so an editor that just saved a new file has the
            // one the project knows
            file.DataSource = new FileSystemSource(absolutePath);
            _fileList[normalizedPath] = file;
        }

        public List<PackFile> AddFiles(List<NewPackFileEntry> newFiles)
        {
            foreach (var file in newFiles)
            {
                if (string.IsNullOrWhiteSpace(file.PackFile.Name))
                    throw new Exception("PackFile name can not be empty");
            }

            var added = new List<PackFile>();
            foreach (var file in newFiles)
            {
                var fileName = file.PackFile.Name.Trim();
                var normalizedDir = PathNormalization.NormalizeDirectoryPath(file.DirectoyPath);
                var normalizedPath = string.IsNullOrEmpty(normalizedDir)
                    ? PathNormalization.NormalizeFileName(fileName)
                    : PathNormalization.NormalizeFileName(normalizedDir + "\\" + fileName);

                var absolutePath = GetPathToWrite(normalizedPath);
                var directory = Path.GetDirectoryName(absolutePath);
                if (!string.IsNullOrEmpty(directory) && !_fileSystemAccess.DirectoryExists(directory))
                    _fileSystemAccess.DirectoryCreateDirectory(directory);

                var data = file.PackFile.DataSource.ReadData();
                _fileSystemAccess.FileWriteAllBytes(absolutePath, data);

                file.PackFile.Name = fileName;
                file.PackFile.DataSource = new FileSystemSource(absolutePath);
                _fileList[normalizedPath] = file.PackFile;
                added.Add(file.PackFile);
            }

            return added;
        }

        public RemovedItem? DeleteFile(PackFile file)
        {
            var key = _fileList.FirstOrDefault(x => ReferenceEquals(x.Value, file)).Key;
            if (key == null)
                return null;

            RecycledItem? recycledItem = null;
            var absolutePath = GetPathToRecycle(key);
            if (_fileSystemAccess.FileExists(absolutePath))
                recycledItem = _fileSystemAccess.MoveToRecycleBin(absolutePath);

            _fileList.Remove(key);
            return new RemovedItem(key, new Dictionary<string, PackFile> { [key] = file }, recycledItem);
        }

        public RemovedItem DeleteFolder(string folder)
        {
            var normalizedFolder = PathNormalization.NormalizeFileName(folder);
            if (string.IsNullOrWhiteSpace(normalizedFolder) || normalizedFolder.Trim('\\').Length == 0)
                return new RemovedItem(string.Empty, new Dictionary<string, PackFile>());

            RecycledItem? recycledItem = null;
            var absoluteFolderPath = GetPathToRecycle(normalizedFolder);
            if (_fileSystemAccess.DirectoryExists(absoluteFolderPath))
                recycledItem = _fileSystemAccess.MoveToRecycleBin(absoluteFolderPath);

            var keysToRemove = _fileList.Keys
                .Where(k => k.Equals(normalizedFolder, StringComparison.InvariantCultureIgnoreCase)
                         || k.StartsWith(normalizedFolder + "\\", StringComparison.InvariantCultureIgnoreCase))
                .ToList();

            var removed = keysToRemove.ToDictionary(x => x, x => _fileList[x]);
            foreach (var key in keysToRemove)
                _fileList.Remove(key);
            return new RemovedItem(folder, removed, recycledItem);
        }

        public bool CanRestore(RemovedItem item)
        {
            // Another program had already deleted the files when AE did, or the folder was only in the file tree
            if (item.RecycledItem == null)
                return item.Files.Count == 0;

            return _fileSystemAccess.FileExists(item.RecycledItem.Path) || _fileSystemAccess.DirectoryExists(item.RecycledItem.Path);
        }

        public void Restore(RemovedItem item)
        {
            if (item.RecycledItem != null)
            {
                var directory = Path.GetDirectoryName(item.RecycledItem.OriginalPath)!;
                if (!_fileSystemAccess.DirectoryExists(directory))
                    _fileSystemAccess.DirectoryCreateDirectory(directory);

                _fileSystemAccess.RestoreFromRecycleBin(item.RecycledItem);
            }

            foreach (var (path, file) in item.Files)
            {
                var absolutePath = Path.Combine(FolderPath, path);
                if (!_fileSystemAccess.FileExists(absolutePath))
                    continue;

                file.DataSource = new FileSystemSource(absolutePath);
                _fileList[path] = file;
            }
        }

        public bool HasFileOrFolder(string path)
        {
            var absolutePath = Path.Combine(FolderPath, path);
            return ContainsFile(path) || _fileSystemAccess.FileExists(absolutePath) || _fileSystemAccess.DirectoryExists(absolutePath);
        }

        public bool HasUntrackedFiles(string folder)
        {
            var absolutePath = Path.Combine(FolderPath, folder);
            return _fileSystemAccess.DirectoryExists(absolutePath)
                && _fileSystemAccess.DirectoryGetFiles(absolutePath, "*.*", SearchOption.AllDirectories).Any(x => !ContainsFile(Path.GetRelativePath(FolderPath, x)));
        }

        public bool HasFilesInUse(string path)
        {
            var absolutePath = Path.Combine(FolderPath, path);
            if (ContainsFile(path))
                return _fileSystemAccess.IsFileInUse(absolutePath);

            return _fileSystemAccess.DirectoryExists(absolutePath)
                && _fileSystemAccess.DirectoryGetFiles(absolutePath, "*.*", SearchOption.AllDirectories).Any(_fileSystemAccess.IsFileInUse);
        }

        public void RequireValidPath(string relativePath)
        {
            if (PathNormalization.IsStoredAsWritten(FolderPath, relativePath) == false)
                throw new InvalidProjectPathException(relativePath);
        }

        private string GetPathToWrite(string relativePath)
        {
            RequireValidPath(relativePath);
            return Path.Combine(FolderPath, relativePath);
        }

        private string GetPathToRecycle(string relativePath)
        {
            var parts = relativePath.Split(Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(relativePath) || parts.Contains(".") || parts.Contains(".."))
                throw new IOException("Only items inside the project can be moved to the Recycle Bin.");

            return Path.Combine(FolderPath, relativePath);
        }

        public void MoveFile(PackFile file, string newFolderPath, bool replace = false)
        {
            var oldKey = _fileList.FirstOrDefault(x => ReferenceEquals(x.Value, file)).Key;
            if (oldKey == null)
                throw new Exception($"File '{file.Name}' not found in container.");

            var normalizedDir = PathNormalization.NormalizeDirectoryPath(newFolderPath);
            var newRelativePath = string.IsNullOrEmpty(normalizedDir)
                ? PathNormalization.NormalizeFileName(file.Name)
                : PathNormalization.NormalizeFileName(normalizedDir + "\\" + file.Name);

            var oldAbsolutePath = Path.Combine(FolderPath, oldKey);
            var newAbsolutePath = GetPathToWrite(newRelativePath);

            var newDirectory = Path.GetDirectoryName(newAbsolutePath);
            if (!string.IsNullOrEmpty(newDirectory) && !_fileSystemAccess.DirectoryExists(newDirectory))
                _fileSystemAccess.DirectoryCreateDirectory(newDirectory);

            // One step, so a move that fails leaves the file it would have replaced
            if (replace)
                _fileSystemAccess.FileMoveReplacing(oldAbsolutePath, newAbsolutePath);
            else
                _fileSystemAccess.FileMove(oldAbsolutePath, newAbsolutePath);

            // Keep the caller's PackFile instance so events that publish 'file'
            // can still be resolved by reference (avoids ambiguous name matching).
            _fileList.Remove(oldKey);
            file.DataSource = new FileSystemSource(newAbsolutePath);
            _fileList[newRelativePath] = file;
        }

        public string RenameDirectory(string currentNodeName, string newName)
        {
            var oldNodePath = PathNormalization.NormalizeFileName(currentNodeName);
            var newNodePath = newName;
            var lastSeparatorIndex = currentNodeName.LastIndexOf(Path.DirectorySeparatorChar);
            if (lastSeparatorIndex != -1)
            {
                var parentPath = currentNodeName.Substring(0, lastSeparatorIndex);
                newNodePath = parentPath + Path.DirectorySeparatorChar + newName;
            }
            newNodePath = PathNormalization.NormalizeFileName(newNodePath);

            var oldAbsolutePath = Path.Combine(FolderPath, oldNodePath);
            var newAbsolutePath = GetPathToWrite(newNodePath);

            // A folder just created in the file tree is only on disk once it has a file
            if (_fileSystemAccess.DirectoryExists(oldAbsolutePath))
                _fileSystemAccess.DirectoryMove(oldAbsolutePath, newAbsolutePath);

            var oldPathPrefix = oldNodePath + "\\";
            var filesToUpdate = _fileList
                .Where(x => x.Key.Equals(oldNodePath, StringComparison.InvariantCultureIgnoreCase)
                         || x.Key.StartsWith(oldPathPrefix, StringComparison.InvariantCultureIgnoreCase))
                .ToList();

            foreach (var (path, packFile) in filesToUpdate)
            {
                _fileList.Remove(path);
                var newPath = newNodePath;
                if (path.Length > oldNodePath.Length)
                    newPath = newNodePath + path.Substring(oldNodePath.Length);
                newPath = PathNormalization.NormalizeFileName(newPath);

                // Keep the PackFile instance, so editors holding it stay attached
                packFile.DataSource = new FileSystemSource(Path.Combine(FolderPath, newPath));
                _fileList[newPath] = packFile;
            }

            return newNodePath;
        }

        public void RenameFile(PackFile file, string newName)
        {
            var key = _fileList.FirstOrDefault(x => ReferenceEquals(x.Value, file)).Key;
            if (key == null)
                throw new Exception($"File '{file.Name}' not found in container.");

            var dir = Path.GetDirectoryName(key);
            var newRelativePath = string.IsNullOrEmpty(dir)
                ? PathNormalization.NormalizeFileName(newName)
                : PathNormalization.NormalizeFileName(dir + "\\" + newName);

            var oldAbsolutePath = Path.Combine(FolderPath, key);
            var newAbsolutePath = GetPathToWrite(newRelativePath);

            _fileSystemAccess.FileMove(oldAbsolutePath, newAbsolutePath);

            // Keep the caller's PackFile instance so events that publish 'file'
            // can still be resolved by reference (avoids ambiguous name matching).
            _fileList.Remove(key);
            file.Name = newName;
            file.DataSource = new FileSystemSource(newAbsolutePath);
            _fileList[newRelativePath] = file;
        }

        public void SaveFileData(PackFile file, byte[] data)
        {
            var key = _fileList.FirstOrDefault(x => ReferenceEquals(x.Value, file)).Key;
            if (key == null)
                throw new Exception($"File '{file.Name}' not found in container.");

            var absolutePath = Path.Combine(FolderPath, key);
            _fileSystemAccess.FileWriteAllBytes(absolutePath, data);

            file.DataSource = new FileSystemSource(absolutePath);
        }

        public virtual void SaveToDisk(string path, GameInformation gameInformation)
        {
            ValidateSaveLocation(path);

            var effectiveGameInformation = GameInformationDatabase.GetGameById(gameInformation.Game);
            GameInformationDatabase.ValidateGame(effectiveGameInformation, PackFileSettings.Game);

            if (_fileSystemAccess.FileExists(path) && DirectoryHelper.IsFileLocked(path))
                throw new IOException($"Cannot access {path} because another process has locked it.");

            var tempPath = path + "_temp";
            if (_fileSystemAccess.FileExists(tempPath) && DirectoryHelper.IsFileLocked(tempPath))
                throw new IOException($"Cannot access {tempPath} because another process has locked it.");

            // Files are read one at a time as the pack is written, so a large project doesn't have to fit in memory
            var packFileVersion = effectiveGameInformation.GetPackFileVersion(ProjectFile.PackFileType);
            var transientContainer = PackFileContainer.CreatePackFile(Name, effectiveGameInformation.Game, path, packFileVersion);
            transientContainer.Header.ByteMask = (int)ProjectFile.PackFileType;

            if (ProjectFile.IsEncrypted)
                transientContainer.Header.ByteMask |= PFHFlags.HAS_ENCRYPTED_DATA;

            transientContainer.Header.DependantFiles = [.. ProjectFile.Dependencies];
            transientContainer.PackFileSettings.EnablePackFileCorruptionDetection = PackFileSettings.EnablePackFileCorruptionDetection;

            // An output pack inside the project folder is picked up as a project file; don't pack it into itself
            var outputFullPath = Path.GetFullPath(path);
            var tempFullPath = Path.GetFullPath(tempPath);

            foreach (var (relativePath, packFile) in _fileList)
            {
                if (ProjectFile.IsIgnoredByPack(relativePath))
                    continue;

                var absolutePath = Path.GetFullPath(Path.Combine(FolderPath, relativePath));
                if (string.Equals(absolutePath, outputFullPath, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(absolutePath, tempFullPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                transientContainer.AddOrUpdateFile(relativePath, new PackFile(packFile.Name, packFile.DataSource));
            }

            // The project keeps reading its files from its folder, so it ignores the returned sources, which read from the new pack.
            // Only the current output is AE's own: a pack left at an old output path is a project file like any other.
            _outputPaths.Clear();
            _outputPaths.Add(outputFullPath);
            _outputPaths.Add(tempFullPath);
            SaveUtility.WriteThroughTempFile(path,
                writer => PackFileSerializerWriter.SaveToByteArray(path, transientContainer, writer, effectiveGameInformation));
            _builtFiles = new SavedFiles(_fileList);
        }

        public bool IsChanged(string filePath) => !IsOutputPath(Path.Combine(FolderPath, filePath)) && _builtFiles.IsChanged(PathNormalization.NormalizeFileName(filePath), FindFile(filePath));

        public List<string> GetChangedPaths() => _builtFiles.GetChangedPaths(_fileList).Where(x => !IsOutputPath(Path.Combine(FolderPath, x))).ToList();

        private bool IsOutputPath(string absolutePath) => _outputPaths.Contains(Path.GetFullPath(absolutePath));

        /// <summary>Deletes for good the files whose paths aren't in <paramref name="paths"/>, and the folders that leaves
        /// empty. The first step of unpacking a pack into the folder again: the files it will write replace their old versions.</summary>
        internal void DeleteFilesNotIn(ISet<string> paths)
        {
            foreach (var path in _fileList.Keys.Where(x => paths.Contains(x) == false))
            {
                var absolutePath = Path.Combine(FolderPath, path);
                if (_fileSystemAccess.FileExists(absolutePath))
                    _fileSystemAccess.FileDelete(absolutePath);
                DeleteEmptyFolders(Path.GetDirectoryName(absolutePath)!);
            }
        }

        /// <summary>Takes the files just unpacked into the folder. The files in <paramref name="keptPaths"/> stay as they are
        /// and still count as changed, and any other file not unpacked is no longer one of the project's. A file at a
        /// path the project already had stays the same PackFile, so editors holding it stay attached.</summary>
        internal void TakeUnpackedFiles(IReadOnlyCollection<string> unpackedPaths, ISet<string> keptPaths)
        {
            var unpacked = unpackedPaths.Select(PathNormalization.NormalizeFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var path in _fileList.Keys.Where(x => unpacked.Contains(x) == false && keptPaths.Contains(x) == false).ToList())
                _fileList.Remove(path);

            foreach (var path in unpacked)
            {
                var source = new FileSystemSource(Path.Combine(FolderPath, path));
                if (_fileList.TryGetValue(path, out var existing))
                    existing.DataSource = source;
                else
                    _fileList[path] = new PackFile(Path.GetFileName(path), source);
            }

            _builtFiles = new SavedFiles(_fileList.Where(x => keptPaths.Contains(x.Key) == false).ToDictionary(x => x.Key, x => x.Value));
        }

        private void DeleteEmptyFolders(string folderPath)
        {
            var projectFolder = Path.GetFullPath(FolderPath).TrimEnd('\\');
            for (var folder = Path.GetFullPath(folderPath); folder.Length > projectFolder.Length; folder = Path.GetDirectoryName(folder)!)
            {
                if (_fileSystemAccess.DirectoryExists(folder) == false || _fileSystemAccess.CreateDirectoryInfo(folder).EnumerateFileSystemInfos().Any())
                    return;
                _fileSystemAccess.CreateDirectoryInfo(folder).Delete();
            }
        }

        private void ValidateSaveLocation(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new IOException("Packfile output location is not set.");

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                throw new IOException($"Packfile output location is invalid: {path}", ex);
            }

            var directoryPath = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directoryPath))
                throw new IOException($"Packfile output location is invalid: {path}");

            if (!_fileSystemAccess.DirectoryExists(directoryPath))
                throw new IOException($"Packfile output folder does not exist: {directoryPath}");
        }

        private static string GetDefaultOutputPackPath(string folderPath)
        {
            var trimmedFolderPath = folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.ChangeExtension(trimmedFolderPath, ".pack");
        }

        // --- FileSystemWatcher integration ---

        private void StartWatching()
        {
            if (_watcher == null)
                return;

            _watcher.Path = FolderPath;
            _watcher.IncludeSubdirectories = true;
            _watcher.Created += OnExternalChange;
            _watcher.Deleted += OnExternalChange;
            _watcher.Renamed += OnExternalChange;
            _watcher.Changed += OnExternalChange;
            _watcher.Error += OnWatcherError;
            _watcher.EnableRaisingEvents = true;
            _debounceTimer = new Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);
        }

        private void OnExternalChange(object? sender, FileSystemEventArgs e)
        {
            lock (_pendingEvents) { _pendingEvents.Add(e); }
            ResetDebounceTimer();
        }

        // Too many changes at once for Windows to report, as a git checkout can cause, or the watcher stopped
        private void OnWatcherError(object? sender, ErrorEventArgs e)
        {
            _logger.Here().Warning($"Changes in '{FolderPath}' were missed, so the folder is read again: {e.GetException().Message}");
            lock (_pendingEvents) { _rescanNeeded = true; }
            ResetDebounceTimer();
        }

        private void ResetDebounceTimer()
        {
            _debounceTimer?.Change(300, Timeout.Infinite);
        }

        private void OnDebounceElapsed(object? state)
        {
            if (_syncContext != null)
                _syncContext.Post(_ => ProcessPendingEvents(null), null);
            else
                ProcessPendingEvents(null);
        }

        internal void ProcessPendingEvents(object? state)
        {
            if (_disposed)
                return;

            List<FileSystemEventArgs> events;
            bool rescan;
            lock (_pendingEvents)
            {
                events = new List<FileSystemEventArgs>(_pendingEvents);
                _pendingEvents.Clear();
                rescan = _rescanNeeded;
                _rescanNeeded = false;
            }

            var addedFiles = new List<PackFile>();
            var keysToRemove = new List<string>();
            var changedFiles = new List<PackFile>();

            // Before the new name is taken for a new file
            if (events.Count > 0 || rescan)
                FollowRenamedProjectFile();

            foreach (var e in events)
            {
                switch (e.ChangeType)
                {
                    case WatcherChangeTypes.Created:
                        HandleExternalCreated(e.FullPath, addedFiles, changedFiles);
                        break;
                    case WatcherChangeTypes.Changed:
                        HandleExternalChanged(e.FullPath, changedFiles);
                        break;
                    case WatcherChangeTypes.Deleted:
                        CollectExternalDeleted(e.FullPath, keysToRemove);
                        break;
                    case WatcherChangeTypes.Renamed:
                        var renamedArgs = (RenamedEventArgs)e;
                        CollectExternalDeleted(renamedArgs.OldFullPath, keysToRemove);
                        HandleExternalCreated(renamedArgs.FullPath, addedFiles, changedFiles);
                        break;
                }
            }

            if (rescan)
                Rescan(addedFiles, keysToRemove, changedFiles);

            // Deduplicate keys: chatty/duplicate watcher events (or a folder delete
            // combined with a child delete) can collect the same key more than once.
            var distinctKeysToRemove = keysToRemove.Distinct().ToList();
            var removedFiles = distinctKeysToRemove.Select(k => _fileList[k]).ToList();
            foreach (var key in distinctKeysToRemove)
                _fileList.Remove(key);
            if (removedFiles.Count > 0)
                FilesRemovedExternally?.Invoke(this, new SystemFolderContainerFilesRemovedEventArgs(removedFiles, distinctKeysToRemove));

            if (addedFiles.Count > 0)
                FilesAddedExternally?.Invoke(this, new SystemFolderContainerFilesChangedEventArgs(addedFiles));

            var stillTracked = changedFiles.Where(x => !removedFiles.Contains(x)).ToList();
            if (stillTracked.Count > 0)
                FilesChangedExternally?.Invoke(this, new SystemFolderContainerFilesChangedEventArgs(stillTracked));
        }

        // Compares the whole folder with the files the project has
        private void Rescan(List<PackFile> addedFiles, List<string> keysToRemove, List<PackFile> changedFiles)
        {
            try
            {
                // A drive that went away is not a project whose files were all deleted
                if (!_fileSystemAccess.DirectoryExists(FolderPath))
                {
                    _logger.Here().Warning($"'{FolderPath}' can't be reached; the project keeps the files it had");
                    return;
                }

                // Some errors stop the watcher. Before the scan, so nothing that changes after it is missed.
                if (_watcher is { EnableRaisingEvents: false })
                    _watcher.EnableRaisingEvents = true;

                var onDisk = _fileSystemAccess.DirectoryGetFiles(FolderPath, "*.*", SearchOption.AllDirectories);
                foreach (var path in onDisk)
                    HandleExternalCreated(path, addedFiles, changedFiles);
                keysToRemove.AddRange(_fileList.Keys.Where(x => !_fileSystemAccess.FileExists(Path.Combine(FolderPath, x))));
            }
            catch (Exception ex)
            {
                _logger.Here().Error(ex, $"Reading '{FolderPath}' again failed; the project may not show what is on disk");
            }
        }

        // An output pack that was in the folder when the project was opened is one of its files, and is kept up to date
        // without reporting a change
        private bool IsOwnOutput(string absolutePath)
        {
            if (!IsOutputPath(absolutePath))
                return false;
            if (FindFile(Path.GetRelativePath(FolderPath, absolutePath)) is { } file)
                RefreshIfChangedOnDisk(file, absolutePath, []);
            return true;
        }

        private void HandleExternalCreated(string absolutePath, List<PackFile> addedFiles, List<PackFile> changedFiles)
        {
            if (IsOwnOutput(absolutePath))
                return;
            if (ProjectFile.IsExcludedFromProject(Path.GetRelativePath(FolderPath, absolutePath)))
                return;

            // If this is a directory, scan and add all files within it
            if (_fileSystemAccess.DirectoryExists(absolutePath) && !_fileSystemAccess.FileExists(absolutePath))
            {
                try
                {
                    var filesInDir = _fileSystemAccess.DirectoryGetFiles(absolutePath, "*.*", SearchOption.AllDirectories);
                    foreach (var filePath in filesInDir)
                    {
                        HandleExternalCreated(filePath, addedFiles, changedFiles);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Here().Warning($"Failed to scan externally created directory '{absolutePath}': {ex.Message}");
                }
                return;
            }

            var relativePath = Path.GetRelativePath(FolderPath, absolutePath);
            var normalizedPath = PathNormalization.NormalizeFileName(relativePath);
            if (IsOwnProjectFile(normalizedPath))
                return;

            // Already tracked: the file was replaced (git and many tools delete or rename over a file instead of writing into it).
            // Keep the same PackFile, so editors holding it stay attached.
            if (_fileList.TryGetValue(normalizedPath, out var existing))
            {
                RefreshIfChangedOnDisk(existing, absolutePath, changedFiles);
                return;
            }

            // Created and gone again within the batch, like the temp file a program saves through
            if (!_fileSystemAccess.FileExists(absolutePath))
                return;

            try
            {
                var fileName = Path.GetFileName(absolutePath);
                var packFile = new PackFile(fileName, new FileSystemSource(absolutePath));
                _fileList[normalizedPath] = packFile;
                addedFiles.Add(packFile);
            }
            catch (Exception ex)
            {
                // File may be locked or still being written by another process
                _logger.Here().Warning($"Failed to add externally created file '{absolutePath}': {ex.Message}");
            }
        }

        // Written into by another program. Directories and files the project doesn't have are left to Created.
        private void HandleExternalChanged(string absolutePath, List<PackFile> changedFiles)
        {
            if (IsOwnOutput(absolutePath))
                return;

            var relativePath = Path.GetRelativePath(FolderPath, absolutePath);
            if (ProjectFile.IsExcludedFromProject(relativePath))
                return;

            var normalizedPath = PathNormalization.NormalizeFileName(relativePath);
            if (IsOwnProjectFile(normalizedPath))
                return;

            if (_fileList.TryGetValue(normalizedPath, out var file))
                RefreshIfChangedOnDisk(file, absolutePath, changedFiles);
        }

        // The watcher reports AE's own changes too, after AE made them. AE's writes give the file a new source after writing,
        // so this finds the source still matching the disk; a file AE deleted or moved is no longer in the list under its
        // old path.
        private void RefreshIfChangedOnDisk(PackFile file, string absolutePath, List<PackFile> changedFiles)
        {
            try
            {
                if (!_fileSystemAccess.FileExists(absolutePath))
                    return;
                if (file.DataSource is FileSystemSource source && source.MatchesFileOnDisk(absolutePath))
                    return;

                file.DataSource = new FileSystemSource(absolutePath);
                if (!changedFiles.Contains(file))
                    changedFiles.Add(file);
            }
            catch (Exception ex)
            {
                // File may be locked or still being written by another process; its next write reports it again
                _logger.Here().Warning($"Failed to refresh externally changed file '{absolutePath}': {ex.Message}");
            }
        }

        private void CollectExternalDeleted(string absolutePath, List<string> keysToRemove)
        {
            var relativePath = Path.GetRelativePath(FolderPath, absolutePath);
            var normalizedPath = PathNormalization.NormalizeFileName(relativePath);
            if (IsOwnProjectFile(normalizedPath))
                return;

            // A file that is back on disk by the time the batch runs was replaced, not deleted: git restore, checkout and
            // reset delete a file and create it again, so both events usually land in one batch. Keep it.
            if (_fileList.ContainsKey(normalizedPath))
            {
                if (!_fileSystemAccess.FileExists(absolutePath))
                    keysToRemove.Add(normalizedPath);
                return;
            }

            // Handle folder deletion — collect all files with this prefix
            var folderPrefix = normalizedPath + "\\";
            var matchingKeys = _fileList.Keys
                .Where(k => k.StartsWith(folderPrefix, StringComparison.InvariantCultureIgnoreCase))
                .Where(k => !_fileSystemAccess.FileExists(Path.Combine(FolderPath, k)))
                .ToList();

            keysToRemove.AddRange(matchingKeys);
        }

        // --- IDisposable ---

        public virtual void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
            }
            _debounceTimer?.Dispose();
            _debounceTimer = null;
            _fileList.Clear();
        }
    }

    internal class SystemFolderContainerFilesChangedEventArgs(List<PackFile> files) : EventArgs
    {
        public List<PackFile> Files { get; } = files;
    }

    internal class SystemFolderContainerFilesRemovedEventArgs(List<PackFile> files, List<string> paths) : SystemFolderContainerFilesChangedEventArgs(files)
    {
        public List<string> Paths { get; } = paths;
    }
}
