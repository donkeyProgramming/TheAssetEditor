using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Shared.Core.Games;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Serialization.CacheDatabase;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Shared.Core.PackFiles.Utility
{
    public interface ISystemFolderContainerFactory
    {
        IPackFileContainer Create(string projectFilePath);
    }

    public class SystemFolderContainerFactory : ISystemFolderContainerFactory
    {
        private readonly IFileSystemAccess _fileSystemAccess;
        private readonly Func<IFileSystemWatcher> _watcherFactory;
        private readonly ApplicationSettingsService _settingsService;
        private readonly IMessageDialogs _messageDialogs;
        private readonly LocalizationManager _localizationManager;

        public SystemFolderContainerFactory(IFileSystemAccess fileSystemAccess, Func<IFileSystemWatcher> watcherFactory, ApplicationSettingsService settingsService, IMessageDialogs messageDialogs, LocalizationManager localizationManager)
        {
            _fileSystemAccess = fileSystemAccess;
            _watcherFactory = watcherFactory;
            _settingsService = settingsService;
            _messageDialogs = messageDialogs;
            _localizationManager = localizationManager;
        }

        public IPackFileContainer Create(string projectFilePath)
        {
            var uiThread = Application.Current is { } app ? new DispatcherSynchronizationContext(app.Dispatcher) : null;
            var game = _settingsService.GameInformation.Game;
            var watcher = _watcherFactory();
            SystemFolderContainer container;
            try
            {
                container = new SystemFolderContainer(projectFilePath, game, _fileSystemAccess, watcher, uiThread);
            }
            catch
            {
                watcher.Dispose();
                throw;
            }
            ReportFilesTooLargeToLoad(container.FilesTooLargeToLoad);
            return container;
        }

        private void ReportFilesTooLargeToLoad(IReadOnlyList<string> files)
        {
            if (files.Count == 0)
                return;

            const int maxListed = 10;
            var list = string.Join("\n", files.Take(maxListed));
            if (files.Count > maxListed)
                list += "\n" + string.Format(_localizationManager.Get("SystemFolder.FilesTooLarge.More"), files.Count - maxListed);

            _messageDialogs.ShowDialogBox(
                string.Format(_localizationManager.Get("SystemFolder.FilesTooLarge.Message"), list),
                _localizationManager.Get("SystemFolder.FilesTooLarge.Title"));
        }
    }


    public interface IPackFileContainerLoader
    {
        IPackFileContainer CreateFromPackFile(PackFileContainerType type, string packFilePath, bool loadAsReadOnly);
        IPackFileContainer? CreateFromGame(PackFileContainerType type);
        IPackFileContainer? CreateFromGame(PackFileContainerType type, Game game);
        IPackFileContainer CreateFromSystemFolder(string folderPath);
        bool IsCaPack(string packFilePath);
    }

    class PackFileContainerLoader : IPackFileContainerLoader
    {
        static private readonly ILogger _logger = Logging.CreateStatic(typeof(PackFileContainerLoader));
        private readonly ApplicationSettingsService _settingsService;
        private readonly IMessageDialogs _messageDialogs;
        private readonly LocalizationManager _localizationManager;
        private readonly IPackFileContainerCacheHelper _packFileContainerCacheHelper;
        private readonly ISystemFolderContainerFactory _systemFolderContainerFactory;

        public PackFileContainerLoader(ApplicationSettingsService settingsService, IMessageDialogs messageDialogs, LocalizationManager localizationManager, IPackFileContainerCacheHelper packFileContainerCacheHelper, ISystemFolderContainerFactory systemFolderContainerFactory)
        {
            _settingsService = settingsService;
            _messageDialogs = messageDialogs;
            _localizationManager = localizationManager;
            _packFileContainerCacheHelper = packFileContainerCacheHelper;
            _systemFolderContainerFactory = systemFolderContainerFactory;
        }

        public IPackFileContainer CreateFromSystemFolder(string packFileSystemPath)
        {
            if (Directory.Exists(packFileSystemPath) == false)
            {
                var location = Assembly.GetEntryAssembly()!.Location;
                var loactionDir = Path.GetDirectoryName(location);
                throw new Exception($"Unable to find folder {packFileSystemPath}. Curret systempath is {loactionDir}");
            }

            return _systemFolderContainerFactory.Create(AssetEditorProjectFileService.GetDefaultPath(packFileSystemPath));
        }

        public IPackFileContainer CreateFromPackFile(PackFileContainerType type, string packFilePath, bool loadAsReadOnly)
        {
            var game = _settingsService.GameInformation.Game;
            var packfileName = Path.GetFileNameWithoutExtension(packFilePath);
            var duplicates = new RecordingDuplicateFileResolver();
            IDuplicateFileResolver duplicateResolver = loadAsReadOnly ? new CustomPackDuplicateFileResolver(_messageDialogs) : duplicates;
            var container = CreateFromCollection(type, packFilePath, [packFilePath], packfileName, loadAsReadOnly, duplicateResolver, game);
            if (container is PackFileContainer packFileContainer)
            {
                packFileContainer.TrackChangesOnDisk();
                if (loadAsReadOnly == false)
                    OpenReadOnlyIfUnsavable(packFileContainer, duplicates.Duplicates);
            }

            // For all supported games, packs with the HasEncryptedData flag set contain only encrypted files
            if (container is PackFileContainer { Header.HasEncryptedData: true } packContainer)
                ValidateGameCompatibility(packContainer, game, packFilePath);

            container.SaveSettings();
            return container;
        }

        // A pack opened for editing has to be one AE can write back, or one that a save won't change
        // beyond the user's edits. Otherwise it opens read-only, and the user hears why before doing any work.
        private void OpenReadOnlyIfUnsavable(PackFileContainer container, IReadOnlyList<string> duplicatePaths)
        {
            var reason = container.WhyCannotBeSaved();
            if (reason == null && duplicatePaths.Count > 0)
                reason = $"it lists {duplicatePaths.Count} file path(s) more than once (e.g. '{duplicatePaths[0]}'), and saving would drop the extra copies";
            if (reason == null)
                return;

            container.IsReadOnly = true;
            _logger.Here().Warning($"Opened '{container.SystemFilePath}' read-only: {reason}");
            _messageDialogs.ShowDialogBox($"'{container.Name}' was opened read-only because AssetEditor can't save it safely: {reason}.", "Opened read-only");
        }

        // A game's own packs are the ones its manifest lists, or without a manifest the ones that aren't mod packs,
        // as when the game's files are loaded.
        public bool IsCaPack(string packFilePath)
        {
            var fullPath = Path.GetFullPath(packFilePath);
            var packFolder = Path.GetDirectoryName(fullPath);
            foreach (var gameDirectory in _settingsService.CurrentSettings.GameDirectories)
            {
                if (string.IsNullOrWhiteSpace(gameDirectory.Path) || Directory.Exists(gameDirectory.Path) == false)
                    continue;

                var gameDataFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDirectory.Path));
                if (string.Equals(gameDataFolder, packFolder, StringComparison.OrdinalIgnoreCase) == false)
                    continue;

                var gamePackPaths = ManifestHelper.GetPackFilesFromManifest(gameDataFolder, out var manifestFileFound);
                if (manifestFileFound)
                    return gamePackPaths.Any(path => string.Equals(Path.GetFullPath(path), fullPath, StringComparison.OrdinalIgnoreCase));

                return IsModPack(fullPath, gameDirectory.Game) == false;
            }

            return false;
        }

        private void ValidateGameCompatibility(PackFileContainer packContainer, Game game, string packFilePath)
        {
            var gameInformation = GameInformationDatabase.GetGameById(game);
            var appearsCompatible = true;

            if (packContainer.Header.Version != gameInformation.GetPackFileVersion(packContainer.Header.PackFileType))
                appearsCompatible = false;
            else
            {
                // Because the keystream cannot be derived from the pack and has to be figured out manually
                // encrypted packs may not be loaded correctly if the loaded pack does not match the active game.
                // This may work fine coincidentally if both the active game and the game the pack is intended for
                // share the same encryption keystream, however if they don't e.g. the active game is Attila
                // (32-bit keystream) but the pack is intended for Warhammer III (64-bit keystream), then the
                // encrypted files will not decrypt correctly.
                appearsCompatible = HasValidEncryptedContent(packContainer);
            }

            if (appearsCompatible)
                return;

            _messageDialogs.ShowDialogBox(
                $"{Path.GetFileName(packFilePath)} does not appear to be for the active game in the settings " +
                $"({gameInformation.DisplayName}). Set the active game to the game the pack file is intended for.");
        }

        private static bool HasValidEncryptedContent(IPackFileContainer container)
        {
            foreach (var (path, file) in container.GetAllFiles())
            {
                if (file.DataSource is not PackedFileSource { IsEncrypted: true } source)
                    continue;

                if (source.IsCompressed && source.CompressionFormat == CompressionFormat.None)
                    return false;

                try
                {
                    var bytes = source.ReadData();
                    if (FileEncryption.TryValidateDecryptedContent(path, bytes, out var error) && error != null)
                        return false;
                }
                catch
                {
                    return false;
                }
            }

            return true;
        }

        public IPackFileContainer? CreateFromGame(PackFileContainerType type) => CreateFromGame(type, _settingsService.GameInformation.Game);

        public IPackFileContainer? CreateFromGame(PackFileContainerType type, Game selectedGame)
        {
            var gameInformation = GameInformationDatabase.GetGameById(selectedGame);
            var game = gameInformation.Game;
            var gamePathInfo = _settingsService.CurrentSettings.GameDirectories.FirstOrDefault(x => x.Game == gameInformation.Game);
            var gameName = gameInformation.DisplayName;

            if (gamePathInfo == null || string.IsNullOrWhiteSpace(gamePathInfo.Path))
            {
                var errorMessage = $"Unable to load pack files for {gameName} because no game directory is configured.";
                _logger.Here().Error(errorMessage);
                return null;
            }

            var gameDataFolder = gamePathInfo.Path;
            // A moved or uninstalled game, or a drive that isn't connected. Returning null instead of throwing lets AE
            // start, so the folder can be fixed in Settings.
            if (!Directory.Exists(gameDataFolder))
            {
                _logger.Here().Error($"Unable to load pack files for {gameName} because its game directory '{gameDataFolder}' does not exist.");
                return null;
            }

            var fullPackFilePaths = ManifestHelper.GetPackFilesFromManifest(gameDataFolder, out var manifestFileFound);

            // When loading ca pack packs, we want to use the CA resolver as its faster.
            // If there is no manifest file, we need to use the duplicate resolver as it loads all file in the folder.
            // There might be custom mods in there that does not follow the rules!
            IDuplicateFileResolver packfileResolver = new CaPackDuplicateFileResolver();
            if (manifestFileFound == false)
            {
                _logger.Here().Warning($"Loading pack files for {gameName} without manifest.txt. Mod packs are skipped.");
                packfileResolver = new CustomPackDuplicateFileResolver(_messageDialogs);
                fullPackFilePaths = fullPackFilePaths.Where(path => !IsSkippedModPack(path, game)).ToList();
            }

            // An existing folder can still contain no game packs (or only skipped mod packs). Don't try to cache an
            // empty collection: returning null lets startup report the problem and continue so Settings can fix it.
            if (fullPackFilePaths.Count == 0)
            {
                _logger.Here().Error($"Unable to load pack files for {gameName} because no game pack files were found in '{gameDataFolder}'. Check the game data directory in Settings.");
                return null;
            }

            var gameLanguageHelper = new GameLanguageHelper(_settingsService.CurrentSettings.GameLanguage, gameDataFolder, fullPackFilePaths);
            _logger.Here().Information($"Loading {fullPackFilePaths.Count} pack files for {gameName}. The Game Language setting is {_settingsService.CurrentSettings.GameLanguage}, the text language is {gameLanguageHelper.TextLanguage} and the audio language is {gameLanguageHelper.AudioLanguage}.");

            var container = CreateFromCollection(type, gameDataFolder, fullPackFilePaths, $"All Game Packs - {gameName}", true, packfileResolver, game, gameLanguageHelper);
            container.IsCaPackFile = true;
            container.SaveSettings();
            return container;
        }

        private static bool IsSkippedModPack(string packFilePath, Game game)
        {
            var isModPack = IsModPack(packFilePath, game);
            if (isModPack)
                _logger.Here().Information($"Skipping mod pack '{packFilePath}' as it is in the game folder and there is no manifest.txt.");

            return isModPack;
        }

        private static bool IsModPack(string packFilePath, Game game)
        {
            using var stream = File.OpenRead(packFilePath);
            using var reader = new BinaryReader(stream, Encoding.ASCII);
            return PackFileSerializerLoader.ReadHeader(reader, game).PackFileType == PackFileType.MOD;
        }

        private IPackFileContainer CreateFromCollection(PackFileContainerType type, string packFileSystemPath, List<string> fullPackFilePaths, string createdPackFileName, bool loadAsReadOnly, IDuplicateFileResolver duplicateFileResolver, Game game, GameLanguageHelper? gameLanguageHelper = null)
        {
            GameInformationDatabase.GetGameById(game);
            if (type == PackFileContainerType.Database && loadAsReadOnly == false)
                throw new InvalidOperationException($"Cannot load as writable if loading from cache. Caching is only supported for read-only containers. PackFile {createdPackFileName}");

            var fingerprint = string.Empty;
            var cacheFilePath = string.Empty;
            if (type == PackFileContainerType.Database)
            {
                fingerprint = _packFileContainerCacheHelper.ComputeFingerprint(fullPackFilePaths);
                var cachePrefix = createdPackFileName;
                cacheFilePath = _packFileContainerCacheHelper.GetCacheFilePath(cachePrefix, fingerprint);

                var cached = _packFileContainerCacheHelper.TryLoadFromCache(cacheFilePath, fingerprint);
                if (cached != null && cached.PackFileSettings.Game == game)
                {
                    if (gameLanguageHelper != null)
                        cached.UseLanguage(gameLanguageHelper);
                    return cached;
                }
                cached?.Dispose();

                //var cacheInvalidReason = GetCacheInvalidReason(cacheFilePath, fingerprint);
                //_logger.Here().Information($"Cache invalid reason for {gameName}: {cacheInvalidReason}");
                //var reasonMessage = string.Format(_localizationManager.Get("PackFileCache.InvalidReason." + cacheInvalidReason), gameName);
                //var buildingMessage = string.Format(_localizationManager.Get("PackFileCache.BuildingCache"), gameName);
                //var cacheDescription = _localizationManager.Get("PackFileCache.Description");
                // Not an error: there is no cache yet, or the game was updated since it was built.
                _messageDialogs.ShowDialogBox(string.Format(_localizationManager.Get("PackFileCache.BuildingCache"), createdPackFileName), _localizationManager.Get("PackFileCache.BuildingCache.Title"));
            }

            using (_messageDialogs.ShowWaitCursor())
            {
                PackFileContainer container;
                var languageFiles = new List<LanguageFile>();
                try
                {
                    var packsInLoadOrder = LoadPackFilesFromDisk(createdPackFileName, fullPackFilePaths, duplicateFileResolver, game);
                    if (gameLanguageHelper != null)
                        languageFiles = LanguageFileFinder.Find(packsInLoadOrder);
                    container = MergePacks(createdPackFileName, packsInLoadOrder, languageFiles, game);
                }
                catch (AggregateException exception) when (exception.InnerExceptions.Count == 1)
                {
                    // The packs are read in parallel, which wraps what went wrong
                    ExceptionDispatchInfo.Throw(exception.InnerExceptions[0]);
                    throw;
                }
                container.Name = createdPackFileName;
                container.IsReadOnly = loadAsReadOnly;
                container.SystemFilePath = packFileSystemPath;

                if (type == PackFileContainerType.Database)
                {
                    var cached = _packFileContainerCacheHelper.SaveAndLoadCache(fingerprint, container, languageFiles, cacheFilePath);
                    if (gameLanguageHelper != null)
                        cached.UseLanguage(gameLanguageHelper);
                    return cached;
                }

                if (gameLanguageHelper != null)
                {
                    foreach (var languageFile in languageFiles.Where(languageFile => languageFile.IsUsedIn(gameLanguageHelper)))
                        container.FileList[languageFile.Path] = languageFile.File;
                    container.SourcePackFilePaths.RemoveWhere(path => gameLanguageHelper.ShouldLoad(path) == false);
                }

                return container;
            }
        }

        private static List<PackFileContainer> LoadPackFilesFromDisk(string createdPackFileName, List<string> fullPackFilePaths, IDuplicateFileResolver packfileResolver, Game game)
        {
            var packList = new ConcurrentBag<PackFileContainer>();
            var packsCompressionStats = new ConcurrentDictionary<CompressionFormat, CompressionInformation>();

            Parallel.ForEach(fullPackFilePaths, packFilePath =>
            {
                var path = packFilePath;
                if (File.Exists(path))
                {
                    using var fileStream = File.OpenRead(path);
                    using var reader = new BinaryReader(fileStream, Encoding.ASCII);

                    var packFileSize = new FileInfo(path).Length;
                    var pack = PackFileSerializerLoader.Load(path, packFileSize, reader, packfileResolver, game);
                    packList.Add(pack);

                    PackFileLog.LogPackCompression(pack);
                    var packCompressionStats = PackFileLog.GetCompressionInformation(pack);
                    foreach (var kvp in packCompressionStats)
                    {
                        packsCompressionStats.AddOrUpdate(
                            kvp.Key,
                            _ => new CompressionInformation(kvp.Value.DiskSize, kvp.Value.UncompressedSize),
                            (_, existingStats) => new CompressionInformation(
                                existingStats.DiskSize + kvp.Value.DiskSize,
                                existingStats.UncompressedSize + kvp.Value.UncompressedSize));
                    }
                }
                else
                    _logger.Here().Warning($"{createdPackFileName} pack file '{path}' not found, loading skipped");
            }
            );

            PackFileLog.LogPacksCompression(packsCompressionStats);

            // A later pack's copy of a file replaces an earlier one's. The games prefer the higher pack type.
            return packList
                .OrderBy(x => x.Header.PackFileType)
                .ThenBy(x => x.Name)
                .ThenBy(x => x.SystemFilePath)
                .ToList();
        }

        // Leaves out the files that differ between languages
        private static PackFileContainer MergePacks(string createdPackFileName, List<PackFileContainer> packsInLoadOrder, List<LanguageFile> languageFiles, Game game)
        {
            // If there is only one packfile - we dont need to sort. Just return it.
            // Be aware, that when we create a new PackFileContainer in the case of multiple packfiles, we will lose the original header information of the first packfile.
            // This is because we need to create a new header for the new container. This should not be an issue, but its something to be aware of.
            if (packsInLoadOrder.Count == 1 && languageFiles.Count == 0)
                return packsInLoadOrder[0];

            var mergedPackFile = PackFileContainer.CreatePackFile(createdPackFileName, game);

            foreach (var packfile in packsInLoadOrder)
            {
                if (string.IsNullOrWhiteSpace(packfile.SystemFilePath) == false)
                    mergedPackFile.SourcePackFilePaths.Add(packfile.SystemFilePath);
                mergedPackFile.MergePackFileContainer(packfile);
            }

            foreach (var languageFile in languageFiles)
                mergedPackFile.FileList.Remove(languageFile.Path);

            return mergedPackFile;
        }
    }
}
