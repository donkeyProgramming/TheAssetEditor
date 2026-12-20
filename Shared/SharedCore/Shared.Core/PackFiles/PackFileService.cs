using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Shared.Core.PackFiles
{
    class PackFileService : IPackFileService
    {
        private readonly ILogger _logger = Logging.Create<PackFileService>();
        private readonly IGlobalEventHub? _globalEventHub;
        private readonly ApplicationSettingsService _settingsService;

        private readonly List<IPackFileContainerInternal> _packFileContainers = [];
        private IWritablePackFileContainer? _packFileContainerSelectedForEdit;
        private PackFileChangeSet? _recording;

        private readonly IMessageDialogs _messageDialogs;

        public bool EnableFileLookUpEvents { get; set; } = false;

        // Only tests turn this off, to open a pack without the game's own
        internal bool EnforceGameFilesMustBeLoaded { get; set; } = true;

        public PackFileService(IGlobalEventHub? globalEventHub, IMessageDialogs messageDialogs, ApplicationSettingsService settingsService)
        {
            _globalEventHub = globalEventHub;
            _messageDialogs = messageDialogs;
            _settingsService = settingsService;
        }

        internal static IPackFileContainerInternal CastContainer(IPackFileContainer container) => (IPackFileContainerInternal)container;

        private static IWritablePackFileContainer RequireWritable(IPackFileContainer container, string action, GameInformation game)
        {
            GameInformationDatabase.ValidateGame(game, container.PackFileSettings.Game);
            return container is IWritablePackFileContainer { IsReadOnly: false } writable ? writable : throw new Exception($"Can not {action} readonly pack file");
        }

        public List<IPackFileContainer> GetAllPackfileContainers() => _packFileContainers.Cast<IPackFileContainer>().ToList();

        public List<IPackFileContainer> GetProjects() => GetWritableContainers(PackFileContainerType.SystemFolder).ToList();

        public List<IPackFileContainer> GetUnsavedPacks() => GetWritableContainers(PackFileContainerType.Normal).Where(HasUnsavedChanges).ToList();

        private IEnumerable<IPackFileContainer> GetWritableContainers(PackFileContainerType containerType) => _packFileContainers
            .Where(x => x.ContainerType == containerType && x.IsReadOnly == false && x.IsCaPackFile == false);

        public List<IPackFileContainer> GetActiveGamePackFileContainers() =>
            GetContainersForActiveGame().Cast<IPackFileContainer>().ToList();

        private IEnumerable<IPackFileContainerInternal> GetContainersForActiveGame()
        {
            var game = _settingsService.CurrentSettings.CurrentGame;
            return _packFileContainers.Where(container => container.PackFileSettings.Game == game);
        }

        public bool IsPackFileLoaded(string packFilePath)
        {
            if (string.IsNullOrWhiteSpace(packFilePath))
                return false;

            var normalizedPath = NormalizeSystemPath(packFilePath);
            foreach (var container in _packFileContainers)
            {
                if (PathsEqual(container.SystemFilePath, normalizedPath))
                    return true;

                var sourcePackFilePaths = container switch
                {
                    PackFileContainer packFileContainer => packFileContainer.SourcePackFilePaths,
                    CachedPackFileContainer cachedPackFileContainer => cachedPackFileContainer.SourcePackFilePaths,
                    _ => []
                };

                if (sourcePackFilePaths.Any(path => PathsEqual(path, normalizedPath)))
                    return true;
            }

            return false;
        }

        public IPackFileContainer? AddContainer(IPackFileContainer container, bool setToMainPackIfFirst = false)
        {
            var pf = CastContainer(container);

            GameInformation gameInformation;
            if (pf.IsCaPackFile && pf.IsReadOnly)
                gameInformation = GameInformationDatabase.GetGameById(pf.PackFileSettings.Game);
            else
                gameInformation = _settingsService.GameInformation;

            GameInformationDatabase.ValidateGame(gameInformation, pf.PackFileSettings.Game);
            if (EnforceGameFilesMustBeLoaded)
            {
                var caPacksLoaded = _packFileContainers.Count(x => x.IsCaPackFile && x.PackFileSettings.Game == gameInformation.Game);
                if (caPacksLoaded == 0 && pf.IsCaPackFile == false)
                {
                    _logger.Here().Warning($"Rejected loading pack file '{DescribeContainer(pf)}' because no CA pack files are loaded yet");
                    _messageDialogs.ShowDialogBox("You are trying to load a pack file before loading CA packfile. Most editors EXPECT the CA packfiles to be loaded and will cause issues if they are not.\nFile not loaded!", "Error");
                    return null;
                }
            }

            // Check if already added! Normalize paths so the same pack loaded via a
            // differently-cased or non-canonical path is still detected as a duplicate.
            if (string.IsNullOrEmpty(pf.SystemFilePath) == false)
            {
                var newPath = NormalizeSystemPath(pf.SystemFilePath);
                foreach (var packFile in _packFileContainers)
                {
                    if (string.IsNullOrEmpty(packFile.SystemFilePath))
                        continue;

                    if (NormalizeSystemPath(packFile.SystemFilePath) == newPath)
                    {
                        _logger.Here().Warning($"Rejected loading duplicate pack file '{packFile.SystemFilePath}'");
                        _messageDialogs.ShowDialogBox($"Pack file \"{packFile.SystemFilePath}\" is already loaded.", "Error");
                        return null;
                    }
                }
            }

            AddContainerInternal(pf, setToMainPackIfFirst);
            return pf;
        }

        void AddContainerInternal(IPackFileContainerInternal container, bool setToMainPackIfFirst = false)
        {
            _packFileContainers.Add(container);
            if (container is SystemFolderContainer systemFolderContainer)
            {
                systemFolderContainer.FilesAddedExternally += OnSystemFolderContainerFilesAddedExternally;
                systemFolderContainer.FilesRemovedExternally += OnSystemFolderContainerFilesRemovedExternally;
                systemFolderContainer.FilesChangedExternally += OnSystemFolderContainerFilesChangedExternally;
                systemFolderContainer.Renamed += OnSystemFolderContainerRenamed;
            }

            var notCaPacksLoaded = _packFileContainers.Count(x => !x.IsCaPackFile);
            _logger.Here().Information($"Added pack file container '{DescribeContainer(container)}' (CA:{container.IsCaPackFile}). Loaded containers: {_packFileContainers.Count}, editable containers: {notCaPacksLoaded}");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerAddedEvent(container));

            // A read-only pack can't be the editable one; SetEditablePack would throw after it was already added
            if (container.IsCaPackFile == false && container.IsReadOnly == false && setToMainPackIfFirst)
            {
                _logger.Here().Information($"Setting '{DescribeContainer(container)}' as editable pack after load");
                SetEditablePack(container);
            }
        }

        public IPackFileContainer CreateNewPackFileContainer(string name, PackFileCAType type, bool setEditablePack = false)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new Exception("Name can not be empty");

            var information = _settingsService.GameInformation;
            var packFileVersion = information.GetPackFileVersion(type);
            var versionString = PackFileVersionConverter.ToString(packFileVersion);
            var newPackFile = PackFileContainer.CreatePackFile(name, information.Game, null, packFileVersion);
            newPackFile.Header.ByteMask = (int)type;

            _logger.Here().Information($"Creating new pack file container '{name}' with version '{versionString}' and type '{type}'");
            AddContainerInternal(newPackFile, setEditablePack);

            return newPackFile;
        }

        public void AddFilesToPack(IPackFileContainer container, List<NewPackFileEntry> newFiles)
        {
            var pf = RequireWritable(container, "add files to", _settingsService.GameInformation);

            _logger.Here().Information($"Adding {newFiles.Count} file(s) to '{DescribeContainer(pf)}'");
            var newPaths = new HashSet<string>();
            var replaced = new Dictionary<PackFile, PackFile>();
            foreach (var entry in newFiles)
            {
                var path = PathNormalization.NormalizeFileName(JoinPath(entry.DirectoyPath, entry.PackFile.Name));
                if (IsOwnProjectFile(pf, path))
                    throw new PackPathTakenException(path);
                RequireValidPath(pf, path);

                var existing = pf.FindFile(path);
                if (existing == null)
                    newPaths.Add(path);
                else if (existing != entry.PackFile)
                    replaced[existing] = entry.PackFile;
            }

            var addedFiles = _recording == null ? pf.AddFiles(newFiles) : AddRecordedFiles(_recording, pf, newFiles, newPaths, replaced.Keys);
            _logger.Here().Information($"Added {addedFiles.Count} file(s) to '{DescribeContainer(pf)}'");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesAddedEvent(pf, addedFiles) { ReplacedFiles = replaced });
        }

        private List<PackFile> AddRecordedFiles(PackFileChangeSet recording, IWritablePackFileContainer container, List<NewPackFileEntry> newFiles, IEnumerable<string> newPaths, IEnumerable<PackFile> filesToReplace)
        {
            recording.NoteNewFolders(container, newPaths);

            var replaced = new List<RemovedItem>();
            List<PackFile> added;
            try
            {
                foreach (var file in filesToReplace)
                {
                    var removed = TryRemoveReplaced(container, file);
                    if (removed != null)
                        replaced.Add(removed);
                }
                added = container.AddFiles(newFiles);
            }
            catch
            {
                // The files before the one that failed may already be there
                foreach (var item in replaced.Where(x => !container.ContainsFile(x.Path)))
                    container.Restore(item);
                RecordAdded(recording, container, newPaths.Where(container.ContainsFile), replaced.Where(x => container.FindFile(x.Path) != x.Files[x.Path]));
                throw;
            }

            RecordAdded(recording, container, newPaths, replaced);
            return added;
        }

        // Null when the project is on a drive without a Recycle Bin: the file is then overwritten, and Undo can't bring it back
        private RemovedItem? TryRemoveReplaced(IWritablePackFileContainer container, PackFile file)
        {
            try
            {
                return container.DeleteFile(file);
            }
            catch (IOException exception)
            {
                _logger.Here().Warning(exception, $"'{DescribeFile(container, file)}' can't be recycled, so it is overwritten");
                return null;
            }
        }

        private void RecordAdded(PackFileChangeSet recording, IWritablePackFileContainer container, IEnumerable<string> newPaths, IEnumerable<RemovedItem> replaced)
        {
            foreach (var item in replaced)
                recording.Add(new ReplacedFile(this, container, item));
            foreach (var path in newPaths)
                recording.AddFile(container, path);
        }

        public void CreateFolder(IPackFileContainer pf, string path)
        {
            var container = RequireWritable(pf, "create folders in", _settingsService.GameInformation);
            RequireValidPath(container, PathNormalization.NormalizeFileName(path));
            RequireFree(container, path);

            _logger.Here().Information($"Created folder '{path}' in '{DescribeContainer(container)}'");
            _recording?.Add(new CreatedFolder(this, container, path));
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFolderAddedEvent(container, path));
        }

        public void CopyFileFromOtherPackFile(IPackFileContainer source, string path, IPackFileContainer target)
        {
            var sourceContainer = CastContainer(source);
            GameInformationDatabase.GetGameById(source.PackFileSettings.Game);
            var targetContainer = RequireWritable(target, "add files to", _settingsService.GameInformation);
            var lowerPath = PathNormalization.NormalizeFileName(path);
            var file = sourceContainer.FindFile(lowerPath);
            if (file != null)
            {
                var data = file.DataSource.ReadData();
                var newFile = new PackFile(file.Name, new MemorySource(data));
                AddFilesToPack(targetContainer, [new NewPackFileEntry(Path.GetDirectoryName(lowerPath) ?? "", newFile)]);
                _logger.Here().Information($"Copied '{lowerPath}' from '{DescribeContainer(sourceContainer)}' to '{DescribeContainer(targetContainer)}'");
            }
            else
            {
                _logger.Here().Warning($"Unable to copy '{lowerPath}' from '{DescribeContainer(sourceContainer)}' because the file was not found");
            }
        }

        public void SetEditablePack(IPackFileContainer? pf)
        {
            _packFileContainerSelectedForEdit = pf != null ? RequireWritable(pf, "edit", _settingsService.GameInformation) : null;
            _logger.Here().Information($"Editable pack set to '{DescribeContainer(_packFileContainerSelectedForEdit)}'");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerSetAsMainEditableEvent(pf));
        }

        public IPackFileContainer? GetEditablePack() => _packFileContainerSelectedForEdit;

        public void UnloadPackContainer(IPackFileContainer pf)
        {
            var container = CastContainer(pf);
            _logger.Here().Information($"Unload requested for pack file container '{DescribeContainer(container)}'");
            var e = new BeforePackFileContainerRemovedEvent(container);
            _globalEventHub?.PublishGlobalEvent(e);

            if (e.AllowClose == false)
            {
                _logger.Here().Information($"Unload cancelled for pack file container '{DescribeContainer(container)}'");
                return;
            }

            _globalEventHub?.PublishGlobalEvent(new PackFileContainerRemovingEvent(container));

            if (container is SystemFolderContainer systemFolderContainer)
            {
                systemFolderContainer.FilesAddedExternally -= OnSystemFolderContainerFilesAddedExternally;
                systemFolderContainer.FilesRemovedExternally -= OnSystemFolderContainerFilesRemovedExternally;
                systemFolderContainer.FilesChangedExternally -= OnSystemFolderContainerFilesChangedExternally;
                systemFolderContainer.Renamed -= OnSystemFolderContainerRenamed;
            }

            _packFileContainers.Remove(container);
            if (_packFileContainerSelectedForEdit == container)
                SetEditablePack(null);

            _logger.Here().Information($"Unloaded pack file container '{DescribeContainer(container)}'. Remaining containers: {_packFileContainers.Count}");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerRemovedEvent(container));

            if (container is IDisposable disposable)
                disposable.Dispose();
        }

        public bool HasChangedOnDisk(IPackFileContainer pf)
        {
            if (pf is PackEditingContainer packBeingEdited)
                return packBeingEdited.HasChangedOnDisk();
            return CastContainer(pf) is PackFileContainer container && container.HasChangedOnDisk();
        }

        public bool HasUnsavedChanges(IPackFileContainer pf)
        {
            if (pf is PackEditingContainer packBeingEdited)
                return packBeingEdited.HasUnsavedChanges();
            return CastContainer(pf) is PackFileContainer container && container.HasUnsavedChanges();
        }

        public bool IsChanged(IPackFileContainer pf, string filePath) => CastContainer(pf) is IWritablePackFileContainer container && container.IsChanged(filePath);

        public List<string> GetChangedPaths(IPackFileContainer pf) => CastContainer(pf) is IWritablePackFileContainer container ? container.GetChangedPaths() : [];

        public void ReloadPackContainer(IPackFileContainer pf)
        {
            var gameInformation = _settingsService.GameInformation;
            GameInformationDatabase.ValidateGame(gameInformation, pf.PackFileSettings.Game);

            _logger.Here().Information($"Reloading '{DescribeContainer(pf)}' from disk");
            List<PackFile> keptUnsaved;
            if (pf is PackEditingContainer packBeingEdited)
                keptUnsaved = packBeingEdited.ReloadFromPack(gameInformation.Game);
            else if (CastContainer(pf) is PackFileContainer container)
                keptUnsaved = container.ReloadFromDisk(gameInformation.Game);
            else
                throw new InvalidOperationException($"Only packs opened from a .pack file can be reloaded ('{DescribeContainer(pf)}')");

            _logger.Here().Information($"Reloaded '{DescribeContainer(pf)}': {pf.GetFileCount()} files, {keptUnsaved.Count} unsaved AE edit(s) kept");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerReloadedEvent(pf, keptUnsaved));
        }

        private void OnSystemFolderContainerFilesAddedExternally(object? sender, SystemFolderContainerFilesChangedEventArgs e)
        {
            if (sender is IPackFileContainer container)
                _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesAddedEvent(container, e.Files));
        }

        private void OnSystemFolderContainerFilesRemovedExternally(object? sender, SystemFolderContainerFilesRemovedEventArgs e)
        {
            if (sender is IPackFileContainer container)
                _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesRemovedEvent(container, e.Files, e.Paths, FileRemovalReason.RemovedOnDisk));
        }

        // Editors with one of the files open reload it (ChangedOnDisk); anything showing them refreshes (FilesUpdated)
        private void OnSystemFolderContainerFilesChangedExternally(object? sender, SystemFolderContainerFilesChangedEventArgs e)
        {
            if (sender is not IPackFileContainer container)
                return;

            _logger.Here().Information($"{e.Files.Count} file(s) in '{DescribeContainer(container)}' changed on disk: {string.Join(", ", e.Files.Take(5).Select(x => DescribeFile(container, x)))}");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesChangedOnDiskEvent(container, e.Files));
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesUpdatedEvent(container, e.Files));
        }

        private void OnSystemFolderContainerRenamed(object? sender, EventArgs e)
        {
            if (sender is not IPackFileContainer container)
                return;

            _logger.Here().Information($"'{DescribeContainer(container)}' was renamed on disk");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerRenamedEvent(container));
        }

        public List<(string FileName, PackFile Pack)> FindAllWithExtention(string extention, IPackFileContainer? pf = null)
        {
            if (pf != null)
            {
                var container = CastContainer(pf);
                return container.FindAllWithExtention(extention);
            }

            var output = new List<(string, PackFile)>();
            foreach (var instance in GetContainersForActiveGame())
                output.AddRange(instance.FindAllWithExtention(extention));
            return output;
        }

        public void DeleteFolder(IPackFileContainer pf, string folder)
        {
            var container = RequireWritable(pf, "delete folder inside", _settingsService.GameInformation);

            _logger.Here().Information($"Deleting folder '{folder}' from '{DescribeContainer(container)}'");
            var removed = container.DeleteFolder(folder);
            _recording?.AddDeleted(container, removed);
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFolderRemovedEvent(container, folder, [.. removed.Files.Values]));
        }

        public void DeleteFile(IPackFileContainer pf, PackFile file)
        {
            var container = RequireWritable(pf, "delete files inside", _settingsService.GameInformation);

            var path = container.GetFullPath(file);
            if (path == null)
            {
                _logger.Here().Warning($"Can't delete '{file.Name}': it is not in '{DescribeContainer(container)}'");
                return;
            }

            _logger.Here().Information($"Deleting file '{path}' from '{DescribeContainer(container)}'");
            var removed = container.DeleteFile(file)!;
            _recording?.AddDeleted(container, removed);
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesRemovedEvent(container, [file], [path]));
        }

        public void MoveFile(IPackFileContainer pf, PackFile file, string newFolderPath, bool replaceFile = false)
        {
            var container = RequireWritable(pf, "move files inside", _settingsService.GameInformation);

            var oldPath = container.GetFullPath(file) ?? throw new Exception($"Can't move '{file.Name}': it is not in '{DescribeContainer(container)}'");
            var newPath = JoinPath(newFolderPath, file.Name);
            if (IsSamePath(oldPath, newPath))
                return;

            var replaced = replaceFile ? container.FindFile(newPath) : null;
            if (replaced == null)
                RequireFree(container, newPath);

            var removed = replaced == null ? null : TryRemoveReplaced(container, replaced);
            try
            {
                container.MoveFile(file, newFolderPath, replace: replaced != null && removed == null);
            }
            catch when (removed != null)
            {
                container.Restore(removed);
                throw;
            }

            if (removed != null)
                _recording?.AddDeleted(container, removed);
            _recording?.Add(new MovedItem(this, container, oldPath, newPath, isFolder: false));
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesRemovedEvent(container, [file], [oldPath], FileRemovalReason.Moved));
            _logger.Here().Information($"Moved file '{oldPath}' to '{newFolderPath}' in '{DescribeContainer(container)}'{(replaced != null ? ", replacing the file there" : "")}");
            var replacedFiles = new Dictionary<PackFile, PackFile>();
            if (replaced != null)
                replacedFiles[replaced] = file;
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesAddedEvent(container, [file]) { ReplacedFiles = replacedFiles });
        }

        public void RenameDirectory(IPackFileContainer pf, string currentNodeName, string newName)
        {
            var container = RequireWritable(pf, "rename in", _settingsService.GameInformation);

            if (string.IsNullOrWhiteSpace(newName))
                throw new Exception("Name can not be empty");

            var requestedPath = JoinPath(Path.GetDirectoryName(currentNodeName), newName);
            if (IsSamePath(currentNodeName, requestedPath))
                return;
            RequireFree(container, requestedPath);

            var newNodePath = container.RenameDirectory(currentNodeName, newName);
            _recording?.Add(new MovedItem(this, container, currentNodeName, newNodePath, isFolder: true));
            _logger.Here().Information($"Renamed directory '{currentNodeName}' to '{newNodePath}' in '{DescribeContainer(container)}'");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFolderRenamedEvent(container, currentNodeName, newNodePath));
        }

        public void RenameFile(IPackFileContainer pf, PackFile file, string newName)
        {
            var container = RequireWritable(pf, "rename file in", _settingsService.GameInformation);

            if (string.IsNullOrWhiteSpace(newName))
                throw new Exception("Name can not be empty");

            var previousPath = container.GetFullPath(file) ?? file.Name;
            var requestedPath = JoinPath(Path.GetDirectoryName(previousPath), newName);
            if (IsSamePath(previousPath, requestedPath) == false)
                RequireFree(container, requestedPath);

            // Paths are in lower case, so this keeps the capitals of the old name for Undo
            var previousNamePath = JoinPath(Path.GetDirectoryName(previousPath), file.Name);
            container.RenameFile(file, newName);
            if (previousNamePath != requestedPath)
                _recording?.Add(new MovedItem(this, container, previousNamePath, requestedPath, isFolder: false));
            var newPath = DescribeFile(container, file);
            _logger.Here().Information($"Renamed file '{previousPath}' to '{newPath}' in '{DescribeContainer(container)}'");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFileRenamedEvent(container, file, previousPath, newPath));
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesUpdatedEvent(container, [file]));
        }

        public PackFileChangeSet RecordChanges(params string[] existingFolders)
        {
            if (_recording != null)
                return new PackFileChangeSet(this, existingFolders, () => { });

            _recording = new PackFileChangeSet(this, existingFolders, () => _recording = null);
            return _recording;
        }

        internal RemovedItem Remove(IPackFileContainer pf, string path)
        {
            var container = RequireWritable(pf, "delete files inside", _settingsService.GameInformation);

            var file = container.FindFile(path);
            if (file != null)
            {
                _logger.Here().Information($"Removing file '{path}' from '{DescribeContainer(container)}'");
                var removedFile = container.DeleteFile(file)!;
                _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesRemovedEvent(container, [file], [removedFile.Path]));
                return removedFile;
            }

            _logger.Here().Information($"Removing folder '{path}' from '{DescribeContainer(container)}'");
            var removed = container.DeleteFolder(path);
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFolderRemovedEvent(container, path, [.. removed.Files.Values]));
            return removed;
        }

        internal RemovedItem? Restore(IPackFileContainer pf, RemovedItem item, bool replaceFile = false)
        {
            var container = RequireWritable(pf, "add files to", _settingsService.GameInformation);

            var existing = replaceFile ? container.FindFile(item.Path) : null;
            var replaced = existing == null ? null : container.DeleteFile(existing);
            try
            {
                container.Restore(item);
            }
            catch when (replaced != null)
            {
                container.Restore(replaced);
                throw;
            }

            _logger.Here().Information($"Restored '{item.Path}' in '{DescribeContainer(container)}'");
            if (item.IsFolder)
                _globalEventHub?.PublishGlobalEvent(new PackFileContainerFolderAddedEvent(container, item.Path));

            var files = item.Files.Where(x => container.FindFile(x.Key) == x.Value).Select(x => x.Value).ToList();
            var replacedFiles = new Dictionary<PackFile, PackFile>();
            if (existing != null)
                replacedFiles[existing] = item.Files[item.Path];
            if (files.Count > 0)
                _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesAddedEvent(container, files) { ReplacedFiles = replacedFiles });
            return replaced;
        }

        internal void MoveTo(IPackFileContainer container, string path, string newPath, bool isFolder)
        {
            if (isFolder)
            {
                RenameDirectory(container, path, Path.GetFileName(newPath));
                return;
            }

            var file = container.FindFile(path)!;
            var newFolder = Path.GetDirectoryName(newPath) ?? "";
            if (IsSamePath(Path.GetDirectoryName(path) ?? "", newFolder))
                RenameFile(container, file, Path.GetFileName(newPath));
            else
                MoveFile(container, file, newFolder);
        }

        public bool IsPathTaken(IPackFileContainer pf, string path)
        {
            var normalizedPath = PathNormalization.NormalizeFileName(path);
            return IsOwnProjectFile(pf, normalizedPath) || pf.ContainsFile(normalizedPath) || pf.GetAllFiles().Keys.Any(x => x.StartsWith(normalizedPath + '\\', StringComparison.OrdinalIgnoreCase));
        }

        // On disk but not one of the project's files, so a file added there would replace the settings unseen
        private static bool IsOwnProjectFile(IPackFileContainer pf, string path) => pf is SystemFolderContainer project && project.IsOwnProjectFile(path);

        // A .pack can hold any path, but a project's files are on disk
        private static void RequireValidPath(IPackFileContainer pf, string path)
        {
            if (pf is SystemFolderContainer project)
                project.RequireValidPath(path);
        }

        private void RequireFree(IPackFileContainer container, string path)
        {
            if (IsPathTaken(container, path))
                throw new PackPathTakenException(path);
        }

        private static string JoinPath(string? folder, string name)
        {
            var directory = PathNormalization.NormalizeDirectoryPath(folder);
            return directory.Length == 0 ? name.Trim() : directory + '\\' + name.Trim();
        }

        private static bool IsSamePath(string a, string b) => PathNormalization.NormalizeFileName(a) == PathNormalization.NormalizeFileName(b);

        public void SaveFile(PackFile file, byte[] data)
        {
            var pf = _packFileContainerSelectedForEdit;
            if (pf == null)
                throw new Exception("No editable pack file is set");
            var gameInformation = _settingsService.GameInformation;
            GameInformationDatabase.ValidateGame(gameInformation, pf.PackFileSettings.Game);
            if (pf.IsReadOnly)
                throw new Exception("Can not save readonly pack file");

            _logger.Here().Information($"Saving file '{DescribeFile(pf, file)}' to '{DescribeContainer(pf)}' ({data.Length} bytes)");
            pf.SaveFileData(file, data);
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerFilesUpdatedEvent(pf, [file]));
            _globalEventHub?.PublishGlobalEvent(new PackFileSavedEvent(file));
        }

        public void SavePackContainer(IPackFileContainer pf, string path, bool createBackup)
        {
            var gameInformation = _settingsService.GameInformation;
            var container = RequireWritable(pf, "save", gameInformation);

            _logger.Here().Information($"Saving pack file container '{DescribeContainer(container)}' to '{path}' (CreateBackup:{createBackup}, Game:{gameInformation.DisplayName})");
            var name = container.Name;
            container.SaveToDisk(path, createBackup, gameInformation);
            _logger.Here().Information($"Saved pack file container '{DescribeContainer(container)}' to '{path}'");
            _globalEventHub?.PublishGlobalEvent(new PackFileContainerSavedEvent(container));

            // Save As gives a pack being edited the name of its new file
            if (container.Name != name)
                _globalEventHub?.PublishGlobalEvent(new PackFileContainerRenamedEvent(container));
        }

        public IPackFileContainer? GetPackFileContainer(PackFile file)
        {
            var found = ResolveFile(file);
            if (found != null)
                return found.Value.Container;

            _logger.Here().Warning($"Unknown packfile container for file '{file.Name}'");
            return null;
        }

        // Never by name alone: a mod file is often named like a vanilla one, and editors save to the path this gives
        (IPackFileContainerInternal Container, string Path)? ResolveFile(PackFile file)
        {
            foreach (var pf in _packFileContainers)
            {
                var path = pf.GetFullPath(file);
                if (path != null)
                    return (pf, path);
            }

            return null;
        }

        public PackFile? FindFile(string path, IPackFileContainer? container = null)
        {
            if (container == null)
            {
                var activeGame = _settingsService.CurrentSettings.CurrentGame;
                for (var i = _packFileContainers.Count - 1; i >= 0; i--)
                {
                    var candidate = _packFileContainers[i];
                    if (candidate.PackFileSettings.Game != activeGame)
                        continue;

                    var result = candidate.FindFile(path);
                    if (result != null)
                    {
                        if (EnableFileLookUpEvents)
                            _globalEventHub?.PublishGlobalEvent(new PackFileLookUpEvent(path, _packFileContainers[i], true));
                        return result;
                    }
                }
            }
            else
            {
                var concreteContainer = CastContainer(container);
                var result = concreteContainer.FindFile(path);
                if (result != null)
                {
                    if (EnableFileLookUpEvents)
                        _globalEventHub?.PublishGlobalEvent(new PackFileLookUpEvent(path, concreteContainer, true));
                    return result;
                }
            }

            if (EnableFileLookUpEvents)
                _globalEventHub?.PublishGlobalEvent(new PackFileLookUpEvent(path, null, false));
            return null;
        }

        public string? TryGetFullPath(PackFile file) => ResolveFile(file)?.Path;

        public string GetFullPath(PackFile file, IPackFileContainer? container = null)
        {
            if (container == null)
            {
                var found = ResolveFile(file);
                if (found != null)
                    return found.Value.Path;
            }
            else
            {
                var concreteContainer = CastContainer(container);
                var res = concreteContainer.GetFullPath(file);
                if (res != null)
                    return res;
            }

            _logger.Here().Warning($"Unable to resolve full path for file '{file.Name}'");
            throw new Exception("Unknown path for " + file.Name);
        }

        private static string DescribeContainer(IPackFileContainer? container)
        {
            if (container == null)
                return "<none>";

            var concreteContainer = CastContainer(container);
            return concreteContainer.SystemFilePath ?? concreteContainer.Name;
        }

        private static string NormalizeSystemPath(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd('\\', '/').ToLowerInvariant();
            }
            catch
            {
                return path.Replace('/', '\\').TrimEnd('\\').Trim().ToLowerInvariant();
            }
        }

        private static bool PathsEqual(string? path, string normalizedPath)
        {
            return string.IsNullOrWhiteSpace(path) == false
                && NormalizeSystemPath(path) == normalizedPath;
        }

        private static string DescribeFile(IPackFileContainer container, PackFile file)
        {
            var concreteContainer = CastContainer(container);
            return concreteContainer.GetFullPath(file) ?? file.Name;
        }
    }

    public record NewPackFileEntry(string DirectoyPath, PackFile PackFile);
}
